// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Jobs;

namespace MagicaCloth2
{
    public partial class RenderSetupData : IDisposable, ITransform
    {
        public ResultCode result;
        public string name = string.Empty;
        public bool isManaged;

        public enum SetupType
        {
            MeshCloth = 0,
            BoneCloth = 1,
            BoneSpring = 2,
        }
        public SetupType setupType;

        public Renderer renderer;
        public SkinnedMeshRenderer skinRenderer;
        public MeshFilter meshFilter;
        public Mesh originalMesh;
        public int vertexCount;
        public bool hasSkinnedMesh;
        public bool hasBoneWeight;
        public Mesh.MeshDataArray meshDataArray;　
        public int skinRootBoneIndex;
        public int skinBoneCount;

        public List<Matrix4x4> bindPoseList;
        public NativeArray<byte> bonesPerVertexArray;
        public NativeArray<BoneWeight1> boneWeightArray;

        public NativeArray<Vector3> localPositions;
        public NativeArray<Vector3> localNormals;
        public NativeArray<Vector4> localTangents;

        public List<int> rootTransformIdList;
        public enum BoneConnectionMode
        {
            Line = 0,

            AutomaticMesh = 1,

            SequentialLoopMesh = 2,

            SequentialNonLoopMesh = 3,
        }
        public BoneConnectionMode boneConnectionMode = BoneConnectionMode.Line;
        public List<int> collisionBoneIndexList;

        public List<Transform> transformList;
        public List<int> transformIdList;
        public List<int> transformParentIdList;
        public List<FixedList512Bytes<int>> transformChildIdList;
        public NativeArray<float3> transformPositions;
        public NativeArray<quaternion> transformRotations;
        public NativeArray<float3> transformLocalPositions;
        public NativeArray<quaternion> transformLocalRotations;
        public NativeArray<float3> transformScales;
        public NativeArray<quaternion> transformInverseRotations;
        public int renderTransformIndex;
        public float4x4 initRenderLocalToWorld;
        public float4x4 initRenderWorldtoLocal;
        public quaternion initRenderRotation;
        public float3 initRenderScale;

        public bool IsSuccess() => result.IsSuccess();
        public bool IsFaild() => result.IsFaild();
        public int TransformCount => transformList?.Count ?? 0;
        public bool HasMeshDataArray => meshDataArray.Length > 0;
        public bool HasLocalPositions => localPositions.IsCreated;
        public bool HasTangent => localTangents.IsCreated && localTangents.Length > 0;

        static readonly ProfilerMarker readTransformProfiler = new ProfilerMarker("readTransform");

        public RenderSetupData() { }

