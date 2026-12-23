// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Text;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public class TimeManager : IManager, IValid
    {
        internal int simulationFrequency = Define.System.DefaultSimulationFrequency;

        internal int maxSimulationCountPerFrame = Define.System.DefaultMaxSimulationCountPerFrame;

        public enum UpdateLocation
        {
            AfterLateUpdate = 0,
            BeforeLateUpdate = 1,
        }
        internal UpdateLocation updateLocation = UpdateLocation.AfterLateUpdate;

        bool isValid = false;

        internal int FixedUpdateCount { get; private set; }

        internal float GlobalTimeScale = 1.0f;

        internal float SimulationDeltaTime { get; private set; }

        internal float MaxDeltaTime { get; private set; }

        internal float4 SimulationPower { get; private set; }

        public void Dispose()
        {
            isValid = true;

            GlobalTimeScale = 1.0f;
            FixedUpdateCount = 0;
            SimulationPower = 1.0f;

            MagicaManager.afterFixedUpdateDelegate -= AfterFixedUpdate;
            MagicaManager.afterRenderingDelegate -= AfterRenderring;
        }

        public void EnterdEditMode()
        {
            Dispose();
        }

        public void Initialize()
        {
            GlobalTimeScale = 1.0f;
            FixedUpdateCount = 0;
            SimulationPower = 1.0f;

            MagicaManager.afterFixedUpdateDelegate += AfterFixedUpdate;
            MagicaManager.afterRenderingDelegate += AfterRenderring;

            isValid = true;
        }

        public bool IsValid()
        {
            return isValid;
        }

        void AfterFixedUpdate()
        {
            FixedUpdateCount++;
        }

        void AfterRenderring()
        {
            FixedUpdateCount = 0;
        }

        internal void FrameUpdate()
        {
            simulationFrequency = Mathf.Clamp(simulationFrequency, Define.System.SimulationFrequency_Low, Define.System.SimulationFrequency_Hi);
            maxSimulationCountPerFrame = Mathf.Clamp(maxSimulationCountPerFrame, Define.System.MaxSimulationCountPerFrame_Low, Define.System.MaxSimulationCountPerFrame_Hi);
            GlobalTimeScale = Mathf.Clamp01(GlobalTimeScale);

            SimulationDeltaTime = 1.0f / simulationFrequency;

            MaxDeltaTime = SimulationDeltaTime * maxSimulationCountPerFrame;

            float t = Define.System.DefaultSimulationFrequency / (float)simulationFrequency;
            SimulationPower = new float4(
                t,
                t > 1.0f ? Mathf.Pow(t, 0.5f) : t,
                t > 1.0f ? Mathf.Pow(t, 0.3f) : t,
                Mathf.Pow(t, 1.8f)
                );
        }

        public void InformationLog(StringBuilder allsb)
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine($"========== Time Manager ==========");
            if (IsValid() == false)
            {
                sb.AppendLine($"Time Manager. Invalid");
            }
            else
            {
                sb.AppendLine($"SimulationFrequency:{simulationFrequency}");
                sb.AppendLine($"MaxSimulationCountPerFrame:{maxSimulationCountPerFrame}");
                sb.AppendLine($"GlobalTimeScale:{GlobalTimeScale}");
                sb.AppendLine($"SimulationDeltaTime:{SimulationDeltaTime}");
                sb.AppendLine($"SimulationPower:{SimulationPower}");
            }
            sb.AppendLine();

            Debug.Log(sb.ToString());
            allsb.Append(sb);
        }
    }
}
