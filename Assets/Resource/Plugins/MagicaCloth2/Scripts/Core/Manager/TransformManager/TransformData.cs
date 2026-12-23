// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;

namespace MagicaCloth2
{
    public partial class TransformData : IDisposable
    {
        internal List<Transform> transformList;

        internal ExSimpleNativeArray<ExBitFlag8> flagArray;

        internal ExSimpleNativeArray<float3> initLocalPositionArray;

        internal ExSimpleNativeArray<quaternion> initLocalRotationArray;

        internal ExSimpleNativeArray<float3> positionArray;

        internal ExSimpleNativeArray<quaternion> rotationArray;

        internal ExSimpleNativeArray<quaternion> inverseRotationArray;

        internal ExSimpleNativeArray<float3> scaleArray;

        internal ExSimpleNativeArray<float3> localPositionArray;

        internal ExSimpleNativeArray<quaternion> localRotationArray;

        internal ExSimpleNativeArray<int> idArray;

        internal ExSimpleNativeArray<int> parentIdArray;

        internal List<int> rootIdList;

        bool isDirty = false;

        internal TransformAccessArray transformAccessArray;


        Queue<int> emptyStack;

        public TransformData() { }

        public TransformData(int capacity)
        {
            Init(capacity);
        }

        public void Init(int capacity)
        {
            transformList = new List<Transform>(capacity);
            idArray = new ExSimpleNativeArray<int>(capacity, true);
            parentIdArray = new ExSimpleNativeArray<int>(capacity, true);
            flagArray = new ExSimpleNativeArray<ExBitFlag8>(capacity, true);
            initLocalPositionArray = new ExSimpleNativeArray<float3>(capacity, true);
            initLocalRotationArray = new ExSimpleNativeArray<quaternion>(capacity, true);
            positionArray = new ExSimpleNativeArray<float3>(capacity, true);
            rotationArray = new ExSimpleNativeArray<quaternion>(capacity, true);
            scaleArray = new ExSimpleNativeArray<float3>(capacity, true);
            localPositionArray = new ExSimpleNativeArray<float3>(capacity, true);
            localRotationArray = new ExSimpleNativeArray<quaternion>(capacity, true);
            inverseRotationArray = new ExSimpleNativeArray<quaternion>(capacity, true);
            emptyStack = new Queue<int>(capacity);
            isDirty = true;
        }

        public void Dispose()
        {
            transformList?.Clear();
            idArray?.Dispose();
            parentIdArray?.Dispose();
            flagArray?.Dispose();
            initLocalPositionArray?.Dispose();
            initLocalRotationArray?.Dispose();
            positionArray?.Dispose();
            rotationArray?.Dispose();
            scaleArray?.Dispose();
            localPositionArray?.Dispose();
            localRotationArray?.Dispose();
            inverseRotationArray?.Dispose();
            emptyStack?.Clear();

            if (transformAccessArray.isCreated)
            {
                transformAccessArray.Dispose();
            }
        }

        public int Count => transformList.Count;
        public int RootCount => rootIdList?.Count ?? 0;
        public bool IsDirty => isDirty;
        public bool IsEmpty => transformList == null;

