// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagicaCloth2
{
    public partial class MagicaCloth
    {
        public ClothSerializeData2 GetSerializeData2()
        {
            return serializeData2;
        }

        public Action<MagicaCloth, bool> OnBuildComplete;

        public Action<MagicaCloth, Renderer, bool> OnRendererMeshChange;

        public void Initialize()
        {
            if (Application.isPlaying == false)
                return;

            Process.Init();
        }

        public void DisableAutoBuild()
        {
            if (Application.isPlaying == false)
                return;

            Process.SetState(ClothProcess.State_DisableAutoBuild, true);
        }

        public bool BuildAndRun()
        {
            bool ret = false;
            bool buildComplate = true;

            try
            {
                if (Application.isPlaying == false)
                    throw new MagicaClothProcessingException();

                DisableAutoBuild();

                if (Process.IsState(ClothProcess.State_Build))
                {
                    Develop.LogError($"Already built.:{this.name}");
                    throw new MagicaClothProcessingException();
                }

                if (Process.GenerateInitialization() == false)
                    throw new MagicaClothProcessingException();

                bool usePreBuildData = serializeData2.preBuildData.UsePreBuild();

                if (usePreBuildData == false)
                {
                    switch (serializeData.clothType)
                    {
                        case ClothProcess.ClothType.BoneCloth:
                        case ClothProcess.ClothType.BoneSpring:
                            var nowSelection = serializeData2.selectionData;
                            if (nowSelection == null || nowSelection.IsValid() == false || nowSelection.IsUserEdit() == false)
                            {
                                if (Process.GenerateBoneClothSelection() == false)
                                    throw new MagicaClothProcessingException();
                            }
                            break;
                    }

                    ret = Process.StartRuntimeBuild();
                    if (ret)
                        buildComplate = false;
                }
                else
                {
                    ret = Process.PreBuildDataConstruction();
                }
            }
            catch (MagicaClothProcessingException)
            {
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                if (buildComplate)
                    OnBuildComplete?.Invoke(this, ret);
            }

            return ret;
        }

        public void ReplaceTransform(Dictionary<string, Transform> targetTransformDict)
        {
            var useTransformSet = new HashSet<Transform>();
            Process.GetUsedTransform(useTransformSet);

            var replaceDict = new Dictionary<int, Transform>();
            foreach (var t in useTransformSet)
            {
                if (t && targetTransformDict.ContainsKey(t.name))
                {
                    replaceDict.Add(t.GetInstanceID(), targetTransformDict[t.name]);
                }
            }

            Process.ReplaceTransform(replaceDict);
        }

        public HashSet<Transform> GetUsedTransform()
        {
            var useTransformSet = new HashSet<Transform>();
            Process.GetUsedTransform(useTransformSet);
            return useTransformSet;
        }


        public void SetParameterChange()
        {
            if (IsValid())
            {
                Process.DataUpdate();
            }
        }

        public void SetTimeScale(float timeScale)
        {
            if (IsValid())
            {
                ref var tdata = ref MagicaManager.Team.GetTeamDataRef(Process.TeamId);
                tdata.timeScale = Mathf.Clamp01(timeScale);
            }
        }

        public float GetTimeScale()
        {
            if (IsValid())
            {
                ref var tdata = ref MagicaManager.Team.GetTeamDataRef(Process.TeamId);
                return tdata.timeScale;
            }
            else
                return 1.0f;
        }

        public void ResetCloth(bool keepPose = false)
        {
            if (IsValid())
            {
                ref var tdata = ref MagicaManager.Team.GetTeamDataRef(Process.TeamId);
                if (keepPose)
                {
                    tdata.flag.SetBits(TeamManager.Flag_KeepTeleport, true);
                }
                else
                {
                    tdata.flag.SetBits(TeamManager.Flag_Reset, true);
                    tdata.flag.SetBits(TeamManager.Flag_TimeReset, true);
                    tdata.flag.SetBits(TeamManager.Flag_CameraCullingKeep, false);
                    Process.SetState(ClothProcess.State_CameraCullingKeep, false);
                    Process.UpdateRendererUse();
                }
            }
        }

        public Vector3 GetCenterPosition()
        {
            if (IsValid())
            {
                ref var cdata = ref MagicaManager.Team.GetCenterDataRef(Process.TeamId);
                return ClothTransform.TransformPoint(cdata.frameLocalPosition);
            }
            else
                return Vector3.zero;
        }

        public void AddForce(Vector3 forceDirection, float forceVelocity, ClothForceMode fmode = ClothForceMode.VelocityAdd)
        {
            if (IsValid() && forceDirection.magnitude > 0.0f && forceVelocity > 0.0f && fmode != ClothForceMode.None)
            {
                ref var tdata = ref MagicaManager.Team.GetTeamDataRef(Process.TeamId);
                tdata.forceMode = fmode;
                tdata.impactForce = forceDirection.normalized * forceVelocity;
            }
        }

        public void SetSkipWriting(bool sw)
        {
            if (IsValid())
            {
                Process.SetSkipWriting(sw);
            }
        }

        private RenderData GetRenderData(Renderer ren)
        {
            if (IsValid() == false || ren == null)
                return null;
            int handle = ren.GetInstanceID();
            return MagicaManager.Render.GetRendererData(handle);
        }

        public Mesh GetOriginalMesh(Renderer ren)
        {
            var rdata = GetRenderData(ren);
            return rdata != null ? rdata.originalMesh : null;
        }

        public Mesh GetCustomMesh(Renderer ren)
        {
            var rdata = GetRenderData(ren);
            return rdata != null ? rdata.customMesh : null;
        }

        public List<Transform> GetCustomBones(Renderer ren)
        {
            return GetRenderData(ren)?.transformList ?? null;
        }
    }
}
