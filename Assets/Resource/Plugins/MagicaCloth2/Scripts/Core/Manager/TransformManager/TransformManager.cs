// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Text;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;

namespace MagicaCloth2
{
    public class TransformManager : IManager, IValid
    {
        internal const byte Flag_Read = 0x01;
        internal const byte Flag_WorldRotWrite = 0x02;
        internal const byte Flag_LocalPosRotWrite = 0x04;
        internal const byte Flag_Restore = 0x08;
        internal const byte Flag_Enable = 0x10;
        internal ExNativeArray<ExBitFlag8> flagArray;

        internal ExNativeArray<float3> initLocalPositionArray;

        internal ExNativeArray<quaternion> initLocalRotationArray;

        internal ExNativeArray<float3> baseLocalPositionArray;

        internal ExNativeArray<quaternion> baseLocalRotationArray;

        internal ExNativeArray<float3> positionArray;

        internal ExNativeArray<quaternion> rotationArray;


        internal ExNativeArray<float3> scaleArray;

        internal ExNativeArray<float3> localPositionArray;

        internal ExNativeArray<quaternion> localRotationArray;

        internal ExNativeArray<float3> localScaleArray;

        internal ExNativeArray<float4x4> localToWorldMatrixArray;

        internal ExNativeArray<short> teamIdArray;

        internal TransformAccessArray transformAccessArray;


        internal int Count => flagArray?.Count ?? 0;

        internal ExNativeArray<float3> componentPositionArray;
        internal ExNativeArray<float> componentMinScaleArray;

        internal TransformAccessArray componentTransformAccessArray;

        internal NativeReference<bool> existFixedTeam;

        bool isValid;

        public void Dispose()
        {
            isValid = false;

            flagArray?.Dispose();
            initLocalPositionArray?.Dispose();
            initLocalRotationArray?.Dispose();
            baseLocalPositionArray?.Dispose();
            baseLocalRotationArray?.Dispose();
            positionArray?.Dispose();
            rotationArray?.Dispose();
            scaleArray?.Dispose();
            localPositionArray?.Dispose();
            localRotationArray?.Dispose();
            localScaleArray?.Dispose();
            localToWorldMatrixArray?.Dispose();
            teamIdArray?.Dispose();

            flagArray = null;
            initLocalPositionArray = null;
            initLocalRotationArray = null;
            baseLocalPositionArray = null;
            baseLocalRotationArray = null;
            positionArray = null;
            rotationArray = null;
            scaleArray = null;
            localPositionArray = null;
            localRotationArray = null;
            localScaleArray = null;
            localToWorldMatrixArray = null;
            teamIdArray = null;

            if (transformAccessArray.isCreated)
                transformAccessArray.Dispose();

            componentPositionArray?.Dispose();
            componentMinScaleArray?.Dispose();
            if (componentTransformAccessArray.isCreated)
                componentTransformAccessArray.Dispose();

            if (existFixedTeam.IsCreated)
                existFixedTeam.Dispose();
        }

        public void EnterdEditMode()
        {
            Dispose();
        }

        public void Initialize()
        {
            Dispose();

            const int capacity = 256;
            flagArray = new ExNativeArray<ExBitFlag8>(capacity);
            initLocalPositionArray = new ExNativeArray<float3>(capacity);
            initLocalRotationArray = new ExNativeArray<quaternion>(capacity);
            baseLocalPositionArray = new ExNativeArray<float3>(capacity);
            baseLocalRotationArray = new ExNativeArray<quaternion>(capacity);
            positionArray = new ExNativeArray<float3>(capacity);
            rotationArray = new ExNativeArray<quaternion>(capacity);
            scaleArray = new ExNativeArray<float3>(capacity);
            localPositionArray = new ExNativeArray<float3>(capacity);
            localRotationArray = new ExNativeArray<quaternion>(capacity);
            localScaleArray = new ExNativeArray<float3>(capacity);
            localToWorldMatrixArray = new ExNativeArray<float4x4>(capacity);
            teamIdArray = new ExNativeArray<short>(capacity);

            transformAccessArray = new TransformAccessArray(capacity);

            componentPositionArray = new ExNativeArray<float3>(capacity);
            componentMinScaleArray = new ExNativeArray<float>(capacity);
            componentTransformAccessArray = new TransformAccessArray(capacity);

            existFixedTeam = new NativeReference<bool>(Allocator.Persistent);

            isValid = true;
        }