        public RenderSetupData(RenderSetupSerializeData referenceInitSetupData, Renderer ren)
        {
            {
                result.Clear();
                setupType = SetupType.MeshCloth;

                if (ren == null)
                {
                    Develop.LogWarning("Renderer is null!");
                    result.SetError(Define.Result.RenderSetup_InvalidSource);
                    return;
                }

                bool useInitData = referenceInitSetupData != null;

                name = ren.name;

                var sren = ren as SkinnedMeshRenderer;

                hasSkinnedMesh = sren ? true : false;
                hasBoneWeight = false;
                skinRenderer = sren;
                Mesh mesh;

                var renderTransform = ren.transform;

                if (useInitData)
                {
                    skinBoneCount = referenceInitSetupData.skinBoneCount;
                    skinRootBoneIndex = referenceInitSetupData.skinRootBoneIndex;
                    renderTransformIndex = referenceInitSetupData.renderTransformIndex;
                    hasBoneWeight = referenceInitSetupData.hasBoneWeight;

                    transformList = new List<Transform>(new Transform[referenceInitSetupData.transformCount]);
                    int ucnt = referenceInitSetupData.useTransformCount;
                    for (int i = 0; i < ucnt; i++)
                    {
                        int tindex = referenceInitSetupData.useTransformIndexArray[i];
                        transformList[tindex] = referenceInitSetupData.transformArray[i];
                    }

                    if (sren && referenceInitSetupData.originalMesh && sren.sharedMesh != referenceInitSetupData.originalMesh && skinBoneCount > 0)
                    {
                        sren.sharedMesh = referenceInitSetupData.originalMesh;
                        var newBones = new Transform[skinBoneCount];
                        transformList.CopyTo(0, newBones, 0, skinBoneCount);
                        sren.bones = newBones;
                        sren.rootBone = transformList[skinRootBoneIndex];
                    }
                }
                else if (sren)
                {
                    var bones = sren.bones;
                    if (bones == null || bones.Length == 0)
                    {
                        skinBoneCount = 1;
                        transformList = new List<Transform>(skinBoneCount);
                        transformList.Add(renderTransform);

                        skinRootBoneIndex = 0;

                        renderTransformIndex = 0;
                    }
                    else
                    {
                        skinBoneCount = bones.Length;
                        transformList = new List<Transform>(skinBoneCount + 2);
                        transformList.AddRange(bones);

                        var rootBone = sren.rootBone ? sren.rootBone : renderTransform;
                        skinRootBoneIndex = transformList.Count;
                        transformList.Add(rootBone);

                        renderTransformIndex = transformList.Count;
                        transformList.Add(renderTransform);

                        hasBoneWeight = true;
                    }
                }
                else
                {
                    skinBoneCount = 1;
                    transformList = new List<Transform>(skinBoneCount);
                    transformList.Add(renderTransform);

                    skinRootBoneIndex = 0;

                    renderTransformIndex = 0;
                }

                ReadTransformInformation(includeChilds: false, referenceInitSetupData, ren.transform);

                if (sren)
                {
                    mesh = sren.sharedMesh;
                    if (mesh == null)
                    {
                        Develop.LogWarning("SkinnedMeshRenderer.sharedMesh is null!");
                        result.SetError(Define.Result.RenderSetup_NoMeshOnRenderer);
                        return;
                    }

                    if (hasBoneWeight)
                    {
                        bindPoseList = new List<Matrix4x4>(mesh.bindposes);

                        using var weightArray = mesh.GetAllBoneWeights();
                        using var perVertexArray = mesh.GetBonesPerVertex();
                        boneWeightArray = new NativeArray<BoneWeight1>(weightArray, Allocator.Persistent);
                        bonesPerVertexArray = new NativeArray<byte>(perVertexArray, Allocator.Persistent);

#if UNITY_EDITOR
                        int vcnt = mesh.vertexCount;
                        using var bonesPerVertexResult = new NativeReference<Define.Result>(Allocator.TempJob);
                        var job = new VertexWeight5BoneCheckJob()
                        {
                            vcnt = vcnt,
                            bonesPerVertexArray = bonesPerVertexArray,
                            result = bonesPerVertexResult,
                        };
                        job.Run();
                        result.SetWarning(bonesPerVertexResult.Value);
#endif
                    }
                    else
                    {
                        bindPoseList = new List<Matrix4x4>(1);
                        bindPoseList.Add(Matrix4x4.identity);
                    }
                }
                else
                {
                    if (!ren.TryGetComponent<MeshFilter>(out var filter))
                    {
                        result.SetError(Define.Result.RenderSetup_InvalidSource);
                        return;
                    }
                    mesh = filter.sharedMesh;
                    if (mesh == null)
                    {
                        Develop.LogWarning("MeshFilter.sharedMesh is null!");
                        result.SetError(Define.Result.RenderSetup_NoMeshOnRenderer);
                        return;
                    }

                    bindPoseList = new List<Matrix4x4>(1);
                    bindPoseList.Add(Matrix4x4.identity);
                    meshFilter = filter;
                }

                if (mesh.isReadable == false)
                {
                    result.SetError(Define.Result.RenderSetup_Unreadable);
                    return;
                }
                if (mesh.vertexCount > 65535)
                {
                    result.SetError(Define.Result.RenderSetup_Over65535vertices);
                    return;
                }

                meshDataArray = Mesh.AcquireReadOnlyMeshData(mesh);

                renderer = ren;
                originalMesh = mesh;
                vertexCount = mesh.vertexCount;

                result.SetSuccess();
            }
        }

#if UNITY_EDITOR
        [BurstCompile]
        struct VertexWeight5BoneCheckJob : IJob
        {
            public int vcnt;

            [Unity.Collections.ReadOnly]
            public NativeArray<byte> bonesPerVertexArray;

            [Unity.Collections.WriteOnly]
            public NativeReference<Define.Result> result;

            public void Execute()
            {
                result.Value = Define.Result.None;

                for (int i = 0; i < vcnt; i++)
                {
                    if (bonesPerVertexArray[i] >= 5)
                    {
                        result.Value = Define.Result.RenderMesh_VertexWeightIs5BonesOrMore;
                        break;
                    }
                }
            }
        }
#endif

