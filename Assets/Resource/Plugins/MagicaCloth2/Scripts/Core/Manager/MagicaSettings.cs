// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEngine;

namespace MagicaCloth2
{
    [AddComponentMenu("MagicaCloth2/MagicaSettings")]
    [HelpURL("https://magicasoft.jp/en/mc2_settings_component/")]
    public class MagicaSettings : ClothBehaviour
    {
        public enum RefreshMode
        {
            OnAwake = 0,

            EveryFrame = 1,

            OnStart = 2,

            Manual = 3,
        }

        public RefreshMode refreshMode = RefreshMode.OnAwake;

        [Range(Define.System.SimulationFrequency_Low, Define.System.SimulationFrequency_Hi)]
        public int simulationFrequency = Define.System.DefaultSimulationFrequency;

        [Range(Define.System.MaxSimulationCountPerFrame_Low, Define.System.MaxSimulationCountPerFrame_Hi)]
        public int maxSimulationCountPerFrame = Define.System.DefaultMaxSimulationCountPerFrame;

        public MagicaManager.InitializationLocation initializationLocation = MagicaManager.InitializationLocation.Start;

        public TimeManager.UpdateLocation updateLocation = TimeManager.UpdateLocation.AfterLateUpdate;

        public bool monitorPlayerLoop = false;

        [Min(0)]
        public int splitProxyMeshVertexCount = Define.System.SplitProxyMeshVertexCount;

        protected void Awake()
        {
            if (refreshMode == RefreshMode.OnAwake)
                Refresh();
        }

        protected void Start()
        {
            if (refreshMode == RefreshMode.OnStart)
                Refresh();
        }

        protected void Update()
        {
            if (refreshMode == RefreshMode.EveryFrame)
                Refresh();
        }

        protected void OnValidate()
        {
            if (Application.isPlaying)
                Refresh();
        }

        public void Refresh()
        {
            if (MagicaManager.IsPlaying())
            {
                simulationFrequency = Mathf.Clamp(simulationFrequency, Define.System.SimulationFrequency_Low, Define.System.SimulationFrequency_Hi);
                maxSimulationCountPerFrame = Mathf.Clamp(maxSimulationCountPerFrame, Define.System.MaxSimulationCountPerFrame_Low, Define.System.MaxSimulationCountPerFrame_Hi);

                MagicaManager.SetSimulationFrequency(simulationFrequency);
                MagicaManager.SetMaxSimulationCountPerFrame(maxSimulationCountPerFrame);
                MagicaManager.SetInitializationLocation(initializationLocation);
                MagicaManager.SetUpdateLocation(updateLocation);
                MagicaManager.SetSplitProxyMeshVertexCount(splitProxyMeshVertexCount);

                if (monitorPlayerLoop)
                    MagicaManager.InitCustomGameLoop();
            }
            else
            {
                Develop.LogError("MagicaManager is not starting!");
            }
        }
    }
}