        public bool IsValid()
        {
            return isValid;
        }

        internal DataChunk AddTransform(VirtualMeshContainer cmesh, int teamId)
        {
            if (isValid == false)
                return default;

            Debug.Assert(cmesh != null);
            int cnt = cmesh.GetTransformCount();

            var c = flagArray.AddRange(cmesh.shareVirtualMesh.transformData.flagArray);
            initLocalPositionArray.AddRange(cmesh.shareVirtualMesh.transformData.initLocalPositionArray);
            initLocalRotationArray.AddRange(cmesh.shareVirtualMesh.transformData.initLocalRotationArray);
            baseLocalPositionArray.AddRange(cmesh.shareVirtualMesh.transformData.initLocalPositionArray);
            baseLocalRotationArray.AddRange(cmesh.shareVirtualMesh.transformData.initLocalRotationArray);

            positionArray.AddRange(cnt);
            rotationArray.AddRange(cnt);
            scaleArray.AddRange(cnt);
            localPositionArray.AddRange(cnt);
            localRotationArray.AddRange(cnt);
            localScaleArray.AddRange(cnt);
            localToWorldMatrixArray.AddRange(cnt);

            teamIdArray.AddRange(cnt, (short)teamId);

            int nowcnt = transformAccessArray.length;

            var meshT = cmesh.GetCenterTransform();
            int start = c.startIndex;
            while (nowcnt < start)
            {
                transformAccessArray.Add(meshT);
                nowcnt++;
            }

            for (int i = 0; i < cnt; i++)
            {
                Transform t = cmesh.GetTransformFromIndex(i);
                if (t == null)
                    t = meshT;
                int index = c.startIndex + i;
                if (index < nowcnt)
                    transformAccessArray[index] = t;
                else
                    transformAccessArray.Add(t);
            }

            return c;
        }

        internal DataChunk AddTransform(int count, int teamId, Transform t)
        {
            if (isValid == false)
                return default;

            var c = flagArray.AddRange(count);
            initLocalPositionArray.AddRange(count);
            initLocalRotationArray.AddRange(count);
            baseLocalPositionArray.AddRange(count);
            baseLocalRotationArray.AddRange(count);
            positionArray.AddRange(count);
            rotationArray.AddRange(count);
            scaleArray.AddRange(count);
            localPositionArray.AddRange(count);
            localRotationArray.AddRange(count);
            localScaleArray.AddRange(count);
            localToWorldMatrixArray.AddRange(count);

            teamIdArray.AddRange(count, (short)teamId);

            int nowcnt = transformAccessArray.length;

            int start = c.startIndex;
            while (nowcnt < start)
            {
                transformAccessArray.Add(t);
                nowcnt++;
            }

            for (int i = 0; i < count; i++)
            {
                int index = c.startIndex + i;
                if (index < nowcnt)
                    transformAccessArray[index] = t;
                else
                    transformAccessArray.Add(t);
            }

            return c;
        }

        internal DataChunk AddTransform(Transform t, ExBitFlag8 flag, int teamId)
        {
            if (isValid == false)
                return default;

            var c = flagArray.Add(flag);
            initLocalPositionArray.Add(t.localPosition);
            initLocalRotationArray.Add(t.localRotation);
            baseLocalPositionArray.Add(t.localPosition);
            baseLocalRotationArray.Add(t.localRotation);
            positionArray.Add(t.position);
            rotationArray.Add(t.rotation);
            scaleArray.Add(t.lossyScale);
            localPositionArray.Add(t.localPosition);
            localRotationArray.Add(t.localRotation);
            localScaleArray.Add(t.localScale);
            localToWorldMatrixArray.Add(float4x4.identity);

            teamIdArray.Add((short)teamId);

            int nowcnt = transformAccessArray.length;
            int index = c.startIndex;
            if (index < nowcnt)
                transformAccessArray[index] = t;
            else
                transformAccessArray.Add(t);

            return c;
        }