        public RenderSetupData(
            RenderSetupSerializeData referenceInitSetupData,
            SetupType setType,
            Transform renderTransform,
            List<Transform> rootTransforms,
            List<Transform> collisionBones,
            BoneConnectionMode connectionMode = BoneConnectionMode.Line,
            string name = "(no name)"
            )
        {
            result.Clear();

            try
            {
                bool useInitData = referenceInitSetupData != null;

                setupType = setType;

                boneConnectionMode = connectionMode;

                if (renderTransform == null)
                {
                    result.SetError(Define.Result.RenderSetup_InvalidSource);
                    return;
                }
                if (rootTransforms == null || rootTransforms.Count == 0)
                {
                    result.SetError(Define.Result.RenderSetup_InvalidSource);
                    return;
                }

                this.name = name;

                if (useInitData)
                {
                    transformList = new List<Transform>(referenceInitSetupData.transformArray);
                    skinBoneCount = referenceInitSetupData.skinBoneCount;
                    renderTransformIndex = referenceInitSetupData.renderTransformIndex;
                }
                else
                {
                    var indexDict = new Dictionary<Transform, int>(256);
                    transformList = new List<Transform>(256);

                    var stack = new Stack<Transform>(256);
                    foreach (var t in rootTransforms)
                        stack.Push(t);
                    while (stack.Count > 0)
                    {
                        var t = stack.Pop();
                        if (indexDict.ContainsKey(t))
                            continue;

                        int index = transformList.Count;
                        transformList.Add(t);
                        indexDict.Add(t, index);

                        int cnt = t.childCount;
                        for (int i = 0; i < cnt; i++)
                        {
                            stack.Push(t.GetChild(i));
                        }
                    }

                    skinBoneCount = transformList.Count;

                    renderTransformIndex = transformList.Count;
                    transformList.Add(renderTransform);
                }

                rootTransformIdList = new List<int>(rootTransforms.Count);
                foreach (var t in rootTransforms)
                {
                    rootTransformIdList.Add(t.GetInstanceID());
                }

                if (collisionBones != null)
                {
                    collisionBoneIndexList = new List<int>(collisionBones.Count);
                    foreach (var t in collisionBones)
                    {
                        if (t)
                        {
                            int index = transformList.IndexOf(t);
                            collisionBoneIndexList.Add(index);
                        }
                    }
                }

                ReadTransformInformation(includeChilds: true, referenceInitSetupData, renderTransform);

                result.SetSuccess();
            }
            catch (MagicaClothProcessingException)
            {
                if (result.IsError() == false)
                    result.SetError(Define.Result.RenderSetup_UnknownError);
                result.DebugLog();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                result.SetError(Define.Result.RenderSetup_Exception);
            }
        }

