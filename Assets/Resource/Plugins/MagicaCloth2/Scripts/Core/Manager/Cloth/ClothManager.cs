// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using System.Text;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;

namespace MagicaCloth2
{
    public class ClothManager : IManager, IValid
    {
        internal HashSet<ClothProcess> clothSet = new HashSet<ClothProcess>(256);

        internal HashSet<ClothProcess> boneClothSet = new HashSet<ClothProcess>();

        internal HashSet<ClothProcess> meshClothSet = new HashSet<ClothProcess>();

        Dictionary<int, bool> animatorVisibleDict = new Dictionary<int, bool>(30);
        Dictionary<int, bool> rendererVisibleDict = new Dictionary<int, bool>(100);

        JobHandle masterJob = default;

        bool isValid = false;

        public void Dispose()
        {
            isValid = false;

            clothSet.Clear();
            boneClothSet.Clear();
            meshClothSet.Clear();

            animatorVisibleDict.Clear();
            rendererVisibleDict.Clear();

            MagicaManager.afterEarlyUpdateDelegate -= OnEarlyClothUpdate;
            MagicaManager.firstPreUpdateDelegate -= OnFirstPreUpdate;
            MagicaManager.afterLateUpdateDelegate -= OnAfterLateUpdate;
            MagicaManager.beforeLateUpdateDelegate -= OnBeforeLateUpdate;
        }

        public void EnterdEditMode()
        {
            Dispose();
        }

        public void Initialize()
        {
            clothSet.Clear();
            boneClothSet.Clear();
            meshClothSet.Clear();


            MagicaManager.afterEarlyUpdateDelegate += OnEarlyClothUpdate;
            MagicaManager.firstPreUpdateDelegate += OnFirstPreUpdate;
            MagicaManager.afterLateUpdateDelegate += OnAfterLateUpdate;
            MagicaManager.beforeLateUpdateDelegate += OnBeforeLateUpdate;

            isValid = true;
        }

        public bool IsValid()
        {
            return isValid;
        }

        void ClearMasterJob()
        {
            masterJob = default;
        }

        void CompleteMasterJob()
        {
            masterJob.Complete();
        }

        internal int AddCloth(ClothProcess cprocess, in ClothParameters clothParams)
        {
            if (isValid == false)
                return 0;

            var teamId = MagicaManager.Team.AddTeam(cprocess, clothParams);
            if (teamId == 0)
                return 0;

            clothSet.Add(cprocess);
            switch (cprocess.clothType)
            {
                case ClothProcess.ClothType.BoneCloth:
                case ClothProcess.ClothType.BoneSpring:
                    boneClothSet.Add(cprocess);
                    break;
                case ClothProcess.ClothType.MeshCloth:
                    meshClothSet.Add(cprocess);
                    break;
                default:
                    Develop.LogError($"Invalid cloth type! :{cprocess.clothType}");
                    break;
            }

            MagicaManager.Team.comp2TeamIdMap.Add(cprocess.cloth.GetInstanceID(), teamId);

            return teamId;
        }

        internal void RemoveCloth(ClothProcess cprocess)
        {
            if (isValid == false)
                return;

            MagicaManager.Team.RemoveTeam(cprocess.TeamId);

            clothSet.Remove(cprocess);
            boneClothSet.Remove(cprocess);
            meshClothSet.Remove(cprocess);
        }

        void OnEarlyClothUpdate()
        {
            if (MagicaManager.Team.TrueTeamCount > 0)
            {
                if (MagicaManager.Team.ActiveTeamCount > 0)
                {
                    MagicaManager.Team.CameraCullingPostProcess();
                }

                ClearMasterJob();
                masterJob = MagicaManager.Bone.RestoreTransform(masterJob);
                CompleteMasterJob();
            }
        }

        void OnFirstPreUpdate()
        {
            if (MagicaManager.Team.TrueTeamCount > 0)
            {
                if (MagicaManager.Time.FixedUpdateCount == 0 && MagicaManager.Bone.existFixedTeam.Value)
                {
                    ClearMasterJob();
                    masterJob = MagicaManager.Bone.RestoreBaseTransform(masterJob);
                    CompleteMasterJob();
                }
            }
        }

        void OnBeforeLateUpdate()
        {
            if (MagicaManager.Time.updateLocation == TimeManager.UpdateLocation.BeforeLateUpdate)
                ClothUpdate();
        }

        void OnAfterLateUpdate()
        {
            if (MagicaManager.Time.updateLocation == TimeManager.UpdateLocation.AfterLateUpdate)
                ClothUpdate();
        }

        static readonly ProfilerMarker startClothUpdateTimeProfiler = new ProfilerMarker("StartClothUpdate.Time");
        static readonly ProfilerMarker startClothUpdateTeamProfiler = new ProfilerMarker("StartClothUpdate.Team");
        static readonly ProfilerMarker startClothUpdatePrePareProfiler = new ProfilerMarker("StartClothUpdate.Prepare");
        static readonly ProfilerMarker startClothUpdateScheduleProfiler = new ProfilerMarker("StartClothUpdate.Schedule");

        void ClothUpdate()
        {
            if (MagicaManager.IsPlaying() == false)
                return;

            var tm = MagicaManager.Team;
            if (tm.TrueTeamCount == 0)
                return;

            MagicaManager.OnPreSimulation?.Invoke();

            var sm = MagicaManager.Simulation;
            var bm = MagicaManager.Bone;
            var wm = MagicaManager.Wind;


            startClothUpdateTimeProfiler.Begin();
            MagicaManager.Time.FrameUpdate();
            startClothUpdateTimeProfiler.End();

            startClothUpdateTeamProfiler.Begin();
            tm.AlwaysTeamUpdate();
            startClothUpdateTeamProfiler.End();

            if (tm.ActiveTeamCount == 0)
                return;

            startClothUpdatePrePareProfiler.Begin();

            wm.AlwaysWindUpdate();

            sm.WorkBufferUpdate();

            startClothUpdatePrePareProfiler.End();

            startClothUpdateScheduleProfiler.Begin();

            ClearMasterJob();

            masterJob = bm.ReadTransformSchedule(masterJob);

            masterJob = sm.ClothSimulationSchedule(masterJob);

            startClothUpdateScheduleProfiler.End();

            tm.CameraCullingPreProcess();

            CompleteMasterJob();

            MagicaManager.OnPostSimulation?.Invoke();
        }

        internal void ClearVisibleDict()
        {
            animatorVisibleDict.Clear();
            rendererVisibleDict.Clear();
        }

        internal bool CheckVisible(Animator ani, List<Renderer> renderers)
        {
            if (ani)
            {
                int id = ani.GetInstanceID();
                if (animatorVisibleDict.ContainsKey(id))
                    return animatorVisibleDict[id];

                bool visible = CheckRendererVisible(renderers);
                animatorVisibleDict.Add(id, visible);
                return visible;
            }
            else
            {
                return CheckRendererVisible(renderers);
            }
        }

        bool CheckRendererVisible(List<Renderer> renderers)
        {
            foreach (var ren in renderers)
            {
                if (ren)
                {
                    bool visible;
                    int id = ren.GetInstanceID();
                    if (rendererVisibleDict.ContainsKey(id))
                    {
                        visible = rendererVisibleDict[id];
                    }
                    else
                    {
                        visible = ren.isVisible;
                        rendererVisibleDict.Add(id, visible);
                    }
                    if (visible)
                        return true;
                }
            }

            return false;
        }

        public void InformationLog(StringBuilder allsb)
        {
        }
    }
}