        internal void SetTransform(Transform t, ExBitFlag8 flag, int index, int teamId)
        {
            if (isValid == false)
                return;

            if (t != null)
            {
                flagArray[index] = flag;
                initLocalPositionArray[index] = t.localPosition;
                initLocalRotationArray[index] = t.localRotation;
                baseLocalPositionArray[index] = t.localPosition;
                baseLocalRotationArray[index] = t.localRotation;
                positionArray[index] = t.position;
                rotationArray[index] = t.rotation;
                scaleArray[index] = t.lossyScale;
                localPositionArray[index] = t.localPosition;
                localRotationArray[index] = t.localRotation;
                localScaleArray[index] = t.localScale;
                teamIdArray[index] = (short)teamId;
                transformAccessArray[index] = t;
            }
            else
            {
                flagArray[index] = default;
                transformAccessArray[index] = null;
                teamIdArray[index] = 0;
            }
        }

        internal void CopyTransform(int fromIndex, int toIndex)
        {
            if (isValid == false)
                return;

            flagArray[toIndex] = flagArray[fromIndex];
            initLocalPositionArray[toIndex] = initLocalPositionArray[fromIndex];
            initLocalRotationArray[toIndex] = initLocalRotationArray[fromIndex];
            baseLocalPositionArray[toIndex] = baseLocalPositionArray[fromIndex];
            baseLocalRotationArray[toIndex] = baseLocalRotationArray[fromIndex];
            positionArray[toIndex] = positionArray[fromIndex];
            rotationArray[toIndex] = rotationArray[fromIndex];
            scaleArray[toIndex] = scaleArray[fromIndex];
            localPositionArray[toIndex] = localPositionArray[fromIndex];
            localRotationArray[toIndex] = localRotationArray[fromIndex];
            localScaleArray[toIndex] = localScaleArray[fromIndex];
            transformAccessArray[toIndex] = transformAccessArray[fromIndex];
            teamIdArray[toIndex] = teamIdArray[fromIndex];
        }

        internal void RemoveTransform(DataChunk c)
        {
            if (isValid == false)
                return;
            if (c.IsValid == false)
                return;

            flagArray.RemoveAndFill(c);
            initLocalPositionArray.Remove(c);
            initLocalRotationArray.Remove(c);
            baseLocalPositionArray.Remove(c);
            baseLocalRotationArray.Remove(c);
            positionArray.Remove(c);
            rotationArray.Remove(c);
            scaleArray.Remove(c);
            localPositionArray.Remove(c);
            localRotationArray.Remove(c);
            localScaleArray.Remove(c);
            localToWorldMatrixArray.Remove(c);
            teamIdArray.RemoveAndFill(c, 0);

            for (int i = 0; i < c.dataLength; i++)
            {
                int index = c.startIndex + i;
                transformAccessArray[index] = null;
            }
        }

        internal void EnableTransform(DataChunk c, bool sw)
        {
            if (isValid == false)
                return;
            if (c.IsValid == false)
                return;

            var job = new EnableTransformJob()
            {
                chunk = c,
                sw = sw,
                flagList = flagArray.GetNativeArray(),
            };
            job.Run();
        }

        [BurstCompile]
        struct EnableTransformJob : IJob
        {
            public DataChunk chunk;
            public bool sw;
            public NativeArray<ExBitFlag8> flagList;

            public void Execute()
            {
                for (int i = 0; i < chunk.dataLength; i++)
                {
                    int index = chunk.startIndex + i;

                    var flag = flagList[index];
                    if (flag.Value == 0)
                        continue;

                    flag.SetFlag(Flag_Enable, sw);
                    flagList[index] = flag;
                }
            }
        }

