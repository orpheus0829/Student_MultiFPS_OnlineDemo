// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using UnityEngine;

namespace MagicaCloth2
{
    public static partial class MagicaManager
    {
        public static Action OnPreSimulation;

        public static Action OnPostSimulation;


        public static void SetGlobalTimeScale(float timeScale)
        {
            if (IsPlaying())
            {
                Time.GlobalTimeScale = Mathf.Clamp01(timeScale);
            }
        }

        public static float GetGlobalTimeScale()
        {
            if (IsPlaying())
            {
                return Time.GlobalTimeScale;
            }
            else
            {
                Develop.LogError("MagicaManager is not starting!");
                return 1.0f;
            }
        }

        public static void SetSimulationFrequency(int freq)
        {
            if (IsPlaying())
                Time.simulationFrequency = Mathf.Clamp(freq, Define.System.SimulationFrequency_Low, Define.System.SimulationFrequency_Hi);
        }

        public static int GetSimulationFrequency()
        {
            if (IsPlaying())
                return Time.simulationFrequency;
            else
            {
                Develop.LogError("MagicaManager is not starting!");
                return 0;
            }
        }

        public static void SetMaxSimulationCountPerFrame(int count)
        {
            if (IsPlaying())
                Time.maxSimulationCountPerFrame = Mathf.Clamp(count, Define.System.MaxSimulationCountPerFrame_Low, Define.System.MaxSimulationCountPerFrame_Hi);
        }

        public static int GetMaxSimulationCountPerFrame()
        {
            if (IsPlaying())
                return Time.maxSimulationCountPerFrame;
            else
            {
                Develop.LogError("MagicaManager is not starting!");
                return 0;
            }
        }

        public static void SetUpdateLocation(TimeManager.UpdateLocation updateLocation)
        {
            if (IsPlaying())
                Time.updateLocation = updateLocation;
        }

        public static TimeManager.UpdateLocation GetUpdateLocation()
        {
            if (IsPlaying())
                return Time.updateLocation;
            else
            {
                Develop.LogError("MagicaManager is not starting!");
                return TimeManager.UpdateLocation.AfterLateUpdate;
            }
        }

        public static void UnloadUnusedData()
        {
            if (IsPlaying())
            {
                PreBuild.UnloadUnusedData();
            }
        }

        public enum InitializationLocation
        {
            Start = 0,

            Awake = 1,
        }
        internal static InitializationLocation initializationLocation = InitializationLocation.Start;

        public static void SetInitializationLocation(InitializationLocation initLocation)
        {
            initializationLocation = initLocation;
        }

        public static void SetSplitProxyMeshVertexCount(int vertexCount)
        {
            if (IsPlaying())
                Simulation.splitProxyMeshVertexCount = vertexCount;
        }

        public static int GetSplitProxyMeshVertexCount()
        {
            if (IsPlaying())
                return Simulation.splitProxyMeshVertexCount;
            else
            {
                Develop.LogError("MagicaManager is not starting!");
                return 0;
            }
        }
    }
}
