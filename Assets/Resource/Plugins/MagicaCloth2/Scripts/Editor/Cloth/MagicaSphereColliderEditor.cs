// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEditor;

namespace MagicaCloth2
{
    [CustomEditor(typeof(MagicaSphereCollider))]
    [CanEditMultipleObjects]
    public class MagicaSphereColliderEditor : MagicaEditorBase
    {
        public override void OnInspectorGUI()
        {
            var scr = target as MagicaSphereCollider;
            const string undoName = "SphereCollider";

            serializedObject.Update();
            Undo.RecordObject(scr, undoName);

            using (var check = new EditorGUI.ChangeCheckScope())
            {

                var sizeValue = serializedObject.FindProperty("size");

                var size = sizeValue.vector3Value;
                float newSize = EditorGUILayout.Slider("Radius", size.x, 0.001f, 0.5f);

                ApplyMultiSelection<MagicaSphereCollider>(check.changed, undoName, x => x.SetSize(newSize));
            }

            EditorGUILayout.PropertyField(serializedObject.FindProperty("center"));

            EditorGUILayout.Space();
            var symmetryModeProperty = serializedObject.FindProperty("symmetryMode");
            EditorGUILayout.PropertyField(symmetryModeProperty);
            if (symmetryModeProperty.enumValueIndex >= (int)ColliderSymmetryMode.AutomaticTarget)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("symmetryTarget"));

            serializedObject.ApplyModifiedProperties();
        }
    }
}
