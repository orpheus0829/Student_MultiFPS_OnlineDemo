// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEngine;

namespace MagicaCloth2
{
    public class RenderData : IDisposable, ITransform
    {
        public int ReferenceCount { get; private set; }

        HashSet<ClothProcess> useProcessSet = new HashSet<ClothProcess>();

        bool isSkipWriting;

        internal RenderSetupData setupData;
        internal RenderSetupData.UniqueSerializationData preBuildUniqueSerializeData;

        internal string Name => setupData?.name ?? "(empty)";

        internal bool HasSkinnedMesh => setupData?.hasSkinnedMesh ?? false;
        internal bool HasBoneWeight => setupData?.hasBoneWeight ?? false;

        internal Mesh originalMesh { get; private set; }
        private Renderer renderer;
        private SkinnedMeshRenderer skinnedMeshRendere;
        private MeshFilter meshFilter;
        internal List<Transform> transformList { get; private set; }
        internal Mesh customMesh { get; private set; }

        internal int renderDataWorkIndex { get; private set; } = -1;

        public void Dispose()
        {
            SwapOriginalMesh(null);

            setupData?.Dispose();
            preBuildUniqueSerializeData = null;

            MagicaManager.Render.RemoveRenderDataWork(renderDataWorkIndex);

            if (customMesh)
                GameObject.Destroy(customMesh);
        }

        public void GetUsedTransform(HashSet<Transform> transformSet)
        {
            setupData?.GetUsedTransform(transformSet);
        }

        public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
        {
            setupData?.ReplaceTransform(replaceDict);
        }

        internal void Initialize(
            Renderer ren,
            RenderSetupData referenceSetupData,
            RenderSetupData.UniqueSerializationData referencePreBuildUniqueSetupData,
            RenderSetupSerializeData referenceInitSetupData
            )
        {
            Debug.Assert(ren);

            if (referenceSetupData != null && referencePreBuildUniqueSetupData != null)
            {
                setupData = referenceSetupData;
                preBuildUniqueSerializeData = referencePreBuildUniqueSetupData;

                originalMesh = preBuildUniqueSerializeData.originalMesh;
                renderer = preBuildUniqueSerializeData.renderer;
                skinnedMeshRendere = preBuildUniqueSerializeData.skinRenderer;
                meshFilter = preBuildUniqueSerializeData.meshFilter;
                transformList = preBuildUniqueSerializeData.transformList;
            }
            else
            {
                setupData = new RenderSetupData(referenceInitSetupData, ren);
                preBuildUniqueSerializeData = null;

                originalMesh = setupData.originalMesh;
                renderer = setupData.renderer;
                skinnedMeshRendere = setupData.skinRenderer;
                meshFilter = setupData.meshFilter;
                transformList = setupData.transformList;
            }

            renderDataWorkIndex = MagicaManager.Render.AddRenderDataWork(this);
        }

        internal ResultCode Result => setupData?.result ?? ResultCode.None;

        internal int AddReferenceCount()
        {
            ReferenceCount++;
            return ReferenceCount;
        }

        internal int RemoveReferenceCount()
        {
            ReferenceCount--;
            return ReferenceCount;
        }

        void SwapCustomMesh(ClothProcess process)
        {
            Debug.Assert(setupData != null);

            if (setupData.IsFaild())
                return;
            if (originalMesh == null)
                return;
            if (MagicaManager.Render.IsSetRenderDataWorkFlag(renderDataWorkIndex, RenderManager.RenderDataFlag_UseCustomMesh))
                return;

            if (customMesh == null)
            {
                customMesh = GameObject.Instantiate(originalMesh);
                customMesh.MarkDynamic();

                if (HasBoneWeight)
                {
                    int transformCount = preBuildUniqueSerializeData != null ? preBuildUniqueSerializeData.transformList.Count : setupData.TransformCount;
                    var bindPoseList = new List<Matrix4x4>(transformCount);
                    bindPoseList.AddRange(setupData.bindPoseList);
                    while (bindPoseList.Count < transformCount)
                        bindPoseList.Add(Matrix4x4.identity);
                    customMesh.bindposes = bindPoseList.ToArray();

                    skinnedMeshRendere.bones = transformList.ToArray();
                }
            }

            ResetCustomMeshWorkData();

            SetMesh(customMesh);
            MagicaManager.Render.SetBitsRenderDataWorkFlag(renderDataWorkIndex, RenderManager.RenderDataFlag_UseCustomMesh, true);

            if (process != null && process.cloth)
                process.cloth.OnRendererMeshChange?.Invoke(process.cloth, renderer, true);
        }