        public int AddTransform(Transform t, int tid = 0, int pid = 0, byte flag = TransformManager.Flag_Read, bool checkDuplicate = true)
        {
            int index;

            if (checkDuplicate)
            {
                index = ReferenceIndexOf(transformList, t);
                if (index >= 0)
                    return index;
            }

            if (emptyStack.Count > 0)
            {
                index = emptyStack.Dequeue();
                transformList[index] = t;
                if (tid == 0)
                {
                    idArray[index] = t.GetInstanceID();
                    parentIdArray[index] = t.parent ? t.parent.GetInstanceID() : 0;
                    initLocalPositionArray[index] = t.localPosition;
                    initLocalRotationArray[index] = t.localRotation;
                    positionArray[index] = t.position;
                    rotationArray[index] = t.rotation;
                    scaleArray[index] = t.lossyScale;
                    localPositionArray[index] = t.localPosition;
                    localRotationArray[index] = t.localRotation;
                    inverseRotationArray[index] = Quaternion.Inverse(t.rotation);
                    flagArray[index] = new ExBitFlag8(flag);
                }
                else
                {
                    idArray[index] = tid;
                    parentIdArray[index] = pid;
                    initLocalPositionArray[index] = 0;
                    initLocalRotationArray[index] = quaternion.identity;
                    positionArray[index] = 0;
                    rotationArray[index] = quaternion.identity;
                    scaleArray[index] = 1;
                    localPositionArray[index] = 0;
                    localRotationArray[index] = quaternion.identity;
                    inverseRotationArray[index] = quaternion.identity;
                    flagArray[index] = new ExBitFlag8(flag);
                }
            }
            else
            {
                index = Count;
                transformList.Add(t);
                if (tid == 0)
                {
                    idArray.Add(t.GetInstanceID());
                    parentIdArray.Add(t.parent ? t.parent.GetInstanceID() : 0);
                    initLocalPositionArray.Add(t.localPosition);
                    initLocalRotationArray.Add(t.localRotation);
                    positionArray.Add(t.position);
                    rotationArray.Add(t.rotation);
                    scaleArray.Add(t.lossyScale);
                    localPositionArray.Add(t.localPosition);
                    localRotationArray.Add(t.localRotation);
                    inverseRotationArray.Add(Quaternion.Inverse(t.rotation));
                    flagArray.Add(new ExBitFlag8(flag));
                }
                else
                {
                    idArray.Add(tid);
                    parentIdArray.Add(pid);
                    initLocalPositionArray.Add(0);
                    initLocalRotationArray.Add(quaternion.identity);
                    positionArray.Add(0);
                    rotationArray.Add(quaternion.identity);
                    scaleArray.Add(1);
                    localPositionArray.Add(0);
                    localRotationArray.Add(quaternion.identity);
                    inverseRotationArray.Add(quaternion.identity);
                    flagArray.Add(new ExBitFlag8(flag));
                }
            }

            isDirty = true;

            return index;
        }

        public int AddTransform(TransformRecord record, int pid = 0, byte flag = TransformManager.Flag_Read, bool checkDuplicate = true)
        {
            int index;

            if (checkDuplicate)
            {
                index = ReferenceIndexOf(transformList, record.transform);
                if (index >= 0)
                    return index;
            }

            if (emptyStack.Count > 0)
            {
                index = emptyStack.Dequeue();
                transformList[index] = record.transform;
                idArray[index] = record.id;
                parentIdArray[index] = pid;
                initLocalPositionArray[index] = record.localPosition;
                initLocalRotationArray[index] = record.localRotation;
                positionArray[index] = record.position;
                rotationArray[index] = record.rotation;
                scaleArray[index] = record.scale;
                localPositionArray[index] = record.localPosition;
                localRotationArray[index] = record.localRotation;
                inverseRotationArray[index] = Quaternion.Inverse(record.rotation);
                flagArray[index] = new ExBitFlag8(flag);
            }
            else
            {
                index = Count;
                transformList.Add(record.transform);
                idArray.Add(record.id);
                parentIdArray.Add(pid);
                initLocalPositionArray.Add(record.localPosition);
                initLocalRotationArray.Add(record.localRotation);
                positionArray.Add(record.position);
                rotationArray.Add(record.rotation);
                scaleArray.Add(record.scale);
                localPositionArray.Add(record.localPosition);
                localRotationArray.Add(record.localRotation);
                inverseRotationArray.Add(Quaternion.Inverse(record.rotation));
                flagArray.Add(new ExBitFlag8(flag));
            }

            isDirty = true;
            return index;
        }