        internal void EnableTransform(int index, bool sw)
        {
            if (isValid == false)
                return;
            if (index < 0)
                return;

            var flag = flagArray[index];
            if (flag.Value == 0)
                return;
            flag.SetFlag(Flag_Enable, sw);
            flagArray[index] = flag;
        }

        internal DataChunk Expand(DataChunk c, int newLength)
        {
            if (isValid == false)
                return default;

            var nc = flagArray.Expand(c, newLength);
            initLocalPositionArray.Expand(c, newLength);
            initLocalRotationArray.Expand(c, newLength);
            baseLocalPositionArray.Expand(c, newLength);
            baseLocalRotationArray.Expand(c, newLength);
            positionArray.Expand(c, newLength);
            rotationArray.Expand(c, newLength);
            scaleArray.Expand(c, newLength);
            localPositionArray.Expand(c, newLength);
            localRotationArray.Expand(c, newLength);
            localScaleArray.Expand(c, newLength);
            localToWorldMatrixArray.Expand(c, newLength);

            teamIdArray.Expand(c, newLength);

            if (c.startIndex != nc.startIndex)
            {
                Transform frontT = transformAccessArray[c.startIndex];

                while (transformAccessArray.length < (nc.startIndex + nc.dataLength))
                    transformAccessArray.Add(frontT);

                for (int i = 0; i < c.dataLength; i++)
                {
                    Transform t = transformAccessArray[c.startIndex + i];
                    transformAccessArray[nc.startIndex + i] = t;
                    transformAccessArray[c.startIndex + i] = null;
                }
            }

            return nc;
        }

        public JobHandle RestoreTransform(JobHandle jobHandle)
        {
            existFixedTeam.Value = false;
            if (Count > 0)
            {
                var job = new RestoreTransformJob()
                {
                    existFixedTeam = existFixedTeam,

                    flagList = flagArray.GetNativeArray(),
                    localPositionArray = initLocalPositionArray.GetNativeArray(),
                    localRotationArray = initLocalRotationArray.GetNativeArray(),
                    teamIdArray = teamIdArray.GetNativeArray(),

                    teamDataArray = MagicaManager.Team.teamDataArray.GetNativeArray(),
                };
                jobHandle = job.Schedule(transformAccessArray, jobHandle);
            }

            return jobHandle;
        }

        [BurstCompile]
        struct RestoreTransformJob : IJobParallelForTransform
        {
            [NativeDisableParallelForRestriction]
            public NativeReference<bool> existFixedTeam;

            [Unity.Collections.ReadOnly]
            public NativeArray<ExBitFlag8> flagList;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositionArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> localRotationArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<short> teamIdArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<TeamManager.TeamData> teamDataArray;


            public void Execute(int index, TransformAccess transform)
            {
                if (transform.isValid == false)
                    return;
                var flag = flagList[index];
                if (flag.IsSet(Flag_Restore) == false)
                    return;

                int teamId = teamIdArray[index];
                var tdata = teamDataArray[teamId];

                if (flag.IsSet(Flag_Enable) == false && tdata.flag.IsSet(TeamManager.Flag_RestoreTransformOnlyOnec) == false)
                    return;

                if ((tdata.IsCameraCullingInvisible && tdata.IsCameraCullingKeep) || tdata.IsDistanceCullingInvisible)
                    return;

                transform.SetLocalPositionAndRotation(localPositionArray[index], localRotationArray[index]);

                if (tdata.IsFixedUpdate)
                    existFixedTeam.Value = true;

            }
        }