        void ResetCustomMeshWorkData()
        {
            var rm = MagicaManager.Render;
            ref var wdata = ref rm.GetRenderDataWorkRef(renderDataWorkIndex);
            int vcnt = setupData.vertexCount;

            if (setupData.HasMeshDataArray)
            {
                var meshData = setupData.meshDataArray[0];
                using var localPositions = new NativeArray<Vector3>(vcnt, Allocator.TempJob);
                using var localNormals = new NativeArray<Vector3>(vcnt, Allocator.TempJob);
                meshData.GetVertices(localPositions);
                meshData.GetNormals(localNormals);
                rm.renderMeshPositions.CopyFrom(localPositions, wdata.renderMeshPositionAndNormalChunk.startIndex, vcnt);
                rm.renderMeshNormals.CopyFrom(localNormals, wdata.renderMeshPositionAndNormalChunk.startIndex, vcnt);
                if (wdata.HasMeshTangent)
                {
                    using var localTangents = new NativeArray<Vector4>(vcnt, Allocator.TempJob);
                    meshData.GetTangents(localTangents);
                    rm.renderMeshTangents.CopyFrom(localTangents, wdata.renderMeshTangentChunk.startIndex, vcnt);
                    wdata.flag.SetBits(RenderManager.RenderDataFlag_HasTangent, true);
                }
            }
            else
            {
                rm.renderMeshPositions.CopyFrom(setupData.localPositions, wdata.renderMeshPositionAndNormalChunk.startIndex, vcnt);
                rm.renderMeshNormals.CopyFrom(setupData.localNormals, wdata.renderMeshPositionAndNormalChunk.startIndex, vcnt);
                if (wdata.HasMeshTangent && setupData.HasTangent)
                {
                    rm.renderMeshTangents.CopyFrom(setupData.localTangents, wdata.renderMeshTangentChunk.startIndex, vcnt);
                    wdata.flag.SetBits(RenderManager.RenderDataFlag_HasTangent, true);
                }
            }
            if (HasBoneWeight && wdata.HasBoneWeight)
            {
                using var boneWeights = new NativeArray<BoneWeight>(vcnt, Allocator.TempJob);
                setupData.GetBoneWeightsRun(boneWeights);
                rm.renderMeshBoneWeights.CopyFrom(boneWeights, wdata.renderMeshBoneWeightChunk.startIndex, vcnt);
            }
        }

        void SwapOriginalMesh(ClothProcess process)
        {
            var rm = MagicaManager.Render;

            if (rm.IsSetRenderDataWorkFlag(renderDataWorkIndex, RenderManager.RenderDataFlag_UseCustomMesh) && setupData != null)
            {
                SetMesh(originalMesh);

                if (skinnedMeshRendere != null)
                {
                    skinnedMeshRendere.bones = transformList.ToArray();
                }
            }
            rm.SetBitsRenderDataWorkFlag(renderDataWorkIndex, RenderManager.RenderDataFlag_UseCustomMesh, false);

            if (process != null && process.cloth)
                process.cloth.OnRendererMeshChange?.Invoke(process.cloth, renderer, false);
        }

        void SetMesh(Mesh mesh)
        {
            if (mesh == null)
                return;

            if (setupData != null)
            {
                if (meshFilter != null)
                {
                    meshFilter.mesh = mesh;
                }
                else if (skinnedMeshRendere != null)
                {
                    skinnedMeshRendere.sharedMesh = mesh;
                }
            }
        }

        public void StartUse(ClothProcess cprocess)
        {
            UpdateUse(cprocess, 1);
        }

        public void EndUse(ClothProcess cprocess)
        {
            UpdateUse(cprocess, -1);
        }