        void ReadTransformInformation(bool includeChilds, RenderSetupSerializeData referenceInitSetupData, Transform rendererTransform)
        {
            readTransformProfiler.Begin();

            int tcnt = transformList.Count;
            bool useInitData = referenceInitSetupData != null;

            transformPositions = new NativeArray<float3>(tcnt, Allocator.Persistent);
            transformRotations = new NativeArray<quaternion>(tcnt, Allocator.Persistent);
            transformLocalPositions = new NativeArray<float3>(tcnt, Allocator.Persistent);
            transformLocalRotations = new NativeArray<quaternion>(tcnt, Allocator.Persistent);
            transformScales = new NativeArray<float3>(tcnt, Allocator.Persistent);
            transformInverseRotations = new NativeArray<quaternion>(tcnt, Allocator.Persistent);

            if (useInitData)
            {
                Debug.Assert(tcnt == referenceInitSetupData.transformCount);

                int ucnt = referenceInitSetupData.useTransformCount;

                if (ucnt == tcnt)
                {
                    NativeArray<float3>.Copy(referenceInitSetupData.transformPositions, 0, transformPositions, 0, ucnt);
                    NativeArray<quaternion>.Copy(referenceInitSetupData.transformRotations, 0, transformRotations, 0, ucnt);
                    NativeArray<float3>.Copy(referenceInitSetupData.transformLocalPositions, 0, transformLocalPositions, 0, ucnt);
                    NativeArray<quaternion>.Copy(referenceInitSetupData.transformLocalRotations, 0, transformLocalRotations, 0, ucnt);
                    NativeArray<float3>.Copy(referenceInitSetupData.transformScales, 0, transformScales, 0, ucnt);
                }
                else
                {
                    for (int i = 0; i < ucnt; i++)
                    {
                        int tindex = referenceInitSetupData.useTransformIndexArray[i];
                        transformPositions[tindex] = referenceInitSetupData.transformPositions[i];
                        transformRotations[tindex] = referenceInitSetupData.transformRotations[i];
                        transformLocalPositions[tindex] = referenceInitSetupData.transformLocalPositions[i];
                        transformLocalRotations[tindex] = referenceInitSetupData.transformLocalRotations[i];
                        transformScales[tindex] = referenceInitSetupData.transformScales[i];
                    }
                }

                var job = new CalcInverseRotationJob()
                {
                    rotations = transformRotations,
                    inverseRotations = transformInverseRotations,
                };
                job.Run(tcnt);

                initRenderLocalToWorld = referenceInitSetupData.initRenderLocalToWorld;
                initRenderWorldtoLocal = referenceInitSetupData.initRenderWorldtoLocal;
                initRenderRotation = referenceInitSetupData.initRenderRotation;
                initRenderScale = referenceInitSetupData.initRenderScale;
            }
            else
            {
                using var transformArray = new TransformAccessArray(transformList.Count);
                int cnt = transformList.Count;
                for (int i = 0; i < cnt; i++)
                {
                    var t = transformList[i];
                    if (t == null)
                        t = rendererTransform;
                    transformArray.Add(t);
                }


                var job = new ReadTransformJob()
                {
                    positions = transformPositions,
                    rotations = transformRotations,
                    scales = transformScales,
                    localPositions = transformLocalPositions,
                    localRotations = transformLocalRotations,
                    inverseRotations = transformInverseRotations
                };
                job.RunReadOnly(transformArray);

                initRenderLocalToWorld = GetRendeerLocalToWorldMatrix();
                initRenderWorldtoLocal = math.inverse(initRenderLocalToWorld);
                initRenderRotation = transformRotations[renderTransformIndex];
                initRenderScale = transformScales[renderTransformIndex];
            }

            transformIdList = new List<int>(tcnt);
            transformParentIdList = new List<int>(tcnt);
            for (int i = 0; i < tcnt; i++)
            {
                int id = 0, pid = 0;

                var t = transformList[i];
                if (t)
                {
                    id = t.GetInstanceID();
                    if (includeChilds && t.parent)
                        pid = t.parent.GetInstanceID();
                }
                transformIdList.Add(id);
                transformParentIdList.Add(pid);
            }

            if (includeChilds)
            {
                transformChildIdList = new List<FixedList512Bytes<int>>(tcnt);
                for (int i = 0; i < tcnt; i++)
                {
                    var t = transformList[i];
                    var clist = new FixedList512Bytes<int>();
                    if (t && t.childCount > 0)
                    {
                        for (int j = 0; j < t.childCount; j++)
                        {
                            var ct = t.GetChild(j);
                            clist.Add(ct.GetInstanceID());
                        }
                    }
                    transformChildIdList.Add(clist);
                }
            }

            readTransformProfiler.End();
        }

        [BurstCompile]
        struct CalcInverseRotationJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> rotations;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> inverseRotations;

            public void Execute(int index)
            {
                var rot = rotations[index];
                if (math.any(rot.value))
                {
                    var irot = math.inverse(rot);
                    inverseRotations[index] = irot;
                }
            }
        }

        [BurstCompile]
        struct ReadTransformJob : IJobParallelForTransform
        {
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> positions;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> rotations;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> scales;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> localPositions;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> localRotations;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> inverseRotations;

            public void Execute(int index, TransformAccess transform)
            {
                if (transform.isValid == false)
                    return;

                transform.GetPositionAndRotation(out var pos, out var rot);
                float4x4 LtoW = transform.localToWorldMatrix;

                positions[index] = pos;
                rotations[index] = rot;
                localPositions[index] = transform.localPosition;
                localRotations[index] = transform.localRotation;

                var irot = math.inverse(rot);
                var m2 = math.mul(new float4x4(irot, float3.zero), LtoW);
                var scl = new float3(m2.c0.x, m2.c1.y, m2.c2.z);
                scales[index] = scl;

                inverseRotations[index] = irot;
            }
        }

        public void Dispose()
        {
            if (isManaged)
                return;

            bonesPerVertexArray.MC2DisposeSafe();
            boneWeightArray.MC2DisposeSafe();
            localPositions.MC2DisposeSafe();
            localNormals.MC2DisposeSafe();
            localTangents.MC2DisposeSafe();

            transformPositions.MC2DisposeSafe();
            transformRotations.MC2DisposeSafe();
            transformLocalPositions.MC2DisposeSafe();
            transformLocalRotations.MC2DisposeSafe();
            transformScales.MC2DisposeSafe();
            transformInverseRotations.MC2DisposeSafe();

            if (setupType == SetupType.MeshCloth)
            {
                if (meshDataArray.Length > 0)
                    meshDataArray.Dispose();
            }
        }