        public int AddTransform(TransformData srcData, int srcIndex, bool checkDuplicate = true)
        {
            int index;

            Transform t = srcData.transformList[srcIndex];
            if (checkDuplicate)
            {
                index = ReferenceIndexOf(transformList, t);
                if (index >= 0)
                    return index;
            }

            int id = srcData.idArray[srcIndex];
            int pid = srcData.parentIdArray[srcIndex];
            var initPos = srcData.initLocalPositionArray[srcIndex];
            var initRot = srcData.initLocalRotationArray[srcIndex];
            var pos = srcData.positionArray[srcIndex];
            var rot = srcData.rotationArray[srcIndex];
            var scl = srcData.scaleArray[srcIndex];
            var lpos = srcData.localPositionArray[srcIndex];
            var lrot = srcData.localRotationArray[srcIndex];
            var irot = srcData.inverseRotationArray[srcIndex];
            var flag = srcData.flagArray[srcIndex];
            if (emptyStack.Count > 0)
            {
                index = emptyStack.Dequeue();
                transformList[index] = t;
                idArray[index] = id;
                parentIdArray[index] = pid;
                initLocalPositionArray[index] = initPos;
                initLocalRotationArray[index] = initRot;
                positionArray[index] = pos;
                rotationArray[index] = rot;
                scaleArray[index] = scl;
                localPositionArray[index] = lpos;
                localRotationArray[index] = lrot;
                inverseRotationArray[index] = irot;
                flagArray[index] = flag;
            }
            else
            {
                index = Count;
                transformList.Add(t);
                idArray.Add(id);
                parentIdArray.Add(pid);
                initLocalPositionArray.Add(initPos);
                initLocalRotationArray.Add(initRot);
                positionArray.Add(pos);
                rotationArray.Add(rot);
                scaleArray.Add(scl);
                localPositionArray.Add(lpos);
                localRotationArray.Add(lrot);
                inverseRotationArray.Add(irot);
                flagArray.Add(flag);
            }

            isDirty = true;
            return index;
        }

        public int[] AddTransformRange(List<Transform> tlist, List<int> idList, List<int> pidList, int copyCount = 0)
        {
            int tcnt = copyCount > 0 ? copyCount : tlist.Count;
            Debug.Assert(tcnt > 0 && tcnt < tlist.Count);

            int startIndex = Count;
            int[] indices = new int[tcnt];

            for (int i = 0; i < tcnt; i++)
            {
                transformList.Add(tlist[i]);
                idArray.Add(idList[i]);
                parentIdArray.Add(pidList[i]);
                indices[i] = startIndex + i;
            }

            flagArray.AddRange(tcnt, new ExBitFlag8(TransformManager.Flag_Read));
            initLocalPositionArray.AddRange(tcnt);
            initLocalRotationArray.AddRange(tcnt);
            positionArray.AddRange(tcnt);
            rotationArray.AddRange(tcnt);
            scaleArray.AddRange(tcnt);
            localPositionArray.AddRange(tcnt);
            localRotationArray.AddRange(tcnt);
            inverseRotationArray.AddRange(tcnt);

            isDirty = true;

            return indices;
        }

        public int[] AddTransformRange(TransformData stdata, int copyCount = 0)
        {
            Debug.Assert(stdata != null);
            return AddTransformRange(
                stdata.transformList,
                new List<int>(stdata.idArray.ToArray()),
                new List<int>(stdata.parentIdArray.ToArray()),
                copyCount
                );
        }

