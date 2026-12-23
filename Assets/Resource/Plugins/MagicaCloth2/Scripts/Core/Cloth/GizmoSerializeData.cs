// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp

namespace MagicaCloth2
{
    [System.Serializable]
    public class GizmoSerializeData
    {
        public bool always = false;

        public ClothDebugSettings clothDebugSettings = new ClothDebugSettings();

#if MC2_DEBUG
        public VirtualMeshDebugSettings proxyDebugSettings = new VirtualMeshDebugSettings();
        public VirtualMeshDebugSettings mappingDebugSettings = new VirtualMeshDebugSettings();
        public int debugMappingIndex = 0;
#endif

        public GizmoSerializeData()
        {
            clothDebugSettings.enable = true;
            clothDebugSettings.shape = true;
        }

        public bool IsAlways()
        {
            return always;
        }
    }
}
