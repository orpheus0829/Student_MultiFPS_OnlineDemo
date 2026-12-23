// Magica Cloth 2.
// Copyright (c) 2024 MagicaSoft.
// https://magicasoft.jp
using System;
using UnityEditor;

namespace MagicaCloth2
{
    public class MagicaEditorBase : Editor
    {
        protected void ApplyMultiSelection<T>(bool changed, string undoName, Action<T> act) where T : ClothBehaviour
        {
            if (changed)
            {
                foreach (var obj in targets)
                {
                    var tscr = obj as T;

                    Undo.RecordObject(tscr, undoName);

                    act(tscr);
                    EditorUtility.SetDirty(tscr);

                    tscr.GetType().GetMethod("OnValidate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(tscr, null);
                }
            }
        }
    }
}