        public JobHandle RestoreBaseTransform(JobHandle jobHandle)
        {
            if (Count > 0)
            {
                var job = new RestoreBaseTransformJob()
                {
                    flagList = flagArray.GetNativeArray(),
                    baseLocalPositionArray = baseLocalPositionArray.GetNativeArray(),
                    baseLocalRotationArray = baseLocalRotationArray.GetNativeArray(),
                    teamIdArray = teamIdArray.GetNativeArray(),

                    teamDataArray = MagicaManager.Team.teamDataArray.GetNativeArray(),
                };
                jobHandle = job.Schedule(transformAccessArray, jobHandle);
            }

            return jobHandle;
        }

        [BurstCompile]
        struct RestoreBaseTransformJob : IJobParallelForTransform
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<ExBitFlag8> flagList;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> baseLocalPositionArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> baseLocalRotationArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<short> teamIdArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<TeamManager.TeamData> teamDataArray;


            public void Execute(int index, TransformAccess transform)
            {
                if (transform.isValid == false)
                    return;
                var flag = flagList[index];
                if (flag.IsSet(Flag_Restore) == false)
                    return;

                int teamId = teamIdArray[index];
                var tdata = teamDataArray[teamId];

                if (tdata.IsFixedUpdate == false)
                    return;

                if (flag.IsSet(Flag_Enable) == false && tdata.flag.IsSet(TeamManager.Flag_RestoreTransformOnlyOnec) == false)
                    return;

                if ((tdata.IsCameraCullingInvisible && tdata.IsCameraCullingKeep) || tdata.IsDistanceCullingInvisible)
                    return;

                transform.SetLocalPositionAndRotation(baseLocalPositionArray[index], baseLocalRotationArray[index]);

            }
        }

        public JobHandle ReadTransformSchedule(JobHandle jobHandle)
        {
            if (Count > 0)
            {
                var job = new ReadTransformJob()
                {
                    fixedUpdateCount = MagicaManager.Time.FixedUpdateCount,

                    flagList = flagArray.GetNativeArray(),
                    positionArray = positionArray.GetNativeArray(),
                    rotationArray = rotationArray.GetNativeArray(),
                    scaleList = scaleArray.GetNativeArray(),
                    localPositionArray = localPositionArray.GetNativeArray(),
                    localRotationArray = localRotationArray.GetNativeArray(),
                    localScaleArray = localScaleArray.GetNativeArray(),
                    localToWorldMatrixArray = localToWorldMatrixArray.GetNativeArray(),
                    baseLocalPositionArray = baseLocalPositionArray.GetNativeArray(),
                    baseLocalRotationArray = baseLocalRotationArray.GetNativeArray(),

                    teamIdArray = teamIdArray.GetNativeArray(),

                    teamDataArray = MagicaManager.Team.teamDataArray.GetNativeArray(),
                };
                jobHandle = job.ScheduleReadOnly(transformAccessArray, 8, jobHandle);
            }

            return jobHandle;
        }

        [BurstCompile]
        struct ReadTransformJob : IJobParallelForTransform
        {
            public int fixedUpdateCount;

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
            public NativeArray<float3> localScaleArray;
            [Unity.Collections.WriteOnly]
            public NativeArray<float4x4> localToWorldMatrixArray;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> baseLocalPositionArray;
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> baseLocalRotationArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<short> teamIdArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<TeamManager.TeamData> teamDataArray;

            public void Execute(int index, TransformAccess transform)
            {
                if (transform.isValid == false)
                    return;
                var flag = flagList[index];
                if (flag.IsSet(Flag_Enable) == false)
                    return;
                if (flag.IsSet(Flag_Read) == false)
                    return;

                int teamId = teamIdArray[index];
                var tdata = teamDataArray[teamId];
                if (tdata.IsCullingInvisible)
                    return;

                transform.GetPositionAndRotation(out var pos, out var rot);
                float4x4 LtoW = transform.localToWorldMatrix;

                positionArray[index] = pos;
                rotationArray[index] = rot;
                localPositionArray[index] = transform.localPosition;
                localRotationArray[index] = transform.localRotation;
                localScaleArray[index] = transform.localScale;

                var irot = math.inverse(rot);
                var m2 = math.mul(new float4x4(irot, float3.zero), LtoW);
                var scl = new float3(m2.c0.x, m2.c1.y, m2.c2.z);
                scaleList[index] = scl;



                localToWorldMatrixArray[index] = LtoW;

                if ((tdata.IsFixedUpdate && fixedUpdateCount > 0) || tdata.IsFixedUpdate == false)
                {
                    baseLocalPositionArray[index] = transform.localPosition;
                    baseLocalRotationArray[index] = transform.localRotation;
                }

            }
        }