        public int[] AddTransformRange(
            List<Transform> tlist,
            List<int> idList,
            List<int> pidList,
            List<int> rootIds,
            NativeArray<float3> localPositions,
            NativeArray<quaternion> localRotations,
            NativeArray<float3> positions,
            NativeArray<quaternion> rotations,
            NativeArray<float3> scales,
            NativeArray<quaternion> inverseRotations
            )
        {
            int tcnt = tlist.Count;
            Debug.Assert(tcnt > 0);

            int startIndex = Count;
            int[] indices = new int[tcnt];

            transformList.AddRange(tlist);
            for (int i = 0; i < tcnt; i++)
            {
                idArray.Add(idList[i]);
                parentIdArray.Add(pidList[i]);
                indices[i] = startIndex + i;
            }

            if (rootIds != null && rootIds.Count > 0)
            {
                if (rootIdList == null)
                    rootIdList = new List<int>(rootIds);
                else
                    rootIdList.AddRange(rootIds);
            }

            flagArray.AddRange(tcnt, new ExBitFlag8(TransformManager.Flag_Read));
            initLocalPositionArray.AddRange(localPositions);
            initLocalRotationArray.AddRange(localRotations);
            positionArray.AddRange(positions);
            rotationArray.AddRange(rotations);
            scaleArray.AddRange(scales);
            localPositionArray.AddRange(localPositions);
            localRotationArray.AddRange(localRotations);
            inverseRotationArray.AddRange(inverseRotations);

            isDirty = true;

            return indices;
        }

        public void RemoveTransformIndex(int index)
        {
            transformList[index] = null;
            flagArray[index] = new ExBitFlag8();
            emptyStack.Enqueue(index);
        }

        public int ReplaceTransform(int index, Transform t, int tid = 0, int pid = 0, byte flag = TransformManager.Flag_Read)
        {
            Debug.Assert(index < Count);

            transformList[index] = t;
            flagArray[index] = new ExBitFlag8(flag);
            if (tid == 0)
            {
                idArray[index] = t.GetInstanceID();
                parentIdArray[index] = t.parent ? t.parent.GetInstanceID() : 0;
                initLocalPositionArray[index] = t.localPosition;
                initLocalRotationArray[index] = t.localRotation;
                positionArray[index] = t.position;
                rotationArray[index] = t.rotation;
                scaleArray[index] = t.lossyScale;
                localPositionArray[index] = t.localPosition;
                localRotationArray[index] = t.localRotation;
            }
            else
            {
                idArray[index] = tid;
                parentIdArray[index] = pid;
                initLocalPositionArray[index] = 0;
                initLocalRotationArray[index] = quaternion.identity;
                positionArray[index] = 0;
                rotationArray[index] = quaternion.identity;
                scaleArray[index] = 1;
                localPositionArray[index] = 0;
                localRotationArray[index] = quaternion.identity;
            }

            isDirty = true;

            return index;
        }

