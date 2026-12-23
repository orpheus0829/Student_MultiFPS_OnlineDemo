// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public partial class ClothProcess : IDisposable, IValid, ITransform
    {
        public MagicaCloth cloth { get; internal set; }

        public MagicaCloth SyncTopCloth { get; internal set; }

        public const int State_Valid = 0;
        public const int State_Enable = 1;
        public const int State_InitSuccess = 3;
        public const int State_InitComplete = 4;
        public const int State_Build = 5;
        public const int State_Running = 6;
        public const int State_DisableAutoBuild = 7;
        public const int State_CameraCullingInvisible = 8;
        public const int State_CameraCullingKeep = 9;
        public const int State_SkipWriting = 10;
        public const int State_UsePreBuild = 12;
        public const int State_DistanceCullingInvisible = 13;
        public const int State_UpdateTangent = 14;
        public const int State_Component = 15;
        public const int State_Verification = 16;

        internal BitField32 stateFlag;

        internal TransformRecord clothTransformRecord { get; private set; } = null;

        internal List<int> renderHandleList = new List<int>();

        internal RenderSetupData boneClothSetupData;

        public class RenderMeshInfo
        {
            public int renderHandle;
            public VirtualMeshContainer renderMeshContainer;
            public DataChunk mappingChunk;
            public int renderDataWorkIndex;
        }
        internal List<RenderMeshInfo> renderMeshInfoList = new List<RenderMeshInfo>();

        internal List<TransformRecord> customSkinningBoneRecords = new List<TransformRecord>();

        internal TransformRecord normalAdjustmentTransformRecord { get; private set; } = null;

        public class PaintMapData
        {
            public const byte ReadFlag_Fixed = 0x01;
            public const byte ReadFlag_Move = 0x02;
            public const byte ReadFlag_Limit = 0x04;

            public Color32[] paintData;
            public int paintMapWidth;
            public int paintMapHeight;
            public ExBitFlag8 paintReadFlag;
        }

        internal ResultCode result;
        public ResultCode Result => result;

        public ResultCode InitDataResult { get; internal set; }

        public enum ClothType
        {
            MeshCloth = 0,
            BoneCloth = 1,
            BoneSpring = 10,
        }
        internal ClothType clothType { get; private set; }

        ReductionSettings reductionSettings;

        public ClothParameters parameters { get; private set; }

        public VirtualMeshContainer ProxyMeshContainer { get; private set; } = null;

        internal Dictionary<ColliderComponent, int2> colliderDict = new Dictionary<ColliderComponent, int2>();

        public int TeamId { get; private set; } = 0;

        internal InertiaConstraint.ConstraintData inertiaConstraintData;

        internal DistanceConstraint.ConstraintData distanceConstraintData;

        internal TriangleBendingConstraint.ConstraintData bendingConstraintData;

        internal Animator interlockingAnimator = null;

        internal List<Renderer> interlockingAnimatorRenderers = new List<Renderer>();

        internal int anchorTransformId = 0;

        internal int distanceReferenceObjectId = 0;


        internal Animator cameraCullingAnimator = null;
        internal List<Renderer> cameraCullingRenderers = null;
        internal CullingSettings.CameraCullingMode cameraCullingMode;
        internal bool cameraCullingOldInvisible = false;

        CancellationTokenSource cts = new CancellationTokenSource();
        volatile object lockObject = new object();


        volatile bool isDestory = false;

        volatile bool isDestoryInternal = false;

        volatile bool isBuild = false;

        public BitField32 GetStateFlag()
        {
            {
                var state = stateFlag;
                return state;
            }
        }

        public bool IsState(int state)
        {
            {
                return stateFlag.IsSet(state);
            }
        }

        public void SetState(int state, bool sw)
        {
            {
                stateFlag.SetBits(state, sw);
            }
        }

        public bool IsValid() => IsState(State_Valid);
        public bool IsRunning() => IsState(State_Running);
        public bool IsCameraCullingInvisible() => IsState(State_CameraCullingInvisible);
        public bool IsCameraCullingKeep() => IsState(State_CameraCullingKeep);
        public bool IsDistanceCullingInvisible() => IsState(State_DistanceCullingInvisible);
        public bool IsSkipWriting() => IsState(State_SkipWriting);
        public bool IsUpdateTangent() => IsState(State_UpdateTangent);

        public bool IsEnable
        {
            get
            {
                if (IsValid() == false || TeamId == 0)
                    return false;
                return MagicaManager.Team.IsEnable(TeamId);
            }
        }

        public bool HasProxyMesh
        {
            get
            {
                if (IsValid() == false || TeamId == 0)
                    return false;
                return ProxyMeshContainer?.shareVirtualMesh?.IsSuccess ?? false;
            }
        }

        public string Name => cloth != null ? cloth.name : "(none)";

        public ClothProcess()
        {
            result = ResultCode.Empty;
        }

        public void Dispose()
        {
            lock (lockObject)
            {
                isDestory = true;
                SetState(State_Valid, false);
                result.Clear();
                cts.Cancel();
            }

            DisposeInternal();
        }

        void DisposeInternal()
        {
            lock (lockObject)
            {
                if (isDestoryInternal)
                    return;

                if (isBuild)
                    return;

                MagicaManager.Simulation?.ExitProxyMesh(this);
                MagicaManager.VMesh?.ExitProxyMesh(TeamId);
                MagicaManager.Collider?.Exit(this);
                MagicaManager.Cloth?.RemoveCloth(this);

                foreach (var info in renderMeshInfoList)
                {
                    if (info == null)
                        continue;

                    info.renderMeshContainer?.Dispose();
                }
                renderMeshInfoList.Clear();
                renderMeshInfoList = null;

                foreach (int renderHandle in renderHandleList)
                {
                    MagicaManager.Render?.RemoveRenderer(renderHandle);
                }
                renderHandleList.Clear();
                renderHandleList = null;

                boneClothSetupData?.Dispose();
                boneClothSetupData = null;

                ProxyMeshContainer?.Dispose();
                ProxyMeshContainer = null;

                colliderDict.Clear();

                interlockingAnimator = null;
                interlockingAnimatorRenderers.Clear();

                MagicaManager.PreBuild?.UnregisterPreBuildData(cloth != null ? cloth.GetSerializeData2()?.preBuildData.GetSharePreBuildData() : null);

                SyncTopCloth = null;
                int compId = cloth.GetInstanceID();
                MagicaManager.Team?.comp2SuspendCounterMap.Remove(compId);
                MagicaManager.Team?.comp2TeamIdMap.Remove(compId);
                MagicaManager.Team?.comp2SyncPartnerCompMap.Remove(compId);
                MagicaManager.Team?.comp2SyncTopCompMap.Remove(compId);

                isDestoryInternal = true;
            }
            Develop.DebugLog($"Cloth dispose internal.");

            MagicaManager.Team?.RemoveMonitoringProcess(this);
        }

        internal void IncrementSuspendCounter()
        {
            var tm = MagicaManager.Team;
            int compId = cloth.GetInstanceID();
            if (tm.comp2SuspendCounterMap.TryGetValue(compId, out int cnt))
            {
                cnt++;
                tm.comp2SuspendCounterMap[compId] = cnt;
            }
            else
                tm.comp2SuspendCounterMap.Add(compId, 1);
        }

        internal void DecrementSuspendCounter()
        {
            var tm = MagicaManager.Team;
            int compId = cloth.GetInstanceID();
            if (tm.comp2SuspendCounterMap.TryGetValue(compId, out int cnt))
            {
                cnt--;
                if (cnt > 0)
                    tm.comp2SuspendCounterMap[compId] = cnt;
                else
                    tm.comp2SuspendCounterMap.Remove(compId);
            }
        }

        internal int GetSuspendCounter()
        {
            var tm = MagicaManager.Team;
            int compId = cloth.GetInstanceID();
            if (tm.comp2SuspendCounterMap.TryGetValue(compId, out int cnt))
                return cnt;
            else
                return 0;
        }

        public RenderMeshInfo GetRenderMeshInfo(int index)
        {
            if (index >= 0 && index < renderMeshInfoList.Count)
                return renderMeshInfoList[index];
            else
                return null;
        }

        internal void SyncParameters()
        {
            parameters = cloth.SerializeData.GetClothParameters();
        }

        public void GetUsedTransform(HashSet<Transform> transformSet)
        {
            cloth.SerializeData.GetUsedTransform(transformSet);
            cloth.serializeData2.GetUsedTransform(transformSet);
            clothTransformRecord?.GetUsedTransform(transformSet);
            boneClothSetupData?.GetUsedTransform(transformSet);
            renderHandleList.ForEach(handle => MagicaManager.Render.GetRendererData(handle).GetUsedTransform(transformSet));
            customSkinningBoneRecords.ForEach(rd => rd.GetUsedTransform(transformSet));
            normalAdjustmentTransformRecord?.GetUsedTransform(transformSet);

            if (transformSet.Contains(null))
                transformSet.Remove(null);
        }

        public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
        {
            cloth.SerializeData.ReplaceTransform(replaceDict);
            cloth.serializeData2.ReplaceTransform(replaceDict);
            clothTransformRecord?.ReplaceTransform(replaceDict);
            boneClothSetupData?.ReplaceTransform(replaceDict);
            renderHandleList.ForEach(handle => MagicaManager.Render.GetRendererData(handle).ReplaceTransform(replaceDict));
            customSkinningBoneRecords.ForEach(rd => rd.ReplaceTransform(replaceDict));
            normalAdjustmentTransformRecord?.ReplaceTransform(replaceDict);
        }

        internal void SetSkipWriting(bool sw)
        {
            SetState(State_SkipWriting, sw);
            MagicaManager.Team.skipWritingDirtyList.Add(this);
        }

        internal ClothUpdateMode GetClothUpdateMode()
        {
            switch (cloth.SerializeData.updateMode)
            {
                case ClothUpdateMode.Normal:
                case ClothUpdateMode.UnityPhysics:
                case ClothUpdateMode.Unscaled:
                    return cloth.SerializeData.updateMode;
                case ClothUpdateMode.AnimatorLinkage:
                    if (interlockingAnimator)
                    {
                        switch (interlockingAnimator.updateMode)
                        {
                            case AnimatorUpdateMode.Normal:
                                return ClothUpdateMode.Normal;
#if UNITY_2023_1_OR_NEWER
                            case AnimatorUpdateMode.Fixed:
                                return ClothUpdateMode.UnityPhysics;
#else
                            case AnimatorUpdateMode.AnimatePhysics:
                                return ClothUpdateMode.UnityPhysics;
#endif
                            case AnimatorUpdateMode.UnscaledTime:
                                return ClothUpdateMode.Unscaled;
                            default:
                                Develop.DebugLogWarning($"[{cloth.name}] Unknown Animator UpdateMode:{interlockingAnimator.updateMode}");
                                break;
                        }
                    }
                    return ClothUpdateMode.Normal;
                default:
                    Develop.LogError($"[{cloth.name}] Unknown Cloth Update Mode:{cloth.SerializeData.updateMode}");
                    return ClothUpdateMode.Normal;
            }
        }
    }
}