        public JobHandle WriteTransformSchedule(JobHandle jobHandle)
        {
            var job = new WriteTransformJob()
            {
                flagList = flagArray.GetNativeArray(),
                worldPositions = positionArray.GetNativeArray(),
                worldRotations = rotationArray.GetNativeArray(),
                localPositions = localPositionArray.GetNativeArray(),
                localRotations = localRotationArray.GetNativeArray(),

                teamIdArray = teamIdArray.GetNativeArray(),

                teamDataArray = MagicaManager.Team.teamDataArray.GetNativeArray(),
            };
            jobHandle = job.Schedule(transformAccessArray, jobHandle);

            return jobHandle;
        }

        [BurstCompile]
        struct WriteTransformJob : IJobParallelForTransform
        {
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

            [Unity.Collections.ReadOnly]
            public NativeArray<short> teamIdArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<TeamManager.TeamData> teamDataArray;

            public void Execute(int index, TransformAccess transform)
            {
                if (transform.isValid == false)
                    return;
                var flag = flagList[index];
                if (flag.IsSet(Flag_Enable) == false)
                    return;

                int teamId = teamIdArray[index];
                var tdata = teamDataArray[teamId];

                if (tdata.IsCullingInvisible)
                    return;

                if (tdata.IsScaleSuspend)
                    return;

                if (tdata.flag.IsSet(TeamManager.Flag_SkipWriting))
                    return;

                if (flag.IsSet(Flag_WorldRotWrite))
                {
                    transform.rotation = worldRotations[index];

                    if (tdata.IsSpring)
                    {
                        transform.position = worldPositions[index];
                    }
                }
                else if (flag.IsSet(Flag_LocalPosRotWrite))
                {
                    transform.SetLocalPositionAndRotation(localPositions[index], localRotations[index]);

                }
            }
        }

        internal int AddComponentTransform(Transform t)
        {
            if (isValid == false)
                return -1;
            Debug.Assert(t);

            int index = componentPositionArray.Add(float3.zero).startIndex;
            componentMinScaleArray.Add(1);

            int nowcnt = componentTransformAccessArray.length;
            if (index < nowcnt)
                componentTransformAccessArray[index] = t;
            else
                componentTransformAccessArray.Add(t);

            return index;
        }

        internal void RemoveComponentTransform(int index)
        {
            if (isValid == false)
                return;
            if (index < 0)
                return;

            componentPositionArray.Remove(index);
            componentMinScaleArray.Remove(index);

            componentTransformAccessArray[index] = null;
        }

        internal JobHandle ReadComponentTransform(JobHandle jobHandle)
        {
            if (componentPositionArray.Count > 0)
            {
                var job = new ReadComponentTransformJob()
                {
                    positionArray = componentPositionArray.GetNativeArray(),
                    minScaleArray = componentMinScaleArray.GetNativeArray(),
                };
                jobHandle = job.ScheduleReadOnly(componentTransformAccessArray, 16, jobHandle);
            }

            return jobHandle;
        }

        [BurstCompile]
        struct ReadComponentTransformJob : IJobParallelForTransform
        {
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> positionArray;
            [Unity.Collections.WriteOnly]
            public NativeArray<float> minScaleArray;

            public void Execute(int index, TransformAccess transform)
            {
                if (transform.isValid == false)
                    return;

                positionArray[index] = transform.position;

                float3 scl = transform.localToWorldMatrix.lossyScale;
                float minScale = math.cmin(math.abs(scl));
                minScaleArray[index] = minScale;

            }
        }