        int ReferenceIndexOf<T>(List<T> list, T item) where T : class
        {
            if (list == null)
                return -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], item))
                    return i;
            }
            return -1;
        }

        public void UpdateWorkData()
        {
            if (isDirty)
            {
                if (transformAccessArray.isCreated)
                    transformAccessArray.Dispose();

                transformAccessArray = new TransformAccessArray(transformList.ToArray());

                isDirty = false;
            }
        }

        public JobHandle RestoreTransform(int count, JobHandle jobHandle = default(JobHandle))
        {
            UpdateWorkData();

            var job = new RestoreTransformJob()
            {
                count = count,
                flagList = flagArray.GetNativeArray(),
                localPositionArray = initLocalPositionArray.GetNativeArray(),
                localRotationArray = initLocalRotationArray.GetNativeArray(),
            };
            jobHandle = job.Schedule(transformAccessArray, jobHandle);

            return jobHandle;
        }

        [BurstCompile]
        struct RestoreTransformJob : IJobParallelForTransform
        {
            public int count;
            [Unity.Collections.ReadOnly]
            public NativeArray<ExBitFlag8> flagList;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositionArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> localRotationArray;

            public void Execute(int index, TransformAccess transform)
            {
                if (index >= count)
                    return;
                if (transform.isValid == false)
                    return;

                {
                    transform.SetLocalPositionAndRotation(localPositionArray[index], localRotationArray[index]);
                }
            }
        }


        public JobHandle ReadTransform(JobHandle jobHandle = default(JobHandle))
        {
            UpdateWorkData();


            var job = new ReadTransformJob()
            {
                flagList = flagArray.GetNativeArray(),
                positionArray = positionArray.GetNativeArray(),
                rotationArray = rotationArray.GetNativeArray(),
                scaleList = scaleArray.GetNativeArray(),
                localPositionArray = localPositionArray.GetNativeArray(),
                localRotationArray = localRotationArray.GetNativeArray(),
                inverseRotationArray = inverseRotationArray.GetNativeArray(),
            };
            jobHandle = job.ScheduleReadOnly(transformAccessArray, 16, jobHandle);

            return jobHandle;
        }

        public void ReadTransformRun()
        {
            UpdateWorkData();
            var job = new ReadTransformJob()
            {
                flagList = flagArray.GetNativeArray(),
                positionArray = positionArray.GetNativeArray(),
                rotationArray = rotationArray.GetNativeArray(),
                scaleList = scaleArray.GetNativeArray(),
                localPositionArray = localPositionArray.GetNativeArray(),
                localRotationArray = localRotationArray.GetNativeArray(),
                inverseRotationArray = inverseRotationArray.GetNativeArray(),
            };
            job.RunReadOnly(transformAccessArray);
        }

        [BurstCompile]
        struct ReadTransformJob : IJobParallelForTransform
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<ExBitFlag8> flagList;

            [Unity.Collections.WriteOnly]
            public NativeArray<float3> positionArray;
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> rotationArray;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> scaleList;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> localPositionArray;
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> localRotationArray;
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> inverseRotationArray;

            public void Execute(int index, TransformAccess transform)
            {
                if (transform.isValid == false)
                    return;

                {
                    transform.GetPositionAndRotation(out var pos, out var rot);
                    float4x4 LtoW = transform.localToWorldMatrix;

                    positionArray[index] = pos;
                    rotationArray[index] = rot;
                    localPositionArray[index] = transform.localPosition;
                    localRotationArray[index] = transform.localRotation;

                    var irot = math.inverse(rot);
                    var m2 = math.mul(new float4x4(irot, float3.zero), LtoW);
                    var scl = new float3(m2.c0.x, m2.c1.y, m2.c2.z);
                    scaleList[index] = scl;

                    inverseRotationArray[index] = math.inverse(rot);
                }
            }
        }

#if false
        public JobHandle WriteTransform(int count, JobHandle jobHandle = default(JobHandle))
        {
            var job = new WriteTransformJob()
            {
                count = count,
                flagList = flagArray.GetNativeArray(),
                worldPositions = positionArray.GetNativeArray(),
                worldRotations = rotationArray.GetNativeArray(),
                localPositions = localPositionArray.GetNativeArray(),
                localRotations = localRotationArray.GetNativeArray(),
            };
            jobHandle = job.Schedule(transformAccessArray, jobHandle);

            return jobHandle;
        }

        [BurstCompile]
        struct WriteTransformJob : IJobParallelForTransform
        {
            public int count;
            [Unity.Collections.ReadOnly]
            public NativeArray<ExBitFlag8> flagList;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> worldPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> worldRotations;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> localRotations;

            public void Execute(int index, TransformAccess transform)
            {
                if (index >= count)
                    return;
                if (transform.isValid == false)
                    return;

                var flag = flagList[index];
                if (flag.IsSet(TransformManager.Flag_WorldRotWrite))
                {
                    transform.rotation = worldRotations[index];
                }
                else if (flag.IsSet(TransformManager.Flag_LocalPosRotWrite))
                {
                    transform.localPosition = localPositions[index];
                    transform.localRotation = localRotations[index];
                }
            }
        }