        internal void UpdateUse(ClothProcess cprocess, int add)
        {
            if (add > 0)
            {
                useProcessSet.Add(cprocess);
            }
            else if (add < 0)
            {
                if (useProcessSet.Contains(cprocess))
                    useProcessSet.Remove(cprocess);
                else
                    return;
            }

            bool invisible = useProcessSet.Any(x => (x.IsCameraCullingInvisible() && x.IsCameraCullingKeep() == false) || x.IsDistanceCullingInvisible());

            bool modifyBoneWeight = false;
            if (invisible || useProcessSet.Count == 0)
            {
                SwapOriginalMesh(cprocess);
            }
            else if (add == 0 && useProcessSet.Count > 0)
            {
                SwapCustomMesh(cprocess);
                modifyBoneWeight = true;
            }
            else if (add > 0 && useProcessSet.Count == 1)
            {
                SwapCustomMesh(cprocess);
                modifyBoneWeight = true;
            }
            else if (add != 0)
            {
                ResetCustomMeshWorkData();
                modifyBoneWeight = true;
            }

            if (modifyBoneWeight)
            {
                ref var wdata = ref MagicaManager.Render.GetRenderDataWorkRef(renderDataWorkIndex);
                int mcnt = wdata.mappingDataIndexList.Length;
                for (int i = 0; i < mcnt; i++)
                {
                    int mindex = wdata.mappingDataIndexList[i];
                    ref var mdata = ref MagicaManager.Team.GetMappingDataRef(mindex);
                    mdata.flag.SetBits(TeamManager.MappingDataFlag_ModifyBoneWeight, true);
                }
            }

        }

        internal void UpdateSkipWriting()
        {
            isSkipWriting = false;
            foreach (var cprocess in useProcessSet)
            {
                if (cprocess.IsSkipWriting())
                    isSkipWriting = true;
            }
        }

        internal void WriteMesh()
        {
            var rm = MagicaManager.Render;
            ref var wdata = ref rm.GetRenderDataWorkRef(renderDataWorkIndex);

            if (wdata.UseCustomMesh == false || useProcessSet.Count == 0)
                return;

            if (isSkipWriting)
                return;


            if (wdata.flag.IsSet(RenderManager.RenderDataFlag_WritePositionNormal))
            {
                customMesh.SetVertices(rm.renderMeshPositions.GetNativeArray(), wdata.renderMeshPositionAndNormalChunk.startIndex, wdata.renderMeshPositionAndNormalChunk.dataLength);
                customMesh.SetNormals(rm.renderMeshNormals.GetNativeArray(), wdata.renderMeshPositionAndNormalChunk.startIndex, wdata.renderMeshPositionAndNormalChunk.dataLength);
                wdata.flag.SetBits(RenderManager.RenderDataFlag_WritePositionNormal, false);
            }
            if (wdata.flag.IsSet(RenderManager.RenderDataFlag_WriteTangent))
            {
                customMesh.SetTangents(rm.renderMeshTangents.GetNativeArray(), wdata.renderMeshTangentChunk.startIndex, wdata.renderMeshTangentChunk.dataLength);
                wdata.flag.SetBits(RenderManager.RenderDataFlag_WriteTangent, false);
            }
            if (wdata.flag.IsSet(RenderManager.RenderDataFlag_WriteBoneWeight))
            {
                var boneWeightsSlice = new NativeSlice<BoneWeight>(rm.renderMeshBoneWeights.GetNativeArray(), wdata.renderMeshBoneWeightChunk.startIndex, wdata.renderMeshBoneWeightChunk.dataLength);
                customMesh.boneWeights = boneWeightsSlice.ToArray();
                wdata.flag.SetBits(RenderManager.RenderDataFlag_WriteBoneWeight, false);
            }
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();

            sb.Append($">>> [{Name}] ref:{ReferenceCount}, useProcess:{useProcessSet.Count}, HasSkinnedMesh:{HasSkinnedMesh}, HasBoneWeight:{HasBoneWeight}");
            sb.AppendLine();

            return sb.ToString();
        }
    }
}
