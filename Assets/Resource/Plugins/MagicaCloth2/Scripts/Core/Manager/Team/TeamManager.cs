// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using System.Text;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace MagicaCloth2
{
    public class TeamManager : IManager, IValid
    {
        public const int Flag_Valid = 0;
        public const int Flag_Enable = 1;
        public const int Flag_Reset = 2;
        public const int Flag_TimeReset = 3;
        public const int Flag_SyncSuspend = 4;
        public const int Flag_Running = 5;
        public const int Flag_Synchronization = 6;
        public const int Flag_StepRunning = 7;
        public const int Flag_Exit = 8;
        public const int Flag_KeepTeleport = 9;
        public const int Flag_InertiaShift = 10;
        public const int Flag_CameraCullingInvisible = 11;
        public const int Flag_CameraCullingKeep = 12;
        public const int Flag_Spring = 13;
        public const int Flag_SkipWriting = 14;
        public const int Flag_Anchor = 15;
        public const int Flag_AnchorReset = 16;
        public const int Flag_NegativeScale = 17;
        public const int Flag_NegativeScaleTeleport = 18;
        public const int Flag_DistanceCullingInvisible = 19;
        public const int Flag_RestoreTransformOnlyOnec = 20;
        public const int Flag_Tangent = 21;
        public const int Flag_ScaleSuspent = 22;

        public const int Flag_Self_PointPrimitive = 32;
        public const int Flag_Self_EdgePrimitive = 33;
        public const int Flag_Self_TrianglePrimitive = 34;

        public const int Flag_Self_EdgeEdge = 35;
        public const int Flag_Sync_EdgeEdge = 36;
        public const int Flag_PSync_EdgeEdge = 37;

        public const int Flag_Self_PointTriangle = 38;
        public const int Flag_Sync_PointTriangle = 39;
        public const int Flag_PSync_PointTriangle = 40;

        public const int Flag_Self_TrianglePoint = 41;
        public const int Flag_Sync_TrianglePoint = 42;
        public const int Flag_PSync_TrianglePoint = 43;

        public const int Flag_Self_EdgeTriangleIntersect = 44;
        public const int Flag_Sync_EdgeTriangleIntersect = 45;
        public const int Flag_PSync_EdgeTriangleIntersect = 46;
        public const int Flag_Self_TriangleEdgeIntersect = 47;
        public const int Flag_Sync_TriangleEdgeIntersect = 48;
        public const int Flag_PSync_TriangleEdgeIntersect = 49;

        public struct TeamData
        {
            public BitField64 flag;

            public ClothUpdateMode originalUpdateMode;

            public ClothUpdateMode updateMode;


            public float frameDeltaTime;

            public float time;

            public float oldTime;

            public float nowUpdateTime;

            public float oldUpdateTime;

            public float frameUpdateTime;

            public float frameOldTime;

            public float timeScale;

            public float nowTimeScale;

            public int updateCount;

            public int skipCount;

            public float frameInterpolation;

            public float gravityRatio;

            public float gravityDot;

            public int centerTransformIndex;



            public int distanceReferenceObjectId;

            public int componentTransformIndex;

            public float3 initScale;
            public float scaleRatio;

            public float negativeScaleSign;
            public float3 negativeScaleDirection;
            public float3 negativeScaleChange;
            public float2 negativeScaleTriangleSign;
            public float4 negativeScaleQuaternionValue;

            public int componentId;

            public int syncTeamId;

            public FixedList32Bytes<int> syncParentTeamId;

            public int syncCenterTransformIndex;

            public int interlockingAnimatorId;

            public float animationPoseRatio;

            public float velocityWeight;

            public float distanceWeight;

            public float blendWeight;

            public ClothForceMode forceMode;

            public float3 impactForce;

            public VirtualMesh.MeshType proxyMeshType;

            public DataChunk proxyTransformChunk;

            public DataChunk proxyCommonChunk;


            public DataChunk proxyVertexChildDataChunk;

            public DataChunk proxyTriangleChunk;

            public DataChunk proxyEdgeChunk;

            public DataChunk proxyMeshChunk;

            public DataChunk proxyBoneChunk;

            public DataChunk proxySkinBoneChunk;

            public DataChunk baseLineChunk;

            public DataChunk baseLineDataChunk;

            public DataChunk fixedDataChunk;


            public DataChunk particleChunk;

            public DataChunk colliderChunk;

            public DataChunk colliderTransformChunk;

            public int colliderCount;

            public DataChunk distanceStartChunk;
            public DataChunk distanceDataChunk;

            public DataChunk bendingPairChunk;

            public DataChunk selfPointChunk;
            public DataChunk selfEdgeChunk;
            public DataChunk selfTriangleChunk;
            public float selfGridSize;
            public int selfPointGridCount;
            public int selfEdgeGridCount;
            public int selfTriangleGridCount;
            public float selfMaxPrimitiveSize;

            public bool IsFixedUpdate => updateMode == ClothUpdateMode.UnityPhysics;

            public bool IsUnscaled => updateMode == ClothUpdateMode.Unscaled;


            public bool IsValid => flag.IsSet(Flag_Valid);

            public bool IsEnable => flag.IsSet(Flag_Enable);

            public bool IsProcess => IsEnable && flag.IsSet(Flag_SyncSuspend) == false && IsCullingInvisible == false && IsScaleSuspend == false;

            public bool IsReset => flag.IsSet(Flag_Reset);

            public bool IsKeepReset => flag.IsSet(Flag_KeepTeleport);

            public bool IsInertiaShift => flag.IsSet(Flag_InertiaShift);

            public bool IsRunning => flag.IsSet(Flag_Running);

            public bool IsStepRunning => flag.IsSet(Flag_StepRunning);

            public bool IsCameraCullingInvisible => flag.IsSet(Flag_CameraCullingInvisible);
            public bool IsCameraCullingKeep => flag.IsSet(Flag_CameraCullingKeep);
            public bool IsDistanceCullingInvisible => flag.IsSet(Flag_DistanceCullingInvisible);
            public bool IsCullingInvisible => IsCameraCullingInvisible || IsDistanceCullingInvisible;
            public bool IsSpring => flag.IsSet(Flag_Spring);
            public bool IsNegativeScale => flag.IsSet(Flag_NegativeScale);
            public bool IsNegativeScaleTeleport => flag.IsSet(Flag_NegativeScaleTeleport);
            public bool IsTangent => flag.IsSet(Flag_Tangent);
            public bool IsScaleSuspend => flag.IsSet(Flag_ScaleSuspent);
            public int ParticleCount => particleChunk.dataLength;

            public int UseColliderCount => colliderCount;
            public int BaseLineCount => baseLineChunk.dataLength;
            public int TriangleCount => proxyTriangleChunk.dataLength;
            public int EdgeCount => proxyEdgeChunk.dataLength;


            public float InitScale => initScale.x;
        }
        public ExNativeArray<TeamData> teamDataArray;

        public ExNativeArray<TeamWindData> teamWindArray;

        public const int MappingDataFlag_ChangePositionNormal = 0;
        public const int MappingDataFlag_ChangeTangent = 1;
        public const int MappingDataFlag_ChangeBoneWeight = 2;
        public const int MappingDataFlag_ModifyBoneWeight = 3;

        public struct MappingData : IValid
        {
            public int teamId;

            public BitField32 flag;

            public int centerTransformIndex;

            public DataChunk mappingCommonChunk;

            public float4x4 toProxyMatrix;
            public quaternion toProxyRotation;

            public bool sameSpace;

            public float4x4 toMappingMatrix;
            public quaternion toMappingRotation;

            public float scaleRatio;

            public int renderDataWorkIndex;

            public bool IsValid()
            {
                return teamId > 0;
            }

            public int VertexCount => mappingCommonChunk.dataLength;
        }
        public ExNativeArray<MappingData> mappingDataArray;

        public ExNativeArray<FixedList64Bytes<short>> teamMappingIndexArray;

        public NativeReference<int4> teamStatus;

        public ExNativeArray<ClothParameters> parameterArray;

        public ExNativeArray<InertiaConstraint.CenterData> centerDataArray;

        public int MappingCount => mappingDataArray?.Count ?? 0;

        HashSet<int> enableTeamSet = new HashSet<int>();

        Dictionary<int, ClothProcess> clothProcessDict = new Dictionary<int, ClothProcess>();

        public int TeamCount => teamDataArray?.Count ?? 0;

        public int TrueTeamCount => clothProcessDict.Count;

        public int ActiveTeamCount => enableTeamSet.Count;

        public int TeamMaxUpdateCount => teamStatus.Value.x;

        bool isValid;

        internal int edgeColliderCollisionCount;

        internal NativeReference<int> edgeColliderCollisionCountBuff;
        internal NativeParallelHashMap<int, int> comp2SuspendCounterMap;
        internal NativeParallelHashMap<int, int> comp2TeamIdMap;
        internal NativeParallelHashMap<int, int> comp2SyncPartnerCompMap;
        internal NativeParallelHashMap<int, int> comp2SyncTopCompMap;

        internal NativeList<int> batchNormalClothTeamList;
        internal NativeList<int> batchSplitClothTeamList;

        internal List<ClothProcess> parameterDirtyList;
        internal List<ClothProcess> skipWritingDirtyList;
        internal NativeList<int> cullingDirtyList;
        internal NativeParallelHashSet<int> selfCollisionUpdateSet;
        internal NativeParallelHashMap<int, int> animatorUpdateModeMap;

        internal ExSimpleNativeArray<int> teamAnchorTransformIndexArray;
        internal ExSimpleNativeArray<int> teamDistanceTransformIndexArray;
        internal NativeParallelHashMap<int, float3> transformPositionMap;
        internal NativeParallelHashMap<int, quaternion> transformRotationMap;

        internal HashSet<MagicaCloth> cameraCullingClothSet = new HashSet<MagicaCloth>(256);

        public void Dispose()
        {
            MonitoringProcess(true);

            isValid = false;

            teamDataArray?.Dispose();
            teamWindArray?.Dispose();
            mappingDataArray?.Dispose();
            teamMappingIndexArray?.Dispose();
            parameterArray?.Dispose();
            centerDataArray?.Dispose();

            teamDataArray = null;
            teamWindArray = null;
            mappingDataArray = null;
            teamMappingIndexArray = null;
            parameterArray = null;
            centerDataArray = null;

            if (teamStatus.IsCreated)
                teamStatus.Dispose();

            enableTeamSet.Clear();
            clothProcessDict.Clear();

            if (edgeColliderCollisionCountBuff.IsCreated)
                edgeColliderCollisionCountBuff.Dispose();
            comp2SuspendCounterMap.MC2DisposeSafe();
            comp2TeamIdMap.MC2DisposeSafe();
            comp2SyncPartnerCompMap.MC2DisposeSafe();
            comp2SyncTopCompMap.MC2DisposeSafe();

            if (batchNormalClothTeamList.IsCreated)
                batchNormalClothTeamList.Dispose();
            if (batchSplitClothTeamList.IsCreated)
                batchSplitClothTeamList.Dispose();

            parameterDirtyList?.Clear();
            skipWritingDirtyList?.Clear();
            if (cullingDirtyList.IsCreated)
                cullingDirtyList.Dispose();
            if (selfCollisionUpdateSet.IsCreated)
                selfCollisionUpdateSet.Dispose();
            animatorUpdateModeMap.MC2DisposeSafe();

            teamAnchorTransformIndexArray?.Dispose();
            teamDistanceTransformIndexArray?.Dispose();
            transformPositionMap.MC2DisposeSafe();
            transformRotationMap.MC2DisposeSafe();

            cameraCullingClothSet.Clear();


            MagicaManager.afterUpdateDelegate -= MonitoringProcessUpdate;
        }

        public void EnterdEditMode()
        {
            Dispose();
        }

        public void Initialize()
        {
            Dispose();

            const int capacity = 32;
            teamDataArray = new ExNativeArray<TeamData>(capacity);
            teamWindArray = new ExNativeArray<TeamWindData>(capacity);
            mappingDataArray = new ExNativeArray<MappingData>(capacity);
            teamMappingIndexArray = new ExNativeArray<FixedList64Bytes<short>>(capacity);
            parameterArray = new ExNativeArray<ClothParameters>(capacity);
            centerDataArray = new ExNativeArray<InertiaConstraint.CenterData>(capacity);

            var gteam = new TeamData();
            teamDataArray.Add(gteam);
            teamWindArray.Add(new TeamWindData());
            teamMappingIndexArray.Add(new FixedList64Bytes<short>());
            parameterArray.Add(new ClothParameters());
            centerDataArray.Add(new InertiaConstraint.CenterData());

            teamStatus = new NativeReference<int4>(Allocator.Persistent);


            edgeColliderCollisionCountBuff = new NativeReference<int>(Allocator.Persistent);
            comp2SuspendCounterMap = new NativeParallelHashMap<int, int>(256, Allocator.Persistent);
            comp2TeamIdMap = new NativeParallelHashMap<int, int>(256, Allocator.Persistent);
            comp2SyncPartnerCompMap = new NativeParallelHashMap<int, int>(256, Allocator.Persistent);
            comp2SyncTopCompMap = new NativeParallelHashMap<int, int>(256, Allocator.Persistent);

            batchNormalClothTeamList = new NativeList<int>(Allocator.Persistent);
            batchSplitClothTeamList = new NativeList<int>(Allocator.Persistent);

            parameterDirtyList = new List<ClothProcess>(128);
            skipWritingDirtyList = new List<ClothProcess>(128);
            cullingDirtyList = new NativeList<int>(128, Allocator.Persistent);
            selfCollisionUpdateSet = new NativeParallelHashSet<int>(256, Allocator.Persistent);
            animatorUpdateModeMap = new NativeParallelHashMap<int, int>(128, Allocator.Persistent);

            teamAnchorTransformIndexArray = new ExSimpleNativeArray<int>(256, true);
            teamDistanceTransformIndexArray = new ExSimpleNativeArray<int>(256, true);
            transformPositionMap = new NativeParallelHashMap<int, float3>(32, Allocator.Persistent);
            transformRotationMap = new NativeParallelHashMap<int, quaternion>(32, Allocator.Persistent);

            MagicaManager.afterUpdateDelegate += MonitoringProcessUpdate;

            isValid = true;
        }

        public bool IsValid()
        {
            return isValid;
        }

        internal int AddTeam(ClothProcess cprocess, ClothParameters clothParams)
        {
            if (isValid == false)
                return 0;


            var team = new TeamData();
            team.componentId = cprocess.cloth.GetInstanceID();
            team.flag.SetBits(Flag_Valid, true);
            team.flag.SetBits(Flag_Reset, true);
            team.flag.SetBits(Flag_TimeReset, true);
            team.originalUpdateMode = cprocess.cloth.SerializeData.updateMode;
            team.updateMode = cprocess.cloth.SerializeData.updateMode;
            team.timeScale = 1.0f;
            team.initScale = cprocess.clothTransformRecord.scale;
            team.scaleRatio = 1.0f;
            team.negativeScaleSign = 1;
            team.negativeScaleDirection = 1;
            team.negativeScaleChange = 1;
            team.negativeScaleQuaternionValue = 1;
            team.negativeScaleTriangleSign = 1;
            team.animationPoseRatio = cprocess.cloth.SerializeData.animationPoseRatio;
            team.distanceWeight = 1;
            team.componentTransformIndex = MagicaManager.Bone.AddComponentTransform(cprocess.cloth.transform);
            var c = teamDataArray.Add(team);
            int teamId = c.startIndex;

            if (teamId >= Define.System.MaximumTeamCount)
            {
                Develop.LogError($"Cannot create more than {Define.System.MaximumTeamCount} teams.");
                teamDataArray.Remove(c);
                return 0;
            }

            var wind = new TeamWindData();
            wind.movingWind.time = -Define.System.WindMaxTime;
            teamWindArray.Add(wind);

            teamMappingIndexArray.Add(new FixedList64Bytes<short>());

            parameterArray.Add(clothParams);

            var cdata = new InertiaConstraint.CenterData();
            cdata.frameLocalPosition = cprocess.ProxyMeshContainer.shareVirtualMesh.localCenterPosition.Value;
            centerDataArray.Add(cdata);

            clothProcessDict.Add(teamId, cprocess);

            return teamId;
        }

        internal void RemoveTeam(int teamId)
        {
            if (isValid == false || teamId == 0)
                return;

            ref var tdata = ref GetTeamDataRef(teamId);
            if (tdata.syncTeamId > 0 && ContainsTeamData(tdata.syncTeamId))
            {
                ref var stdata = ref GetTeamDataRef(tdata.syncTeamId);
                RemoveSyncParent(ref stdata, teamId);
            }

            MagicaManager.Bone.RemoveComponentTransform(tdata.componentTransformIndex);

            var c = new DataChunk(teamId);
            teamDataArray.RemoveAndFill(c);
            teamWindArray.RemoveAndFill(c);
            teamMappingIndexArray.RemoveAndFill(c, new FixedList64Bytes<short>());
            parameterArray.Remove(c);
            centerDataArray.Remove(c);

            teamAnchorTransformIndexArray[teamId] = 0;
            teamDistanceTransformIndexArray[teamId] = 0;

            clothProcessDict.Remove(teamId);
        }

        public void SetEnable(int teamId, bool sw)
        {
            if (isValid == false || teamId == 0)
                return;
            ref var team = ref teamDataArray.GetRef(teamId);
            team.flag.SetBits(Flag_Enable, sw);
            team.flag.SetBits(Flag_Reset, sw);

            if (sw)
                enableTeamSet.Add(teamId);
            else
                enableTeamSet.Remove(teamId);

            if (sw == false)
                team.flag.SetBits(Flag_RestoreTransformOnlyOnec, true);

            MagicaManager.Collider.EnableTeamCollider(teamId);

            MagicaManager.Bone.EnableTransform(team.centerTransformIndex, sw);

            MagicaManager.Bone.EnableTransform(team.proxyTransformChunk, sw);
        }

        public bool IsEnable(int teamId)
        {
            return enableTeamSet.Contains(teamId);
        }

        internal void SetSkipWriting(int teamId, bool sw)
        {
            if (isValid == false || teamId == 0)
                return;
            ref var team = ref teamDataArray.GetRef(teamId);
            team.flag.SetBits(Flag_SkipWriting, sw);
        }

        public bool ContainsTeamData(int teamId)
        {
            return teamId >= 0 && clothProcessDict.ContainsKey(teamId);
        }

        public ref TeamData GetTeamDataRef(int teamId)
        {
            return ref teamDataArray.GetRef(teamId);
        }

        public ref FixedList64Bytes<short> GetTeamMappingRef(int teamId)
        {
            return ref teamMappingIndexArray.GetRef(teamId);
        }

        public ref ClothParameters GetParametersRef(int teamId)
        {
            return ref parameterArray.GetRef(teamId);
        }

        internal ref InertiaConstraint.CenterData GetCenterDataRef(int teamId)
        {
            return ref centerDataArray.GetRef(teamId);
        }

        internal ref MappingData GetMappingDataRef(int mindex)
        {
            return ref mappingDataArray.GetRef(mindex);
        }

        public ClothProcess GetClothProcess(int teamId)
        {
            if (clothProcessDict.ContainsKey(teamId))
                return clothProcessDict[teamId];
            else
                return null;
        }

        static readonly ProfilerMarker teamCameraCullingPreProfiler = new ProfilerMarker("CameraCullingPre");
        static readonly ProfilerMarker teamCameraCullingProfiler = new ProfilerMarker("CameraCullingPost");

        internal void CameraCullingPreProcess()
        {
            teamCameraCullingPreProfiler.Begin();

            var cm = MagicaManager.Cloth;

            cameraCullingClothSet.Clear();
            foreach (var cprocess in cm.clothSet)
            {
                if (cprocess.IsEnable == false)
                    continue;
                if (cprocess.IsRunning() == false)
                    continue;


                MagicaCloth jugeCloth = cprocess.SyncTopCloth != null ? cprocess.SyncTopCloth : cprocess.cloth;
                CullingSettings jugeSettings = jugeCloth.SerializeData.cullingSettings;
                ClothProcess jugeProcess = jugeCloth.Process;

                var cullingMode = jugeSettings.cameraCullingMode;
                if (cullingMode == CullingSettings.CameraCullingMode.AnimatorLinkage)
                {
                    if (jugeProcess.interlockingAnimator)
                    {
                        switch (jugeProcess.interlockingAnimator.cullingMode)
                        {
                            case AnimatorCullingMode.AlwaysAnimate:
                                cullingMode = CullingSettings.CameraCullingMode.Off;
                                break;
                            case AnimatorCullingMode.CullCompletely:
                                cullingMode = CullingSettings.CameraCullingMode.Keep;
                                break;
                            case AnimatorCullingMode.CullUpdateTransforms:
                                cullingMode = CullingSettings.CameraCullingMode.Reset;
                                break;
                        }
                    }
                    else
                        cullingMode = CullingSettings.CameraCullingMode.Off;
                }

                if (jugeCloth == null || cullingMode == CullingSettings.CameraCullingMode.Off)
                {
                    cprocess.cameraCullingAnimator = null;
                    cprocess.cameraCullingRenderers = null;
                }
                else
                {
                    Animator jugeAnimator = null;
                    List<Renderer> jugeRenderers = jugeSettings.cameraCullingRenderers;
                    if (jugeSettings.cameraCullingMethod == CullingSettings.CameraCullingMethod.AutomaticRenderer)
                    {
                        jugeAnimator = jugeCloth.Process.interlockingAnimator;
                        jugeRenderers = jugeCloth.Process.interlockingAnimatorRenderers;
                    }
                    cprocess.cameraCullingAnimator = jugeAnimator;
                    cprocess.cameraCullingRenderers = jugeRenderers;
                }
                cprocess.cameraCullingMode = cullingMode;

                cameraCullingClothSet.Add(cprocess.cloth);
            }

            teamCameraCullingPreProfiler.End();
        }

        internal void CameraCullingPostProcess()
        {
            teamCameraCullingProfiler.Begin();

            var cm = MagicaManager.Cloth;
            cm.ClearVisibleDict();

            foreach (var cloth in cameraCullingClothSet)
            {
                if (cloth == null)
                    continue;

                var cprocess = cloth.Process;

                bool oldInvisible = cprocess.cameraCullingOldInvisible;
                bool invisible;

                if (cprocess.cameraCullingAnimator == null && cprocess.cameraCullingRenderers == null)
                {
                    invisible = false;
                }
                else
                {
                    invisible = !cm.CheckVisible(cprocess.cameraCullingAnimator, cprocess.cameraCullingRenderers);
                }

                if (oldInvisible != invisible)
                {
                    int teamId = cprocess.TeamId;
                    ref var tdata = ref GetTeamDataRef(teamId);

                    tdata.flag.SetBits(Flag_CameraCullingInvisible, invisible);
                    tdata.flag.SetBits(Flag_CameraCullingKeep, false);

                    cprocess.SetState(ClothProcess.State_CameraCullingInvisible, invisible);
                    cprocess.SetState(ClothProcess.State_CameraCullingKeep, false);
                    cprocess.cameraCullingOldInvisible = invisible;

                    if (invisible)
                    {
                        switch (cprocess.cameraCullingMode)
                        {
                            case CullingSettings.CameraCullingMode.Reset:
                            case CullingSettings.CameraCullingMode.Off:
                                tdata.flag.SetBits(Flag_Reset, true);
                                break;
                            case CullingSettings.CameraCullingMode.Keep:
                                tdata.flag.SetBits(Flag_CameraCullingKeep, true);
                                cprocess.SetState(ClothProcess.State_CameraCullingKeep, true);
                                break;
                        }
                    }

                    cprocess.UpdateRendererUse();
                }
            }
            cameraCullingClothSet.Clear();

            teamCameraCullingProfiler.End();
        }

        static readonly ProfilerMarker startClothUpdateComponentProfiler = new ProfilerMarker("StartClothUpdate.Component");

        internal void AlwaysTeamUpdate()
        {
            var cm = MagicaManager.Cloth;
            var tm = MagicaManager.Time;
            var rm = MagicaManager.Render;
            var bm = MagicaManager.Bone;
            var sm = MagicaManager.Simulation;

            edgeColliderCollisionCount = 0;
            edgeColliderCollisionCountBuff.Value = 0;
            cm.ClearVisibleDict();
            selfCollisionUpdateSet.Clear();
            teamAnchorTransformIndexArray.SetLength(TeamCount);
            teamDistanceTransformIndexArray.SetLength(TeamCount);
            transformPositionMap.Clear();
            transformRotationMap.Clear();
            cullingDirtyList.Clear();
            batchNormalClothTeamList.Clear();
            batchSplitClothTeamList.Clear();

            for (int i = 0; i < parameterDirtyList.Count;)
            {
                var cprocess = parameterDirtyList[i];
                if (cprocess == null)
                {
                    parameterDirtyList.RemoveAt(i);
                    continue;
                }
                if (cprocess.IsEnable == false)
                {
                    i++;
                    continue;
                }

                MagicaManager.Collider.UpdateColliders(cprocess);

                cprocess.UpdateCullingAnimatorAndRenderers();

                int teamId = cprocess.TeamId;
                ref var tdata = ref GetTeamDataRef(teamId);
                var cloth = cprocess.cloth;

                tdata.interlockingAnimatorId = cprocess.interlockingAnimator != null ? cprocess.interlockingAnimator.GetInstanceID() : 0;

                cprocess.SyncParameters();
                parameterArray[teamId] = cprocess.parameters;
                tdata.originalUpdateMode = cloth.SerializeData.updateMode;
                tdata.updateMode = cloth.SerializeData.updateMode;
                tdata.animationPoseRatio = cloth.SerializeData.animationPoseRatio;
                tdata.flag.SetBits(Flag_Spring, cprocess.clothType == ClothProcess.ClothType.BoneSpring && cprocess.parameters.springConstraint.springPower > 0.0f);

                selfCollisionUpdateSet.Add(teamId);

                tdata.flag.SetBits(Flag_Tangent, cloth.SerializeData.meshWriteMode == ClothMeshWriteMode.PositionAndNormalTangent);
                cprocess.SetState(ClothProcess.State_UpdateTangent, tdata.flag.IsSet(Flag_Tangent));

                parameterDirtyList.RemoveAt(i);
            }

            for (int i = 0; i < skipWritingDirtyList.Count;)
            {
                var cprocess = skipWritingDirtyList[i];
                if (cprocess == null)
                {
                    skipWritingDirtyList.RemoveAt(i);
                    continue;
                }
                if (cprocess.IsEnable == false)
                {
                    i++;
                    continue;
                }

                bool skipWriting = cprocess.IsState(ClothProcess.State_SkipWriting);

                int teamId = cprocess.TeamId;
                ref var tdata = ref GetTeamDataRef(teamId);

                tdata.flag.SetBits(Flag_SkipWriting, skipWriting);

                foreach (var rinfo in cprocess.renderMeshInfoList)
                {
                    var renderData = rm.GetRendererData(rinfo.renderHandle);
                    renderData.UpdateSkipWriting();
                }

                skipWritingDirtyList.RemoveAt(i);
            }

#if true
            var job1 = new AlwaysTeamUpdatePreJob()
            {
                teamDataArray = teamDataArray.GetNativeArray(),
                parameterArray = parameterArray.GetNativeArray(),

                comp2SuspendCounterMap = comp2SuspendCounterMap,
                comp2TeamIdMap = comp2TeamIdMap,
                comp2SyncPartnerCompMap = comp2SyncPartnerCompMap,
                comp2SyncTopCompMap = comp2SyncTopCompMap,
                selfCollisionUpdateSet = selfCollisionUpdateSet,
                edgeColliderCollisionCountBuff = edgeColliderCollisionCountBuff,
            };
            var jobHandle1 = job1.Schedule();

            var jobHandle2 = bm.ReadComponentTransform(default);

            JobHandle.ScheduleBatchedJobs();
#endif

            startClothUpdateComponentProfiler.Begin();
            animatorUpdateModeMap.Clear();
            foreach (var cprocess in cm.clothSet)
            {
                if (cprocess.TeamId == 0)
                    continue;

                if (cprocess.interlockingAnimator)
                {
                    int animatorId = cprocess.interlockingAnimator.GetInstanceID();
                    if (animatorUpdateModeMap.ContainsKey(animatorId) == false)
                    {
                        animatorUpdateModeMap.Add(animatorId, (int)cprocess.interlockingAnimator.updateMode);
                    }
                }

                var refCloth = cprocess.SyncTopCloth != null ? cprocess.SyncTopCloth : cprocess.cloth;
                var sdata = refCloth.SerializeData;

#if true
                var anchorTransform = sdata.inertiaConstraint.anchor;
                int anchorTransformId = anchorTransform != null ? anchorTransform.GetInstanceID() : 0;
                if (anchorTransformId != 0 && transformPositionMap.ContainsKey(anchorTransformId) == false)
                {
                    transformPositionMap.Add(anchorTransformId, anchorTransform.position);
                    transformRotationMap.Add(anchorTransformId, anchorTransform.rotation);
                }
                if (cprocess.anchorTransformId != anchorTransformId)
                {
                    cprocess.anchorTransformId = anchorTransformId;
                    teamAnchorTransformIndexArray[cprocess.TeamId] = anchorTransformId;
                }

                int distanceObjectId = sdata.cullingSettings.distanceCullingReferenceObject != null ? sdata.cullingSettings.distanceCullingReferenceObject.GetInstanceID() : 0;
                if (distanceObjectId != 0 && transformPositionMap.ContainsKey(distanceObjectId) == false)
                {
                    transformPositionMap.Add(distanceObjectId, sdata.cullingSettings.distanceCullingReferenceObject.transform.position);
                }
                if (cprocess.distanceReferenceObjectId != distanceObjectId)
                {
                    cprocess.distanceReferenceObjectId = distanceObjectId;
                    teamDistanceTransformIndexArray[cprocess.TeamId] = distanceObjectId;
                }
#endif
            }

            bool hasMainCamera = Camera.main != null;
            float3 mainCameraPosition = Camera.main ? Camera.main.transform.position : 0;
            transformPositionMap.Add(0, mainCameraPosition);
            startClothUpdateComponentProfiler.End();

            jobHandle1.Complete();
            jobHandle2.Complete();
            edgeColliderCollisionCount = edgeColliderCollisionCountBuff.Value;

            if (selfCollisionUpdateSet.Count() > 0)
            {
                foreach (var teamId in selfCollisionUpdateSet)
                {
                    sm.selfCollisionConstraint.UpdateTeam(teamId);
                }
                selfCollisionUpdateSet.Clear();
            }

#if true
            if (ActiveTeamCount > 0)
            {
                float deltaTime = Time.deltaTime;
                float fixedDeltaTime = tm.FixedUpdateCount * Time.fixedDeltaTime;
                float unscaledDeltaTime = Time.unscaledDeltaTime;


                var postJob = new AlwaysTeamUpdatePostJob()
                {
                    teamCount = TeamCount,
                    unityFrameDeltaTime = deltaTime,
                    unityFrameFixedDeltaTime = fixedDeltaTime,
                    unityFrameUnscaledDeltaTime = unscaledDeltaTime,
                    globalTimeScale = tm.GlobalTimeScale,
                    simulationDeltaTime = tm.SimulationDeltaTime,
                    maxSimmulationCountPerFrame = tm.maxSimulationCountPerFrame,
                    splitProxyMeshVertexCount = sm.splitProxyMeshVertexCount,

                    teamStatus = teamStatus,
                    teamDataArray = teamDataArray.GetNativeArray(),
                    parameterArray = parameterArray.GetNativeArray(),
                    centerDataArray = centerDataArray.GetNativeArray(),

                    componentPositionArray = bm.componentPositionArray.GetNativeArray(),
                    componentMinScaleArray = bm.componentMinScaleArray.GetNativeArray(),
                    hasMainCamera = hasMainCamera,

                    comp2TeamIdMap = comp2TeamIdMap,
                    comp2SyncTopCompMap = comp2SyncTopCompMap,
                    animatorUpdateModeMap = animatorUpdateModeMap,
                    teamAnchorTransformIndexArray = teamAnchorTransformIndexArray.GetNativeArray(),
                    teamDistanceTransformIndexArray = teamDistanceTransformIndexArray.GetNativeArray(),
                    transformPositionMap = transformPositionMap,
                    transformRotationMap = transformRotationMap,
                    cullingDirtyList = cullingDirtyList,

                    batchNormalClothTeamList = batchNormalClothTeamList,
                    batchSplitClothTeamList = batchSplitClothTeamList,
                };
                postJob.Run();

                if (cullingDirtyList.Length > 0)
                {
                    foreach (int teamId in cullingDirtyList)
                    {
                        ref var tdata = ref GetTeamDataRef(teamId);
                        var cprocess = GetClothProcess(teamId);

                        bool invisible = tdata.IsDistanceCullingInvisible;

                        cprocess.SetState(ClothProcess.State_DistanceCullingInvisible, invisible);
                        cprocess.SetState(ClothProcess.State_CameraCullingKeep, false);

                        cprocess.UpdateRendererUse();
                    }
                }
            }
#endif
        }

        [BurstCompile]
        unsafe struct AlwaysTeamUpdatePreJob : IJob
        {
            public NativeArray<TeamData> teamDataArray;
            public NativeArray<ClothParameters> parameterArray;

            public NativeParallelHashMap<int, int> comp2SuspendCounterMap;
            public NativeParallelHashMap<int, int> comp2TeamIdMap;
            public NativeParallelHashMap<int, int> comp2SyncPartnerCompMap;
            public NativeParallelHashMap<int, int> comp2SyncTopCompMap;
            public NativeParallelHashSet<int> selfCollisionUpdateSet;
            public NativeReference<int> edgeColliderCollisionCountBuff;

            public void Execute()
            {
                int edgeColliderCollisionCount = 0;
                TeamData* tt = (TeamData*)teamDataArray.GetUnsafePtr();

                foreach (var kv in comp2TeamIdMap)
                {
                    int teamId = kv.Value;
                    if (teamId == 0)
                        continue;

                    int compId = kv.Key;
                    ref var tdata = ref *(tt + teamId);

                    tdata.flag.SetBits(Flag_RestoreTransformOnlyOnec, false);

                    if (tdata.flag.IsSet(Flag_Enable) == false)
                        continue;

                    bool syncSuspend = true;
                    if (comp2SuspendCounterMap.ContainsKey(compId) == false || comp2SuspendCounterMap[compId] == 0)
                        syncSuspend = false;

                    if (comp2SyncPartnerCompMap.ContainsKey(compId))
                    {
                        int syncCompId = comp2SyncPartnerCompMap[compId];
                        if (comp2TeamIdMap.ContainsKey(syncCompId))
                        {
                            int syncTeamId = comp2TeamIdMap[syncCompId];
                            if (syncTeamId > 0)
                            {
                                ref var syncTeamData = ref *(tt + syncTeamId);
                                int syncSuspendCounter = comp2SuspendCounterMap.ContainsKey(syncCompId) ? comp2SuspendCounterMap[syncCompId] : 0;
                                if (syncTeamData.IsEnable && syncSuspendCounter == 0)
                                    syncSuspend = false;
                            }
                        }
                    }
                    tdata.flag.SetBits(Flag_SyncSuspend, syncSuspend);

                    if (tdata.flag.IsSet(Flag_SyncSuspend))
                        continue;

                    int oldSyncTeamId = tdata.syncTeamId;
                    tdata.syncTeamId = 0;
                    if (comp2SyncPartnerCompMap.ContainsKey(compId))
                    {
                        int syncCompId = comp2SyncPartnerCompMap[compId];
                        if (comp2TeamIdMap.ContainsKey(syncCompId))
                        {
                            int syncTeamId = comp2TeamIdMap[syncCompId];
                            tdata.syncTeamId = syncTeamId;
                        }
                    }
                    tdata.flag.SetBits(Flag_Synchronization, tdata.syncTeamId != 0);
                    tdata.syncCenterTransformIndex = 0;
                    if (oldSyncTeamId != tdata.syncTeamId)
                    {
                        if (oldSyncTeamId > 0)
                        {
                            ref var syncTeamData = ref *(tt + oldSyncTeamId);
                            syncTeamData.syncParentTeamId.MC2RemoveItemAtSwapBack(teamId);
                        }

                        if (tdata.syncTeamId != 0)
                        {
                            ref var syncTeamData = ref *(tt + tdata.syncTeamId);

                            if (syncTeamData.syncParentTeamId.Length == syncTeamData.syncParentTeamId.Capacity)
                            {
                            }
                            else
                                syncTeamData.syncParentTeamId.Add(teamId);

                            tdata.flag.SetBits(Flag_TimeReset, false);

                        }
                        else
                        {
                        }

                        selfCollisionUpdateSet.Add(teamId);
                    }

                    var clothParam = parameterArray[teamId];

                    int syncTopTeamId = 0;
                    if (comp2SyncTopCompMap.ContainsKey(compId))
                    {
                        int syncTopCompId = comp2SyncTopCompMap[compId];
                        if (comp2TeamIdMap.ContainsKey(syncTopCompId))
                        {
                            syncTopTeamId = comp2TeamIdMap[syncTopCompId];
                            ref var syncTeamData = ref *(tt + syncTopTeamId);

                            if (syncTeamData.IsValid)
                            {
                                tdata.originalUpdateMode = syncTeamData.originalUpdateMode;
                                tdata.updateMode = syncTeamData.updateMode;
                                tdata.time = syncTeamData.time;
                                tdata.oldTime = syncTeamData.oldTime;
                                tdata.nowUpdateTime = syncTeamData.nowUpdateTime;
                                tdata.oldUpdateTime = syncTeamData.oldUpdateTime;
                                tdata.frameUpdateTime = syncTeamData.frameUpdateTime;
                                tdata.frameOldTime = syncTeamData.frameOldTime;
                                tdata.timeScale = syncTeamData.timeScale;
                                tdata.updateCount = syncTeamData.updateCount;
                                tdata.frameInterpolation = syncTeamData.frameInterpolation;
                                tdata.skipCount = syncTeamData.skipCount;
                            }

                            var syncClothParam = parameterArray[syncTopTeamId];
                            clothParam.inertiaConstraint.anchorInertia = syncClothParam.inertiaConstraint.anchorInertia;
                            clothParam.inertiaConstraint.worldInertia = syncClothParam.inertiaConstraint.worldInertia;
                            clothParam.inertiaConstraint.movementInertiaSmoothing = syncClothParam.inertiaConstraint.movementInertiaSmoothing;
                            clothParam.inertiaConstraint.movementSpeedLimit = syncClothParam.inertiaConstraint.movementSpeedLimit;
                            clothParam.inertiaConstraint.rotationSpeedLimit = syncClothParam.inertiaConstraint.rotationSpeedLimit;
                            clothParam.inertiaConstraint.teleportMode = syncClothParam.inertiaConstraint.teleportMode;
                            clothParam.inertiaConstraint.teleportDistance = syncClothParam.inertiaConstraint.teleportDistance;
                            clothParam.inertiaConstraint.teleportRotation = syncClothParam.inertiaConstraint.teleportRotation;
                            parameterArray[teamId] = clothParam;

                            tdata.syncCenterTransformIndex = syncTeamData.centerTransformIndex;
                        }
                    }

                    if (clothParam.colliderCollisionConstraint.mode == ColliderCollisionConstraint.Mode.Edge)
                        edgeColliderCollisionCount += tdata.EdgeCount;
                }

                edgeColliderCollisionCountBuff.Value = edgeColliderCollisionCount;
            }
        }

        [BurstCompile]
        struct AlwaysTeamUpdatePostJob : IJob
        {
            public int teamCount;
            public float unityFrameDeltaTime;
            public float unityFrameFixedDeltaTime;
            public float unityFrameUnscaledDeltaTime;
            public float globalTimeScale;
            public float simulationDeltaTime;
            public int maxSimmulationCountPerFrame;
            public int splitProxyMeshVertexCount;

            public NativeReference<int4> teamStatus;
            public NativeArray<TeamData> teamDataArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ClothParameters> parameterArray;
            public NativeArray<InertiaConstraint.CenterData> centerDataArray;

            public NativeArray<float3> componentPositionArray;
            public NativeArray<float> componentMinScaleArray;
            public bool hasMainCamera;

            public NativeParallelHashMap<int, int> comp2TeamIdMap;
            public NativeParallelHashMap<int, int> comp2SyncTopCompMap;
            public NativeParallelHashMap<int, int> animatorUpdateModeMap;
            public NativeArray<int> teamAnchorTransformIndexArray;
            public NativeArray<int> teamDistanceTransformIndexArray;
            public NativeParallelHashMap<int, float3> transformPositionMap;
            public NativeParallelHashMap<int, quaternion> transformRotationMap;
            public NativeList<int> cullingDirtyList;

            public NativeList<int> batchNormalClothTeamList;
            public NativeList<int> batchSplitClothTeamList;

            public void Execute()
            {
                int maxCount = 0;
                int splitPointCollisionCount = 0;
                int splitEdgeCollisionCount = 0;
                int splitSelfCollisionCount = 0;

                for (int teamId = 1; teamId < teamCount; teamId++)
                {
                    var tdata = teamDataArray[teamId];
                    int compId = tdata.componentId;
                    if (tdata.IsEnable == false)
                        continue;
                    if (tdata.flag.IsSet(Flag_SyncSuspend))
                        continue;

                    var param = parameterArray[teamId];

                    tdata.flag.SetBits(Flag_ScaleSuspent, componentMinScaleArray[tdata.componentTransformIndex] < 1e-06f);
                    if (tdata.flag.IsSet(Flag_ScaleSuspent))
                    {
                        teamDataArray[teamId] = tdata;
                        continue;
                    }

                    int anchorTransformIndex = teamAnchorTransformIndexArray[teamId];
                    bool oldAnchor = tdata.flag.IsSet(Flag_Anchor);
                    bool newAnchor = anchorTransformIndex != 0;
                    tdata.flag.SetBits(Flag_Anchor, newAnchor);
                    tdata.flag.SetBits(Flag_AnchorReset, oldAnchor != newAnchor);
                    var cdata = centerDataArray[teamId];
                    cdata.anchorPosition = anchorTransformIndex != 0 ? transformPositionMap[anchorTransformIndex] : float3.zero;
                    cdata.anchorRotation = anchorTransformIndex != 0 ? transformRotationMap[anchorTransformIndex] : quaternion.identity;
                    centerDataArray[teamId] = cdata;

                    DistanceCullingUpdate(teamId, ref tdata, ref param);

                    if (tdata.IsCullingInvisible)
                    {
                        teamDataArray[teamId] = tdata;
                        continue;
                    }

                    int syncTopTeamId = 0;
                    if (comp2SyncTopCompMap.ContainsKey(compId))
                    {
                        int syncTopCompId = comp2SyncTopCompMap[compId];
                        if (comp2TeamIdMap.ContainsKey(syncTopCompId))
                        {
                            syncTopTeamId = comp2TeamIdMap[syncTopCompId];
                        }
                    }
                    if (tdata.originalUpdateMode == ClothUpdateMode.AnimatorLinkage || syncTopTeamId > 0)
                    {
                        var originalUpdateMode = tdata.originalUpdateMode;
                        int animatorId = tdata.interlockingAnimatorId;
                        if (syncTopTeamId > 0)
                        {
                            var syncTeamData = teamDataArray[syncTopTeamId];
                            originalUpdateMode = syncTeamData.originalUpdateMode;
                            animatorId = syncTeamData.interlockingAnimatorId;
                        }

                        switch (originalUpdateMode)
                        {
                            case ClothUpdateMode.Normal:
                            case ClothUpdateMode.UnityPhysics:
                            case ClothUpdateMode.Unscaled:
                                tdata.updateMode = originalUpdateMode;
                                break;
                            case ClothUpdateMode.AnimatorLinkage:
                                if (animatorUpdateModeMap.ContainsKey(animatorId))
                                {
                                    AnimatorUpdateMode aniUpdateMode = (AnimatorUpdateMode)animatorUpdateModeMap[animatorId];
                                    switch (aniUpdateMode)
                                    {
                                        case AnimatorUpdateMode.Normal:
                                            tdata.updateMode = ClothUpdateMode.Normal;
                                            break;
#if UNITY_2023_1_OR_NEWER
                                        case AnimatorUpdateMode.Fixed:
                                            tdata.updateMode = ClothUpdateMode.UnityPhysics;
                                            break;
#else
                                        case AnimatorUpdateMode.AnimatePhysics:
                                            tdata.updateMode = ClothUpdateMode.UnityPhysics;
                                            break;
#endif
                                        case AnimatorUpdateMode.UnscaledTime:
                                            tdata.updateMode = ClothUpdateMode.Unscaled;
                                            break;
                                        default:
                                            tdata.updateMode = ClothUpdateMode.Normal;
                                            break;
                                    }
                                }
                                else
                                    tdata.updateMode = ClothUpdateMode.Normal;
                                break;
                            default:
                                tdata.updateMode = ClothUpdateMode.Normal;
                                break;
                        }
                    }

                    if (tdata.flag.IsSet(Flag_TimeReset))
                    {
                        tdata.time = 0;
                        tdata.oldTime = 0;
                        tdata.nowUpdateTime = 0;
                        tdata.oldUpdateTime = 0;
                        tdata.frameUpdateTime = 0;
                        tdata.frameOldTime = 0;
                    }

                    float frameDeltaTime = tdata.IsFixedUpdate ? unityFrameFixedDeltaTime : (tdata.IsUnscaled ? unityFrameUnscaledDeltaTime : unityFrameDeltaTime);
                    tdata.frameDeltaTime = frameDeltaTime;
                    float deltaTime = frameDeltaTime;

                    float timeScale = tdata.timeScale * (tdata.IsUnscaled ? 1.0f : globalTimeScale);
                    timeScale = tdata.flag.IsSet(Flag_SyncSuspend) ? 0.0f : timeScale;
                    tdata.nowTimeScale = timeScale;

                    float addTime = deltaTime * timeScale;

                    float time = tdata.time + addTime;
                    float interval = time - tdata.nowUpdateTime;

                    int updateCount = (int)(interval / simulationDeltaTime);

                    tdata.updateCount = math.min(updateCount, maxSimmulationCountPerFrame);

                    tdata.skipCount = updateCount - tdata.updateCount;
                    if (tdata.skipCount > 0)
                    {
                        time = time - simulationDeltaTime * tdata.skipCount;
                    }

                    if (tdata.updateCount > 0 && addTime == 0.0f)
                    {
                        tdata.updateCount = 0;
                        tdata.skipCount = 0;
                        tdata.nowUpdateTime = time - simulationDeltaTime + 0.0001f;
                    }

                    if (tdata.updateCount > 0)
                    {
                        tdata.frameOldTime = tdata.frameUpdateTime;
                        tdata.frameUpdateTime = time;

                        tdata.oldUpdateTime = tdata.nowUpdateTime;

                    }
                    tdata.oldTime = tdata.time;
                    tdata.time = time;

                    tdata.flag.SetBits(Flag_Running, tdata.updateCount > 0);

                    teamDataArray[teamId] = tdata;

                    maxCount = math.max(maxCount, tdata.updateCount);


                    bool isSplitTeam = false;
                    bool isSelfCollisionJob = tdata.flag.IsSet(Flag_Self_PointPrimitive)
                        || tdata.flag.IsSet(Flag_Self_EdgePrimitive)
                        || tdata.flag.IsSet(Flag_Self_TrianglePrimitive);
                    if (isSelfCollisionJob)
                    {
                        batchSplitClothTeamList.Add(teamId);
                        isSplitTeam = true;
                        splitSelfCollisionCount++;
                    }
                    else
                    {
                        if (tdata.ParticleCount >= splitProxyMeshVertexCount)
                        {
                            batchSplitClothTeamList.Add(teamId);
                            isSplitTeam = true;
                        }
                        else
                        {
                            batchNormalClothTeamList.Add(teamId);
                        }
                    }

                    if (isSplitTeam && tdata.UseColliderCount > 0)
                    {
                        if (param.colliderCollisionConstraint.mode == ColliderCollisionConstraint.Mode.Point)
                            splitPointCollisionCount++;
                        if (param.colliderCollisionConstraint.mode == ColliderCollisionConstraint.Mode.Edge)
                            splitEdgeCollisionCount++;
                    }
                }

                teamStatus.Value = new int4(maxCount, splitPointCollisionCount, splitEdgeCollisionCount, splitSelfCollisionCount);
            }

            void DistanceCullingUpdate(int teamId, ref TeamData tdata, ref ClothParameters param)
            {
                bool oldInvisible = tdata.IsDistanceCullingInvisible;
                bool invisible;

                if (param.culling.useDistanceCulling)
                {
                    int transformId = teamDistanceTransformIndexArray[teamId];
                    if (transformPositionMap.ContainsKey(transformId))
                    {
                        float3 pos = componentPositionArray[tdata.componentTransformIndex];

                        float3 spos = transformPositionMap[transformId];


                        float dist = math.distance(pos, spos);
                        float cullingDist = param.culling.distanceCullingLength;
                        if (hasMainCamera == false && tdata.componentTransformIndex == 0)
                            cullingDist = 1000000.0f;
                        invisible = dist >= cullingDist;

                        float fadeDist = math.saturate(param.culling.distanceCullingFadeRatio) * cullingDist;
                        tdata.distanceWeight = 1.0f - math.saturate(math.unlerp(cullingDist - fadeDist, cullingDist, dist));
                    }
                    else
                    {
                        invisible = false;
                        tdata.distanceWeight = 1.0f;
                    }
                }
                else
                {
                    invisible = false;
                    tdata.distanceWeight = 1.0f;
                }

                if (oldInvisible != invisible)
                {
                    tdata.flag.SetBits(Flag_DistanceCullingInvisible, invisible);

                    tdata.flag.SetBits(Flag_Reset, true);
                    tdata.flag.SetBits(Flag_CameraCullingKeep, false);

                    cullingDirtyList.Add(teamId);
                }
            }
        }

        internal void RemoveSyncParent(ref TeamData tdata, int parentTeamId)
        {
            tdata.syncParentTeamId.MC2RemoveItemAtSwapBack(parentTeamId);
        }

        HashSet<ClothProcess> monitoringProcessSet = new HashSet<ClothProcess>();
        List<ClothProcess> disposeProcessList = new List<ClothProcess>();

        internal void AddMonitoringProcess(ClothProcess cprocess)
        {
            Develop.Assert(cprocess != null);
            monitoringProcessSet.Add(cprocess);
        }

        internal void RemoveMonitoringProcess(ClothProcess cprocess)
        {
            Develop.Assert(cprocess != null);
            if (monitoringProcessSet.Contains(cprocess))
                monitoringProcessSet.Remove(cprocess);
        }

        void MonitoringProcess(bool force)
        {
            disposeProcessList.Clear();
            foreach (var cprocess in monitoringProcessSet)
            {
                if (cprocess.cloth == null || force)
                {
                    Develop.DebugLog($"Detection MagicaCloth destroy!");
                    disposeProcessList.Add(cprocess);
                }
            }

            if (disposeProcessList.Count > 0)
            {
                disposeProcessList.ForEach(cprocess => cprocess.Dispose());
                disposeProcessList.Clear();
            }
            if (force)
            {
                monitoringProcessSet.Clear();
            }
        }

        void MonitoringProcessUpdate() => MonitoringProcess(false);

        internal static void SimulationCalcCenterAndInertiaAndWind(
            float simulationDeltaTime,

            int teamId,
            ref TeamData tdata,
            ref InertiaConstraint.CenterData cdata,
            ref TeamWindData windData,
            ref ClothParameters param,

            in NativeArray<float3> positions,
            in NativeArray<quaternion> rotations,
            in NativeArray<quaternion> vertexBindPoseRotations,

            in NativeArray<ushort> fixedArray,

            in NativeArray<float3> transformPositionArray,
            in NativeArray<quaternion> transformRotationArray,
            in NativeArray<float3> transformScaleArray,

            int windZoneCount,
            in NativeArray<WindManager.WindData> windDataArray
            )
        {
            int centerTransformIndex = (tdata.syncTeamId != 0 && tdata.flag.IsSet(Flag_Synchronization)) ? tdata.syncCenterTransformIndex : cdata.centerTransformIndex;

            float3 componentWorldPos = transformPositionArray[centerTransformIndex];
            quaternion componentWorldRot = transformRotationArray[centerTransformIndex];
            float3 componentWorldScl = transformScaleArray[cdata.centerTransformIndex];
            cdata.componentWorldPosition = componentWorldPos;
            cdata.componentWorldRotation = componentWorldRot;
            cdata.componentWorldScale = componentWorldScl;

            float componentScaleRatio = math.length(componentWorldScl) / math.length(tdata.initScale);

            float3 oldInverseScaleDirection = tdata.negativeScaleDirection;
            tdata.negativeScaleDirection = math.sign(componentWorldScl);
            tdata.negativeScaleChange = oldInverseScaleDirection * tdata.negativeScaleDirection;
            if (componentWorldScl.x < 0 || componentWorldScl.y < 0 || componentWorldScl.z < 0)
            {
                tdata.negativeScaleSign = -1;
                tdata.negativeScaleQuaternionValue = new float4(-math.sign(componentWorldScl), 1);
                tdata.negativeScaleTriangleSign.x = (componentWorldScl.x < 0 || componentWorldScl.z < 0) ? -1 : 1;
                tdata.negativeScaleTriangleSign.y = componentWorldScl.x < 0 ? -1 : 1;
                tdata.flag.SetBits(Flag_NegativeScale, true);
            }
            else
            {
                tdata.negativeScaleSign = 1;
                tdata.negativeScaleQuaternionValue = 1;
                tdata.negativeScaleTriangleSign = 1;
                tdata.flag.SetBits(Flag_NegativeScale, false);
            }
            if (oldInverseScaleDirection.Equals(tdata.negativeScaleDirection) == false)
            {
                tdata.flag.SetBits(Flag_NegativeScaleTeleport, true);

                float4x4 nowComponentLW = float4x4.TRS(componentWorldPos, componentWorldRot, componentWorldScl);
                float4x4 oldComponentLW = float4x4.TRS(cdata.oldComponentWorldPosition, cdata.oldComponentWorldRotation, cdata.oldComponentWorldScale);
                float4x4 componentNegativeM = math.mul(nowComponentLW, math.inverse(oldComponentLW));

                cdata.oldComponentWorldPosition = MathUtility.TransformPoint(cdata.oldComponentWorldPosition, componentNegativeM);
                cdata.oldComponentWorldScale = componentWorldScl;
                cdata.oldAnchorPosition = MathUtility.TransformPoint(cdata.oldAnchorPosition, componentNegativeM);
                cdata.smoothingVelocity = MathUtility.TransformVector(cdata.smoothingVelocity, componentNegativeM);
            }

            float3 oldComponentWorldPosition = cdata.oldComponentWorldPosition;
            quaternion oldComponentWorldRotation = cdata.oldComponentWorldRotation;
            float3 oldComponentWorldScale = cdata.oldComponentWorldScale;

            var centerWorldPos = componentWorldPos;
            var centerWorldRot = componentWorldRot;

            if (tdata.fixedDataChunk.IsValid)
            {
                float3 cen = 0;
                float3 nor = 0;
                float3 tan = 0;

                int v_start = tdata.proxyCommonChunk.startIndex;

                int fcnt = tdata.fixedDataChunk.dataLength;
                int fstart = tdata.fixedDataChunk.startIndex;
                for (int i = 0; i < fcnt; i++)
                {
                    var l_findex = fixedArray[fstart + i];
                    int vindex = l_findex + v_start;

                    cen += positions[vindex];

                    var rot = rotations[vindex];

                    if (tdata.negativeScaleSign < 0)
                    {
                        MathUtility.ToNormalTangent(rot, out float3 n, out float3 t);
                        rot = MathUtility.ToRotation(-n, -t);
                    }

                    rot = math.mul(rot, vertexBindPoseRotations[vindex]);

                    nor += MathUtility.ToNormal(rot);
                    tan += MathUtility.ToTangent(rot);
                }

                nor *= (tdata.negativeScaleDirection.x < 0 || tdata.negativeScaleDirection.z < 0) ? -1 : 1;
                tan *= (tdata.negativeScaleDirection.x < 0 || tdata.negativeScaleDirection.y < 0) ? -1 : 1;

#if MC2_DEBUG
                    Develop.Assert(math.length(nor) > 0.0f);
                    Develop.Assert(math.length(tan) > 0.0f);
#endif
                centerWorldPos = cen / fcnt;
                centerWorldRot = MathUtility.ToRotation(math.normalize(nor), math.normalize(tan));
            }
            var wtol = MathUtility.WorldToLocalMatrix(centerWorldPos, centerWorldRot, componentWorldScl);

            if (tdata.IsNegativeScaleTeleport)
            {
                float4x4 nowLW = float4x4.TRS(centerWorldPos, centerWorldRot, componentWorldScl);
                float4x4 oldLW = float4x4.TRS(cdata.oldFrameWorldPosition, cdata.oldFrameWorldRotation, cdata.oldFrameWorldScale);
                float4x4 negativeM = math.mul(nowLW, math.inverse(oldLW));
                cdata.negativeScaleMatrix = negativeM;
            }

            float3 anchorDeltaVector = 0;
            quaternion anchorDeltaRotation = quaternion.identity;
            if (tdata.flag.IsSet(Flag_AnchorReset) || tdata.IsReset)
            {
                cdata.oldAnchorPosition = cdata.anchorPosition;
                cdata.oldAnchorRotation = cdata.anchorRotation;
                cdata.anchorComponentLocalPosition = MathUtility.InverseTransformPoint(componentWorldPos, cdata.anchorPosition, cdata.anchorRotation, 1);
            }
            if (tdata.flag.IsSet(Flag_Anchor))
            {
                float3 anchorCenterPosition = MathUtility.TransformPoint(cdata.anchorComponentLocalPosition, cdata.anchorPosition, cdata.anchorRotation, 1);
                anchorDeltaVector = anchorCenterPosition - oldComponentWorldPosition;
                anchorDeltaRotation = MathUtility.FromToRotation(cdata.oldAnchorRotation, cdata.anchorRotation);

                float anchorRatio = 1.0f - param.inertiaConstraint.anchorInertia;
                anchorDeltaVector = math.lerp(float3.zero, anchorDeltaVector, anchorRatio);
                anchorDeltaRotation = math.slerp(quaternion.identity, anchorDeltaRotation, anchorRatio);

                oldComponentWorldPosition += anchorDeltaVector;
                oldComponentWorldRotation = math.mul(anchorDeltaRotation, oldComponentWorldRotation);

                tdata.flag.SetBits(Flag_InertiaShift, true);
            }

            float3 frameDeltaVector = componentWorldPos - oldComponentWorldPosition;
            float frameDeltaAngle = MathUtility.Angle(oldComponentWorldRotation, componentWorldRot);

            if (param.inertiaConstraint.teleportMode != InertiaConstraint.TeleportMode.None && tdata.IsReset == false)
            {
                bool isTeleport = false;
                isTeleport = math.length(frameDeltaVector) >= param.inertiaConstraint.teleportDistance * componentScaleRatio ? true : isTeleport;
                isTeleport = math.degrees(frameDeltaAngle) >= param.inertiaConstraint.teleportRotation ? true : isTeleport;

                if (isTeleport)
                {
                    switch (param.inertiaConstraint.teleportMode)
                    {
                        case InertiaConstraint.TeleportMode.Reset:
                            tdata.flag.SetBits(Flag_Reset, true);
                            break;
                        case InertiaConstraint.TeleportMode.Keep:
                            tdata.flag.SetBits(Flag_KeepTeleport, true);
                            break;
                    }
                }
            }

            float3 smoothDeltaVector = 0;
#if true
            if (param.inertiaConstraint.movementInertiaSmoothing >= 1e-06f && !(tdata.IsKeepReset || tdata.IsReset))
            {
                if (tdata.IsRunning)
                {
                    float3 frameDeltaVelocity = tdata.frameDeltaTime > 0.0f ? frameDeltaVector / tdata.frameDeltaTime : 0;
                    float movementSpeedLimit = param.inertiaConstraint.movementSpeedLimit * componentScaleRatio;
                    if (movementSpeedLimit >= 0.0f)
                    {
                        frameDeltaVelocity = MathUtility.ClampVector(frameDeltaVelocity, movementSpeedLimit);
                    }
                    float averageRatio = math.saturate(math.pow(1.0f - param.inertiaConstraint.movementInertiaSmoothing, 3.0f) * 0.99f + 0.01f);
                    cdata.smoothingVelocity = math.lerp(cdata.smoothingVelocity, frameDeltaVelocity, averageRatio);
                }

                float3 smoothPos = componentWorldPos - cdata.smoothingVelocity * tdata.frameDeltaTime;
                smoothDeltaVector = smoothPos - oldComponentWorldPosition;
                oldComponentWorldPosition = smoothPos;
                tdata.flag.SetBits(Flag_InertiaShift, true);
            }
#endif

            cdata.frameWorldPosition = centerWorldPos;
            cdata.frameWorldRotation = centerWorldRot;
            cdata.frameWorldScale = componentWorldScl;
            if (tdata.IsReset)
            {
                cdata.oldComponentWorldPosition = componentWorldPos;
                cdata.oldComponentWorldRotation = componentWorldRot;
                cdata.oldComponentWorldScale = componentWorldScl;
                oldComponentWorldPosition = componentWorldPos;
                oldComponentWorldRotation = componentWorldRot;
                oldComponentWorldScale = componentWorldScl;

                cdata.oldFrameWorldPosition = centerWorldPos;
                cdata.oldFrameWorldRotation = centerWorldRot;
                cdata.oldFrameWorldScale = componentWorldScl;
                cdata.nowWorldPosition = centerWorldPos;
                cdata.nowWorldRotation = centerWorldRot;
                cdata.oldWorldPosition = centerWorldPos;
                cdata.oldWorldRotation = centerWorldRot;
            }
            else if (tdata.IsNegativeScaleTeleport)
            {
                cdata.oldFrameWorldPosition = centerWorldPos;
                cdata.oldFrameWorldRotation = centerWorldRot;
                cdata.oldFrameWorldScale = componentWorldScl;
                cdata.nowWorldPosition = centerWorldPos;
                cdata.nowWorldRotation = centerWorldRot;
                cdata.oldWorldPosition = centerWorldPos;
                cdata.oldWorldRotation = centerWorldRot;
            }

            float3 workOldComponentPosition = oldComponentWorldPosition;
            quaternion workOldComponentRotation = oldComponentWorldRotation;
            if (tdata.IsReset)
            {
                cdata.frameComponentShiftVector = 0;
                cdata.frameComponentShiftRotation = quaternion.identity;

                cdata.smoothingVelocity = 0;
                smoothDeltaVector = 0;
            }
            else
            {
                cdata.frameComponentShiftVector = componentWorldPos - oldComponentWorldPosition;
                cdata.frameComponentShiftRotation = MathUtility.FromToRotation(oldComponentWorldRotation, componentWorldRot);
                float moveShiftRatio = 0.0f;
                float rotationShiftRatio = 0.0f;

                float movementShift = 1.0f - param.inertiaConstraint.worldInertia;
                float rotationShift = 1.0f - param.inertiaConstraint.worldInertia;

                bool keep = tdata.IsKeepReset || tdata.IsCullingInvisible;
                movementShift = keep ? 1.0f : movementShift;
                rotationShift = keep ? 1.0f : rotationShift;

                if (movementShift > Define.System.Epsilon || rotationShift > Define.System.Epsilon)
                {
                    tdata.flag.SetBits(Flag_InertiaShift, true);
                    moveShiftRatio = movementShift;
                    rotationShiftRatio = rotationShift;

                    workOldComponentPosition = math.lerp(workOldComponentPosition, componentWorldPos, movementShift);
                    workOldComponentRotation = math.slerp(workOldComponentRotation, componentWorldRot, rotationShift);
                }

                float movementSpeedLimit = param.inertiaConstraint.movementSpeedLimit * componentScaleRatio;
                float rotationSpeedLimit = param.inertiaConstraint.rotationSpeedLimit;
                float3 deltaVector = componentWorldPos - workOldComponentPosition;
                float deltaAngle = MathUtility.Angle(workOldComponentRotation, componentWorldRot);
                float frameSpeed = tdata.frameDeltaTime > 0.0f ? math.length(deltaVector) / tdata.frameDeltaTime : 0.0f;
                float frameRotationSpeed = tdata.frameDeltaTime > 0.0f ? math.degrees(deltaAngle) / tdata.frameDeltaTime : 0.0f;
                if (frameSpeed > movementSpeedLimit && movementSpeedLimit >= 0.0f)
                {
                    tdata.flag.SetBits(Flag_InertiaShift, true);
                    float moveLimitRatio = math.saturate(math.max(frameSpeed - movementSpeedLimit, 0.0f) / frameSpeed);
                    moveShiftRatio = math.lerp(moveShiftRatio, 1.0f, moveLimitRatio);
                    workOldComponentPosition = math.lerp(workOldComponentPosition, componentWorldPos, moveLimitRatio);
                }
                if (frameRotationSpeed > rotationSpeedLimit && rotationSpeedLimit >= 0.0f)
                {
                    tdata.flag.SetBits(Flag_InertiaShift, true);
                    float rotationLimitRatio = math.saturate(math.max(frameRotationSpeed - rotationSpeedLimit, 0.0f) / frameRotationSpeed);
                    rotationShiftRatio = math.lerp(rotationShiftRatio, 1.0f, rotationLimitRatio);
                    workOldComponentRotation = math.slerp(workOldComponentRotation, componentWorldRot, rotationLimitRatio);
                }

                float otherShiftRatio = 0.0f;

                if (tdata.skipCount > 0)
                {
                    otherShiftRatio = math.lerp(otherShiftRatio, 1.0f, math.saturate((tdata.skipCount * simulationDeltaTime) / (tdata.frameDeltaTime * tdata.nowTimeScale)));
                }

                if (tdata.velocityWeight < 1.0f)
                {
                    otherShiftRatio = math.lerp(otherShiftRatio, 1.0f, 1.0f - tdata.velocityWeight);
                }

                if (tdata.nowTimeScale < 1.0f)
                {
                    otherShiftRatio = math.lerp(otherShiftRatio, 1.0f, 1.0f - tdata.nowTimeScale);
                }

                if (otherShiftRatio > 0.0f)
                {
                    tdata.flag.SetBits(Flag_InertiaShift, true);
                    moveShiftRatio = math.lerp(moveShiftRatio, 1.0f, otherShiftRatio);
                    workOldComponentPosition = math.lerp(workOldComponentPosition, componentWorldPos, otherShiftRatio);
                    rotationShiftRatio = math.lerp(rotationShiftRatio, 1.0f, otherShiftRatio);
                    workOldComponentRotation = math.slerp(workOldComponentRotation, componentWorldRot, otherShiftRatio);
                }

                if (tdata.IsInertiaShift)
                {

                    cdata.frameComponentShiftVector *= moveShiftRatio;
                    cdata.frameComponentShiftRotation = math.slerp(quaternion.identity, cdata.frameComponentShiftRotation, rotationShiftRatio);

                    cdata.frameComponentShiftVector += anchorDeltaVector;
                    cdata.frameComponentShiftRotation = math.mul(anchorDeltaRotation, cdata.frameComponentShiftRotation);

                    cdata.frameComponentShiftVector += smoothDeltaVector;

                    cdata.oldFrameWorldPosition = MathUtility.ShiftPosition(cdata.oldFrameWorldPosition, cdata.oldComponentWorldPosition, cdata.frameComponentShiftVector, cdata.frameComponentShiftRotation);
                    cdata.oldFrameWorldRotation = math.mul(cdata.frameComponentShiftRotation, cdata.oldFrameWorldRotation);

                    cdata.nowWorldPosition = MathUtility.ShiftPosition(cdata.nowWorldPosition, cdata.oldComponentWorldPosition, cdata.frameComponentShiftVector, cdata.frameComponentShiftRotation);
                    cdata.nowWorldRotation = math.mul(cdata.frameComponentShiftRotation, cdata.nowWorldRotation);
                }
            }

            float3 movingVector = componentWorldPos - workOldComponentPosition;
            float movingLength = math.length(movingVector);
            cdata.frameMovingSpeed = tdata.frameDeltaTime > 0.0f ? movingLength / tdata.frameDeltaTime : 0.0f;
            cdata.frameMovingSpeed *= tdata.nowTimeScale > 1e-06f ? 1.0f / tdata.nowTimeScale : 0.0f;
            cdata.frameMovingDirection = movingLength > 1e-06f ? movingVector / movingLength : 0;


            float3 localCenterPos = MathUtility.InverseTransformPoint(centerWorldPos, wtol);
            cdata.frameLocalPosition = localCenterPos;

            if (tdata.flag.IsSet(Flag_Reset) || tdata.flag.IsSet(Flag_TimeReset))
            {
                tdata.velocityWeight = param.stablizationTimeAfterReset > 1e-06f ? 0.0f : 1.0f;
                tdata.blendWeight = tdata.velocityWeight;
            }

            var newTeamWindData = new TeamWindData();
            if (windZoneCount > 0 && param.wind.IsValid())
            {
                float minVolume = float.MaxValue;
                int addWindCount = 0;
                int latestWindId = -1;

                for (int windId = 0; windId < windZoneCount; windId++)
                {
                    var wdata = windDataArray[windId];
                    if (wdata.IsValid() == false || wdata.IsEnable() == false)
                        continue;

                    bool isAdditin = wdata.IsAddition();
                    if (isAdditin && addWindCount >= 3)
                        continue;

                    float3 lpos = math.transform(wdata.worldToLocalMatrix, centerWorldPos);
                    float llen = math.length(lpos);

                    switch (wdata.mode)
                    {
                        case MagicaWindZone.Mode.BoxDirection:
                            var lv = math.abs(lpos) * 2;
                            if (lv.x > wdata.size.x || lv.y > wdata.size.y || lv.z > wdata.size.z)
                                continue;
                            break;
                        case MagicaWindZone.Mode.SphereDirection:
                        case MagicaWindZone.Mode.SphereRadial:
                            if (llen > wdata.size.x)
                                continue;
                            break;
                    }

                    if (isAdditin == false && wdata.zoneVolume > minVolume)
                        continue;

                    float3 mainDirection = wdata.worldWindDirection;
                    switch (wdata.mode)
                    {
                        case MagicaWindZone.Mode.SphereRadial:
                            if (llen <= 1e-06f)
                                continue;
                            var v = centerWorldPos - wdata.worldPositin;
                            mainDirection = math.normalize(v);
                            break;
                    }

                    float windMain = wdata.main;
                    switch (wdata.mode)
                    {
                        case MagicaWindZone.Mode.SphereRadial:
                            if (llen <= 1e-06f)
                                continue;
                            float depth = math.saturate(llen / wdata.size.x);
                            float attenuation = wdata.attenuation.MC2EvaluateCurveClamp01(depth);
                            windMain *= attenuation;
                            break;
                    }

                    var windInfo = new TeamWindInfo()
                    {
                        windId = windId,
                        time = -Define.System.WindMaxTime,
                        main = windMain,
                        direction = mainDirection
                    };
                    if (isAdditin)
                    {
                        newTeamWindData.AddOrReplaceWindZone(windInfo, windData);
                        addWindCount++;
                    }
                    else
                    {
                        newTeamWindData.RemoveWindZone(latestWindId);
                        newTeamWindData.AddOrReplaceWindZone(windInfo, windData);
                        minVolume = wdata.zoneVolume;
                        latestWindId = windId;
                    }
                }
            }

            newTeamWindData.movingWind = windData.movingWind;
            windData.CopyFrom(newTeamWindData);
        }

        internal static void SimulationStepTeamUpdate(
            int updateIndex,
            float simulationDeltaTime,
            int teamId,
            ref TeamData tdata,
            ref ClothParameters param,
            ref InertiaConstraint.CenterData cdata,
            ref TeamWindData wdata
            )
        {
            bool runStep = updateIndex < tdata.updateCount;
            tdata.flag.SetBits(Flag_StepRunning, runStep);


            tdata.nowUpdateTime += simulationDeltaTime;

            float b = tdata.time - tdata.frameOldTime;
            tdata.frameInterpolation = b > 0 ? math.saturate((tdata.nowUpdateTime - tdata.frameOldTime) / b) : 1.0f;


            cdata.oldWorldPosition = cdata.nowWorldPosition;
            cdata.oldWorldRotation = cdata.nowWorldRotation;
            cdata.nowWorldPosition = math.lerp(cdata.oldFrameWorldPosition, cdata.frameWorldPosition, tdata.frameInterpolation);
            cdata.nowWorldRotation = math.slerp(cdata.oldFrameWorldRotation, cdata.frameWorldRotation, tdata.frameInterpolation);
            cdata.nowWorldRotation = math.normalize(cdata.nowWorldRotation);
            float3 wscl = math.lerp(cdata.oldFrameWorldScale, cdata.frameWorldScale, tdata.frameInterpolation);

            cdata.stepVector = cdata.nowWorldPosition - cdata.oldWorldPosition;
            cdata.stepRotation = MathUtility.FromToRotation(cdata.oldWorldRotation, cdata.nowWorldRotation);
            float stepAngle = MathUtility.Angle(cdata.oldWorldRotation, cdata.nowWorldRotation);

            float localMovementInertia = 1.0f - param.inertiaConstraint.localInertia;
            float localRotationInertia = 1.0f - param.inertiaConstraint.localInertia;
#if true
            float3 localVector = cdata.stepVector * (1.0f - localMovementInertia);
            float localMovementSpeed = math.length(localVector) / simulationDeltaTime;
            if (localMovementSpeed > param.inertiaConstraint.localMovementSpeedLimit && param.inertiaConstraint.localMovementSpeedLimit >= 0.0f)
            {
                float t = param.inertiaConstraint.localMovementSpeedLimit / localMovementSpeed;
                localMovementInertia = math.lerp(1.0f, localMovementInertia, t);
            }
            float localAngle = stepAngle * (1.0f - localRotationInertia);
            float localAngleSpeed = math.degrees(localAngle / simulationDeltaTime);
            if (localAngleSpeed > param.inertiaConstraint.localRotationSpeedLimit && param.inertiaConstraint.localRotationSpeedLimit >= 0.0f)
            {
                float t = param.inertiaConstraint.localRotationSpeedLimit / localAngleSpeed;
                localRotationInertia = math.lerp(1.0f, localRotationInertia, t);
            }
#endif
            cdata.stepMoveInertiaRatio = localMovementInertia;
            cdata.stepRotationInertiaRatio = localRotationInertia;

            cdata.inertiaVector = math.lerp(float3.zero, cdata.stepVector, localMovementInertia);
            cdata.inertiaRotation = math.slerp(quaternion.identity, cdata.stepRotation, localRotationInertia);

            cdata.angularVelocity = stepAngle / simulationDeltaTime;
            if (cdata.angularVelocity > Define.System.Epsilon)
                MathUtility.ToAngleAxis(cdata.stepRotation, out _, out cdata.rotationAxis);
            else
                cdata.rotationAxis = 0;

            tdata.scaleRatio = math.max(math.length(wscl) / math.length(tdata.initScale), 1e-06f);

            float gravityDot = 1.0f;
            if (math.lengthsq(param.worldGravityDirection) > Define.System.Epsilon)
            {
                float3 initLocalGravityDirection = cdata.initLocalGravityDirection;
                initLocalGravityDirection.y *= tdata.negativeScaleDirection.y;

                var worldFalloffDir = math.mul(cdata.nowWorldRotation, initLocalGravityDirection);
                gravityDot = math.dot(worldFalloffDir, param.worldGravityDirection);
                gravityDot = math.saturate(gravityDot * 0.5f + 0.5f);
            }
            tdata.gravityDot = gravityDot;

            float gravityRatio = 1.0f;
            if (param.gravity > 1e-06f && param.gravityFalloff > 1e-06f)
            {
                gravityRatio = math.lerp(math.saturate(1.0f - param.gravityFalloff), 1.0f, math.saturate(1.0f - gravityDot));
            }
            tdata.gravityRatio = gravityRatio;

            if (tdata.velocityWeight < 1.0f)
            {
                float addw = param.stablizationTimeAfterReset > 1e-06f ? simulationDeltaTime / param.stablizationTimeAfterReset : 1.0f;
                tdata.velocityWeight = math.saturate(tdata.velocityWeight + addw);
            }

            tdata.blendWeight = math.saturate(tdata.velocityWeight * param.blendWeight * tdata.distanceWeight);

            UpdateWind(simulationDeltaTime, teamId, tdata, param.wind, cdata, ref wdata);

        }

        static void UpdateWind(
            float simulationDeltaTime,
            int teamId,
            in TeamData tdata,
            in WindParams windParams,
            in InertiaConstraint.CenterData cdata,
            ref TeamWindData teamWindData
            )
        {
            if (windParams.IsValid() == false)
                return;

            int cnt = teamWindData.ZoneCount;
            for (int i = 0; i < cnt; i++)
            {
                var windInfo = teamWindData.windZoneList[i];
                UpdateWindTime(ref windInfo, windParams.frequency, simulationDeltaTime);
                teamWindData.windZoneList[i] = windInfo;
            }

            var movingWindInfo = teamWindData.movingWind;
            movingWindInfo.main = 0;
            if (windParams.movingWind > 0.01f)
            {
                movingWindInfo.main = (cdata.frameMovingSpeed * windParams.movingWind) / tdata.scaleRatio;
                movingWindInfo.direction = -cdata.frameMovingDirection;
                UpdateWindTime(ref movingWindInfo, windParams.frequency, simulationDeltaTime);
            }
            teamWindData.movingWind = movingWindInfo;
        }

        static void UpdateWindTime(ref TeamWindInfo windInfo, float frequency, float simulationDeltaTime)
        {
            float mainRatio = windInfo.main / Define.System.WindBaseSpeed;

            float freq = 0.2f + mainRatio * 0.5f;
            freq *= frequency;
            freq = math.min(freq, 1.5f);
            freq *= simulationDeltaTime;

            windInfo.time = windInfo.time + freq;

            if (windInfo.time > Define.System.WindMaxTime)
                windInfo.time -= Define.System.WindMaxTime * 2;
        }

        internal static void SimulationPostTeamUpdate(
            ref TeamData tdata,
            ref InertiaConstraint.CenterData cdata
            )
        {
            cdata.oldComponentWorldPosition = cdata.componentWorldPosition;
            cdata.oldComponentWorldRotation = cdata.componentWorldRotation;
            cdata.oldComponentWorldScale = cdata.componentWorldScale;

            if (tdata.IsRunning)
            {
                cdata.oldFrameWorldPosition = cdata.frameWorldPosition;
                cdata.oldFrameWorldRotation = cdata.frameWorldRotation;
                cdata.oldFrameWorldScale = cdata.frameWorldScale;

                tdata.forceMode = ClothForceMode.None;
                tdata.impactForce = 0;

                tdata.skipCount = 0;
            }

            cdata.oldAnchorPosition = cdata.anchorPosition;
            cdata.oldAnchorRotation = cdata.anchorRotation;
            cdata.anchorComponentLocalPosition = MathUtility.InverseTransformPoint(cdata.componentWorldPosition, cdata.anchorPosition, cdata.anchorRotation, 1);

            tdata.flag.SetBits(Flag_Reset, false);
            tdata.flag.SetBits(Flag_TimeReset, false);
            tdata.flag.SetBits(Flag_Running, false);
            tdata.flag.SetBits(Flag_StepRunning, false);
            tdata.flag.SetBits(Flag_KeepTeleport, false);
            tdata.flag.SetBits(Flag_InertiaShift, false);
            tdata.flag.SetBits(Flag_NegativeScaleTeleport, false);

            const float limitTime = 3600.0f;
            if (tdata.time > limitTime * 2)
            {
                tdata.time -= limitTime;
                tdata.oldTime -= limitTime;
                tdata.nowUpdateTime -= limitTime;
                tdata.oldUpdateTime -= limitTime;
                tdata.frameUpdateTime -= limitTime;
                tdata.frameOldTime -= limitTime;
            }
        }

        public void InformationLog(StringBuilder allsb)
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine($"========== Team Manager ==========");
            if (IsValid() == false)
            {
                sb.AppendLine($"Team Manager. Invalid.");
                sb.AppendLine();
                Debug.Log(sb.ToString());
                allsb.Append(sb);
            }
            else
            {
                sb.AppendLine($"Team Manager. Team:{TeamCount}, Mapping:{MappingCount}, Monitoring:{monitoringProcessSet.Count}");
                sb.AppendLine($"  -teamDataArray:{teamDataArray.ToSummary()}");
                sb.AppendLine($"  -teamWindArray:{teamWindArray.ToSummary()}");
                sb.AppendLine($"  -mappingDataArray:{mappingDataArray.ToSummary()}");
                sb.AppendLine($"  -parameterArray:{parameterArray.ToSummary()}");
                sb.AppendLine($"  -centerDataArray:{centerDataArray.ToSummary()}");
                Debug.Log(sb.ToString());
                allsb.Append(sb);

                for (int i = 1; i < TeamCount; i++)
                {
                    var tdata = teamDataArray[i];
                    if (tdata.IsValid == false)
                        continue;

                    sb.Clear();

                    var mappingList = teamMappingIndexArray[i];

                    var cprocess = GetClothProcess(i);
                    if (cprocess == null)
                    {
                        sb.AppendLine($"ID:{i} cprocess is null!");
                        Debug.LogWarning(sb.ToString());
                        allsb.Append(sb);
                        continue;
                    }
                    var cloth = cprocess.cloth;
                    if (cloth == null)
                    {
                        sb.AppendLine($"ID:{i} cloth is null!");
                        Debug.LogWarning(sb.ToString());
                        allsb.Append(sb);
                        continue;
                    }

                    sb.AppendLine($"ID:{i} [{cprocess.Name}] state:0x{cprocess.GetStateFlag().Value:X}, Flag:0x{tdata.flag.Value:X}, Particle:{tdata.ParticleCount}, Collider:{cprocess.colliderDict.Count} Proxy:{tdata.proxyMeshType}, Mapping:{mappingList.Length}");
                    sb.AppendLine($"  -centerTransformIndex {tdata.centerTransformIndex}");
                    sb.AppendLine($"  -initScale {tdata.initScale}");
                    sb.AppendLine($"  -scaleRatio {tdata.scaleRatio}");
                    sb.AppendLine($"  -animationPoseRatio {tdata.animationPoseRatio}");
                    sb.AppendLine($"  -blendWeight {tdata.blendWeight}");

                    sb.AppendLine($"  Sync:{cloth.SyncPartnerCloth}, SyncParentCount:{tdata.syncParentTeamId.Length}");

                    sb.AppendLine($"  -ProxyTransformChunk {tdata.proxyTransformChunk}");
                    sb.AppendLine($"  -ProxyCommonChunk {tdata.proxyCommonChunk}");
                    sb.AppendLine($"  -ProxyMeshChunk {tdata.proxyMeshChunk}");
                    sb.AppendLine($"  -ProxyBoneChunk {tdata.proxyBoneChunk}");
                    sb.AppendLine($"  -ProxySkinBoneChunk {tdata.proxySkinBoneChunk}");
                    sb.AppendLine($"  -ProxyTriangleChunk {tdata.proxyTriangleChunk}");
                    sb.AppendLine($"  -ProxyEdgeChunk {tdata.proxyEdgeChunk}");
                    sb.AppendLine($"  -BaseLineChunk {tdata.baseLineChunk}");
                    sb.AppendLine($"  -BaseLineDataChunk {tdata.baseLineDataChunk}");
                    sb.AppendLine($"  -ParticleChunk {tdata.particleChunk}");
                    sb.AppendLine($"  -ColliderChunk {tdata.colliderChunk}");
                    sb.AppendLine($"  -ColliderTrnasformChunk {tdata.colliderTransformChunk}");
                    sb.AppendLine($"  -colliderCount {tdata.colliderCount}");

                    sb.AppendLine($"  *Mapping Count {mappingList.Length}");
                    if (mappingList.Length > 0)
                    {
                        for (int j = 0; j < mappingList.Length; j++)
                        {
                            int mid = mappingList[j];
                            var mdata = mappingDataArray[mid];
                            sb.AppendLine($"  *Mapping Mid:{mid}, Vertex:{mdata.VertexCount}");
                            sb.AppendLine($"    -teamId:{mdata.teamId}");
                            sb.AppendLine($"    -centerTransformIndex:{mdata.centerTransformIndex}");
                            sb.AppendLine($"    -mappingCommonChunk:{mdata.mappingCommonChunk}");
                            sb.AppendLine($"    -toProxyMatrix:{mdata.toProxyMatrix}");
                            sb.AppendLine($"    -toProxyRotation:{mdata.toProxyRotation}");
                            sb.AppendLine($"    -sameSpace:{mdata.sameSpace}");
                            sb.AppendLine($"    -toMappingMatrix:{mdata.toMappingMatrix}");
                            sb.AppendLine($"    -scaleRatio:{mdata.scaleRatio}");
                            sb.AppendLine($"    -renderDataWorkIndex:{mdata.renderDataWorkIndex}");
                        }
                    }

                    sb.AppendLine($"  +DistanceStartChunk {tdata.distanceStartChunk}");
                    sb.AppendLine($"  +DistanceDataChunk {tdata.distanceDataChunk}");
                    sb.AppendLine($"  +BendingPairChunk {tdata.bendingPairChunk}");
                    sb.AppendLine($"  +selfPointChunk {tdata.selfPointChunk}");
                    sb.AppendLine($"  +selfEdgeChunk {tdata.selfEdgeChunk}");
                    sb.AppendLine($"  +selfTriangleChunk {tdata.selfTriangleChunk}");

                    var wdata = teamWindArray[i];
                    sb.AppendLine($"  #Wind ZoneCount:{wdata.ZoneCount}");
                    for (int j = 0; j < wdata.ZoneCount; j++)
                    {
                        sb.AppendLine($"    [{j}] {wdata.windZoneList[j].ToString()}");
                    }
                    sb.AppendLine($"    [Move] {wdata.movingWind.ToString()}");


                    Debug.Log(sb.ToString());
                    allsb.Append(sb);
                }
                allsb.AppendLine();

                sb.Clear();
                int mappingCount = mappingDataArray.Count;
                sb.AppendLine($"#MappingData Count:{mappingCount}");
                for (int i = 0; i < mappingCount; i++)
                {
                    var mdata = mappingDataArray[i];
                    if (mdata.IsValid() == false)
                        continue;

                    sb.AppendLine($"[{i}] teamId:{mdata.teamId}, renderDataWorkIndex:{mdata.renderDataWorkIndex}");
                }
                Debug.Log(sb.ToString());
                allsb.Append(sb);
            }
        }
    }
}