#endif

        public void OrganizeReductionTransform(VirtualMesh vmesh, ReductionWorkData workData)
        {
            int newSkinBoneCount = workData.newSkinBoneCount.Value;
            var oldToNewIndexList = new List<int>(newSkinBoneCount + 2);

            foreach (var kv in workData.useSkinBoneMap)
            {
                oldToNewIndexList.Add(vmesh.skinBoneTransformIndices[kv.Key]);
            }

            int newSkinRootIndex = oldToNewIndexList.Count;
            oldToNewIndexList.Add(vmesh.skinRootIndex);

            int newCenterTransformIndex = oldToNewIndexList.Count;
            oldToNewIndexList.Add(vmesh.centerTransformIndex);

            int newTransformCount = oldToNewIndexList.Count;

            var newTransformList = new List<Transform>(newTransformCount);
            var newTransformIdArray = new ExSimpleNativeArray<int>(newTransformCount);
            var newParentIdArray = new ExSimpleNativeArray<int>(newTransformCount);
            var newFlagArray = new ExSimpleNativeArray<ExBitFlag8>(newTransformCount);
            var newInitLocalPositionArray = new ExSimpleNativeArray<float3>(newTransformCount);
            var newInitLocalRotationArray = new ExSimpleNativeArray<quaternion>(newTransformCount);
            var newPositionArray = new ExSimpleNativeArray<float3>(newTransformCount);
            var newRotationArray = new ExSimpleNativeArray<quaternion>(newTransformCount);
            var newScaleArray = new ExSimpleNativeArray<float3>(newTransformCount);

            for (int i = 0; i < newTransformCount; i++)
            {
                int oldIndex = oldToNewIndexList[i];
                newTransformList.Add(transformList[oldIndex]);

                newTransformIdArray[i] = idArray[oldIndex];
                newParentIdArray[i] = parentIdArray[oldIndex];
                newFlagArray[i] = flagArray[oldIndex];
                newInitLocalPositionArray[i] = initLocalPositionArray[oldIndex];
                newInitLocalRotationArray[i] = initLocalRotationArray[oldIndex];
                newPositionArray[i] = positionArray[oldIndex];
                newRotationArray[i] = rotationArray[oldIndex];
                newScaleArray[i] = scaleArray[oldIndex];
            }

            transformList.Clear();
            idArray.Dispose();
            parentIdArray.Dispose();
            flagArray.Dispose();
            initLocalPositionArray.Dispose();
            initLocalRotationArray.Dispose();
            positionArray.Dispose();
            rotationArray.Dispose();
            scaleArray.Dispose();

            transformList = newTransformList;
            idArray = newTransformIdArray;
            parentIdArray = newParentIdArray;
            flagArray = newFlagArray;
            initLocalPositionArray = newInitLocalPositionArray;
            initLocalRotationArray = newInitLocalRotationArray;
            positionArray = newPositionArray;
            rotationArray = newRotationArray;
            scaleArray = newScaleArray;

            emptyStack.Clear();

            vmesh.centerTransformIndex = newCenterTransformIndex;
            vmesh.skinRootIndex = newSkinRootIndex;

            isDirty = true;
        }

        public Transform GetTransformFromIndex(int index)
        {
            return transformList[index];
        }

        public int GetTransformIndexFormId(int id)
        {
            var array = idArray.GetNativeArray();
            int cnt = Count;
            for (int i = 0; i < cnt; i++)
            {
                if (array[i] == id)
                    return i;
            }
            return -1;
        }

        public int GetTransformIdFromIndex(int index)
        {
            return idArray[index];
        }

        public int GetParentIdFromIndex(int index)
        {
            return parentIdArray[index];
        }

        public float4x4 GetLocalToWorldMatrix(int index)
        {
            var pos = positionArray[index];
            var rot = rotationArray[index];
            var scl = scaleArray[index];
            return Matrix4x4.TRS(pos, rot, scl);
        }

        public float4x4 GetWorldToLocalMatrix(int index)
        {
            return math.inverse(GetLocalToWorldMatrix(index));
        }

        public override string ToString()
        {
            int transformListCount = transformList?.Count ?? 0;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("==== TransformData ====");
            sb.AppendLine($"isDirty:{isDirty}");
            sb.AppendLine($"transformList:{transformListCount}");
            sb.AppendLine($"flagArray:{flagArray.Length}");

            return sb.ToString();
        }
    }
}
