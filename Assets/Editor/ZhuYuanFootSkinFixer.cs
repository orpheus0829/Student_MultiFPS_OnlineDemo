#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ZhuYuanFootSkinFixer
{
    private const string PrefabPath = "Assets/Prefabs/Characters/Models/ZhuYuan.prefab";
    internal const string FbxPath = "Assets/Resource/Characters/ZhuYuan/ZhuYuan.fbx";
    private const string MeshFolder = "Assets/Resource/Characters/ZhuYuan/Meshes";

    [MenuItem("GunDemo/角色/修复朱鸢脚部蒙皮")]
    public static void Fix()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("朱鸢脚部蒙皮只能在编辑模式修复。");
            return;
        }

        Mesh sourceMesh = AssetDatabase.LoadAllAssetsAtPath(FbxPath)
            .OfType<Mesh>()
            .OrderByDescending(mesh => mesh.vertexCount)
            .FirstOrDefault();
        if (!sourceMesh) throw new InvalidOperationException("朱鸢 FBX 中找不到网格。");

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            SkinnedMeshRenderer renderer = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (!renderer) throw new InvalidOperationException("朱鸢 Prefab 中找不到蒙皮渲染器。");
            renderer.sharedMesh = sourceMesh;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        if (AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.DeleteAsset(MeshFolder);
        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.SaveAssets();
        Debug.Log("朱鸢脚部蒙皮已改为 FBX 导入时修复，无需大 Mesh 资产或 Git LFS。");
    }

    internal static int FixRenderer(SkinnedMeshRenderer renderer)
    {
        if (!renderer || !renderer.sharedMesh ||
            !TryFindBone(renderer.bones, "つま先.L", out int leftToe) ||
            !TryFindBone(renderer.bones, "つま先.R", out int rightToe) ||
            !TryFindBone(renderer.bones, "足首D.L", out int leftAnkle) ||
            !TryFindBone(renderer.bones, "足首D.R", out int rightAnkle)) return 0;

        BoneWeight[] weights = renderer.sharedMesh.boneWeights;
        int remapped = 0;
        for (int i = 0; i < weights.Length; i++)
        {
            BoneWeight weight = weights[i];
            weight.boneIndex0 = Remap(weight.boneIndex0, leftToe, leftAnkle, ref remapped);
            weight.boneIndex1 = Remap(weight.boneIndex1, leftToe, leftAnkle, ref remapped);
            weight.boneIndex2 = Remap(weight.boneIndex2, leftToe, leftAnkle, ref remapped);
            weight.boneIndex3 = Remap(weight.boneIndex3, leftToe, leftAnkle, ref remapped);
            weight.boneIndex0 = Remap(weight.boneIndex0, rightToe, rightAnkle, ref remapped);
            weight.boneIndex1 = Remap(weight.boneIndex1, rightToe, rightAnkle, ref remapped);
            weight.boneIndex2 = Remap(weight.boneIndex2, rightToe, rightAnkle, ref remapped);
            weight.boneIndex3 = Remap(weight.boneIndex3, rightToe, rightAnkle, ref remapped);
            weights[i] = weight;
        }
        renderer.sharedMesh.boneWeights = weights;
        renderer.sharedMesh.RecalculateBounds();
        return remapped;
    }

    private static int Remap(int value, int source, int destination, ref int count)
    {
        if (value != source) return value;
        count++;
        return destination;
    }

    private static bool TryFindBone(Transform[] bones, string name, out int index)
    {
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] && string.Equals(bones[i].name, name, StringComparison.Ordinal))
            {
                index = i;
                return true;
            }
        }
        index = -1;
        return false;
    }

}

public sealed class ZhuYuanModelPostprocessor : AssetPostprocessor
{
    private void OnPostprocessModel(GameObject root)
    {
        if (!string.Equals(assetPath, ZhuYuanFootSkinFixer.FbxPath, StringComparison.Ordinal)) return;
        int remapped = 0;
        foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            remapped += ZhuYuanFootSkinFixer.FixRenderer(renderer);
        }
        Debug.Log($"朱鸢 FBX 导入：已合并 {remapped} 个脚趾蒙皮影响到 D 脚踝。");
    }
}
#endif