        public void InformationLog(StringBuilder allsb)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"========== Transform Manager ==========");
            if (IsValid() == false)
            {
                sb.AppendLine($"Transform Manager. Invalid.");
            }
            else
            {
                int tcnt = transformAccessArray.isCreated ? transformAccessArray.length : 0;
                sb.AppendLine($"Transform Manager. Length:{tcnt}");
                sb.AppendLine($"  -flagArray:{flagArray.ToSummary()}");
                sb.AppendLine($"  -initLocalPositionArray:{initLocalPositionArray.ToSummary()}");
                sb.AppendLine($"  -initLocalRotationArray:{initLocalRotationArray.ToSummary()}");
                sb.AppendLine($"  -baseLocalPositionArray:{baseLocalPositionArray.ToSummary()}");
                sb.AppendLine($"  -baseLocalRotationArray:{baseLocalRotationArray.ToSummary()}");
                sb.AppendLine($"  -positionArray:{positionArray.ToSummary()}");
                sb.AppendLine($"  -rotationArray:{rotationArray.ToSummary()}");
                sb.AppendLine($"  -scaleArray:{scaleArray.ToSummary()}");
                sb.AppendLine($"  -localPositionArray:{localPositionArray.ToSummary()}");
                sb.AppendLine($"  -localRotationArray:{localRotationArray.ToSummary()}");
                sb.AppendLine($"  -localScaleArray:{localScaleArray.ToSummary()}");
                sb.AppendLine($"  -localToWorldMatirxArray:{localToWorldMatrixArray.ToSummary()}");
                sb.AppendLine($"  -teamIdArray:{teamIdArray.ToSummary()}");

                if (transformAccessArray.isCreated)
                {
                    for (int i = 0; i < tcnt; i++)
                    {
                        var t = transformAccessArray[i];
                        var flag = flagArray[i];
                        var teamId = teamIdArray[i];
                        sb.Append($"  [{i}] team:{teamId} (");
                        sb.Append(flag.IsSet(Flag_Enable) ? "E" : "");
                        sb.Append(flag.IsSet(Flag_Restore) ? "R" : "");
                        sb.Append(flag.IsSet(Flag_Read) ? "r" : "");
                        sb.Append(flag.IsSet(Flag_WorldRotWrite) ? "W" : "");
                        sb.Append(flag.IsSet(Flag_LocalPosRotWrite) ? "w" : "");
                        if (t)
                            sb.AppendLine($") {t.name}");
                        else
                            sb.AppendLine($") (null)");
                    }
                }

                tcnt = componentTransformAccessArray.isCreated ? componentTransformAccessArray.length : 0;
                sb.AppendLine($"Component Transform Manager. Length:{tcnt}");
                sb.AppendLine($"  -componentPositionArray:{componentPositionArray.ToSummary()}");
                sb.AppendLine($"  -componentMinScaleArray:{componentMinScaleArray.ToSummary()}");
                if (componentTransformAccessArray.isCreated)
                {
                    for (int i = 0; i < tcnt; i++)
                    {
                        var t = componentTransformAccessArray[i];
                        var flag = flagArray[i];
                        var teamId = teamIdArray[i];
                        sb.Append($"  [{i}] team:{teamId} (");
                        sb.Append(flag.IsSet(Flag_Enable) ? "E" : "");
                        sb.Append(flag.IsSet(Flag_Restore) ? "R" : "");
                        sb.Append(flag.IsSet(Flag_Read) ? "r" : "");
                        sb.Append(flag.IsSet(Flag_WorldRotWrite) ? "W" : "");
                        sb.Append(flag.IsSet(Flag_LocalPosRotWrite) ? "w" : "");
                        if (t)
                            sb.AppendLine($") {t.name}");
                        else
                            sb.AppendLine($") (null)");
                    }
                }
            }
            sb.AppendLine();
            Debug.Log(sb.ToString());
            allsb.Append(sb);
        }
    }
}