        public void GetUsedTransform(HashSet<Transform> transformSet)
        {
            if (transformList != null)
            {
                foreach (var t in transformList)
                    if (t)
                        transformSet.Add(t);
            }
        }

        public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
        {
            if (rootTransformIdList != null)
            {
                for (int i = 0; i < rootTransformIdList.Count; i++)
                {
                    int id = rootTransformIdList[i];
                    if (replaceDict.ContainsKey(id))
                    {
                        rootTransformIdList[i] = replaceDict[id].GetInstanceID();
                    }
                }
            }
            for (int i = 0; i < TransformCount; i++)
            {
                int id = transformIdList[i];
                if (replaceDict.ContainsKey(id))
                {
                    var t = replaceDict[id];
                    transformIdList[i] = t.GetInstanceID();
                    transformList[i] = t;
                }
                int pid = transformParentIdList[i];
                if (replaceDict.ContainsKey(pid))
                {
                    var t = replaceDict[pid];
                    transformParentIdList[i] = t.GetInstanceID();
                }

                if (transformChildIdList != null)
                {
                    var cidlist = transformChildIdList[i];
                    for (int j = 0; j < cidlist.Length; j++)
                    {
                        int cid = cidlist[j];
                        if (replaceDict.ContainsKey(cid))
                        {
                            var t = replaceDict[cid];
                            cidlist[j] = t.GetInstanceID();
                        }
                    }
                    transformChildIdList[i] = cidlist;
                }
            }
        }

        public Transform GetRendeerTransform()
        {
            return transformList[renderTransformIndex];
        }

        public int GetRenderTransformId()
        {
            return transformIdList[renderTransformIndex];
        }

        public float4x4 GetRendeerLocalToWorldMatrix()
        {
            int index = renderTransformIndex;
            var pos = transformPositions[index];
            var rot = transformRotations[index];
            var scl = transformScales[index];
            return float4x4.TRS(pos, rot, scl);
        }

        public Transform GetSkinRootTransform()
        {
            return transformList[skinRootBoneIndex];
        }

        public int GetSkinRootTransformId()
        {
            return transformIdList[skinRootBoneIndex];
        }

        public int GetTransformIndexFromId(int id)
        {
            return transformIdList.IndexOf(id);
        }

        public int GetParentTransformIndex(int index, bool centerExcluded)
        {
            int pid = transformParentIdList[index];
            int i = transformIdList.IndexOf(pid);
            if (centerExcluded && i == renderTransformIndex)
                i = -1;
            return i;
        }

        public void GetBoneWeightsRun(NativeArray<BoneWeight> weights)
        {
            var job = new GetBoneWeightJos()
            {
                vcnt = vertexCount,
                bonesPerVertexArray = bonesPerVertexArray,
                boneWeightArray = boneWeightArray,
                boneWeights = weights,
            };
            job.Run();
        }

        [BurstCompile]
        struct GetBoneWeightJos : IJob
        {
            public int vcnt;

            [Unity.Collections.ReadOnly]
            public NativeArray<byte> bonesPerVertexArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<BoneWeight1> boneWeightArray;

            [Unity.Collections.WriteOnly]
            public NativeArray<BoneWeight> boneWeights;

            public void Execute()
            {
                int index = 0;
                for (int i = 0; i < vcnt; i++)
                {
                    var bw = new BoneWeight();

                    var cnt = bonesPerVertexArray[i];
                    for (int j = 0; j < cnt; j++)
                    {
                        var bw1 = boneWeightArray[index];
                        index++;

                        switch (j)
                        {
                            case 0:
                                bw.weight0 = bw1.weight;
                                bw.boneIndex0 = bw1.boneIndex;
                                break;
                            case 1:
                                bw.weight1 = bw1.weight;
                                bw.boneIndex1 = bw1.boneIndex;
                                break;
                            case 2:
                                bw.weight2 = bw1.weight;
                                bw.boneIndex2 = bw1.boneIndex;
                                break;
                            case 3:
                                bw.weight3 = bw1.weight;
                                bw.boneIndex3 = bw1.boneIndex;
                                break;
                        }
                    }

                    boneWeights[i] = bw;
                }
            }
        }
    }
}
