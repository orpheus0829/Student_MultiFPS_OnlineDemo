// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEngine;

namespace MagicaCloth2
{
    [AddComponentMenu("MagicaCloth2/MagicaCloth")]
    [HelpURL("https://magicasoft.jp/en/mc2_magicaclothcomponent/")]
    public partial class MagicaCloth : ClothBehaviour, IValid
    {
        [SerializeField]
        private ClothSerializeData serializeData = new ClothSerializeData();
        public ClothSerializeData SerializeData => serializeData;

        [SerializeField]
        internal ClothSerializeData2 serializeData2 = new ClothSerializeData2();

#if UNITY_EDITOR
        [SerializeField]
        private GizmoSerializeData gizmoSerializeData = new GizmoSerializeData();
        public GizmoSerializeData GizmoSerializeData => gizmoSerializeData;
#endif

        private ClothProcess process = new ClothProcess();
        public ClothProcess Process
        {
            get
            {
                process.cloth = this;
                return process;
            }
        }

        public Transform ClothTransform => transform;

        public MagicaCloth SyncPartnerCloth
        {
            get
            {
                var syncCloth = SerializeData.IsBoneSpring() ? null : SerializeData.selfCollisionConstraint.GetSyncPartner();
                return syncCloth == this ? null : syncCloth;
            }
        }

        public bool IsValid()
        {
            return MagicaManager.IsPlaying() && Process.IsValid() && Process.TeamId > 0;
        }

        protected void Reset()
        {
#if UNITY_EDITOR
            serializeData2.preBuildData.buildId = PreBuildSerializeData.GenerateBuildID();
#endif
        }

        protected void OnValidate()
        {
            Process.DataUpdate();
        }

        protected void Awake()
        {
            if (MagicaManager.initializationLocation == MagicaManager.InitializationLocation.Awake)
            {
                Process.Init();
                MagicaManager.Team.RemoveMonitoringProcess(Process);
            }
        }

        protected void OnEnable()
        {
            Process.StartUse();
        }

        protected void OnDisable()
        {
            Process.EndUse();
        }

        protected void Start()
        {
            if (MagicaManager.initializationLocation == MagicaManager.InitializationLocation.Start)
            {
                Process.Init();
                MagicaManager.Team.RemoveMonitoringProcess(Process);
            }

            Process.AutoBuild();
        }

        protected void OnDestroy()
        {
            Process.Dispose();
        }

        public override int GetMagicaHashCode()
        {
            int hash = SerializeData.GetHashCode() + serializeData2.GetHashCode();
            hash += isActiveAndEnabled ? GetInstanceID() : 0;
            return hash;
        }
    }
}
