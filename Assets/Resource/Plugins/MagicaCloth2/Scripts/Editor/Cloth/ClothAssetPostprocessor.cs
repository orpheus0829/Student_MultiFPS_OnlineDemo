// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEditor;

namespace MagicaCloth2
{
    public class ClothAssetPostprocessor : AssetPostprocessor
    {
        protected static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
#if false
            foreach (string str in importedAssets)
            {
                Debug.Log("@Reimported Asset: " + str);
            }
            foreach (string str in deletedAssets)
            {
                Debug.Log("@Deleted Asset: " + str);
            }

            for (int i = 0; i < movedAssets.Length; i++)
            {
                Debug.Log("@Moved Asset: " + movedAssets[i] + " from: " + movedFromAssetPaths[i]);
            }
#endif
            ClothEditorManager.UpdateFromAssetImport(importedAssets);
        }
    }
}
