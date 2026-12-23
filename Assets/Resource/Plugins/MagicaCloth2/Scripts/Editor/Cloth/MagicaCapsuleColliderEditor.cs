// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEditor;
using UnityEngine;

namespace MagicaCloth2
{
    [CustomEditor(typeof(MagicaCapsuleCollider))]
    [CanEditMultipleObjects]
    public class MagicaCapsuleColliderEditor : MagicaEditorBase
    {
        public override void OnInspectorGUI()
        {
            var scr = target as MagicaCapsuleCollider;
            const string undoName = "CapsuleCollider";

            serializedObject.Update();
            Undo.RecordObject(scr, undoName);

            var separationValue = serializedObject.FindProperty("radiusSeparation");

            var directionValue = serializedObject.FindProperty("direction");
            EditorGUILayout.PropertyField(directionValue);

            EditorGUILayout.PropertyField(serializedObject.FindProperty("reverseDirection"));

            var alignedOnCenterValue = serializedObject.FindProperty("alignedOnCenter");
            EditorGUILayout.PropertyField(alignedOnCenterValue);

            var sizeValue = serializedObject.FindProperty("size");
            var size = sizeValue.vector3Value;


            using (var check = new EditorGUI.ChangeCheckScope())
            {
                var newSize = EditorGUILayout.Slider("Length", size.z, 0.0f, 2.0f);
                ApplyMultiSelection<MagicaCapsuleCollider>(check.changed, undoName, x => x.SetSizeZ(newSize));
            }

            float lineHight = EditorGUIUtility.singleLineHeight;

            {
                Rect r = EditorGUILayout.GetControlRect();

                var positionA = EditorGUI.PrefixLabel(r, GUIUtility.GetControlID(FocusType.Passive), new GUIContent(scr.radiusSeparation ? "Start Radius" : "Radius"));

                float w = positionA.width;
                var buttonRect = new Rect(positionA.x + w - 30, r.y, 30, lineHight);
                var sliderRect = new Rect(positionA.x, r.y, Mathf.Max(w - 35, 0), lineHight);

                using (var check = new EditorGUI.ChangeCheckScope())
                {
                    var newSize = EditorGUI.Slider(sliderRect, size.x, 0.001f, 0.5f);
                    ApplyMultiSelection<MagicaCapsuleCollider>(check.changed, undoName, x => x.SetSizeX(newSize));
                }

                if (GUI.Button(buttonRect, scr.radiusSeparation ? "X" : "S"))
                {
                    separationValue.boolValue = !separationValue.boolValue;
                }
            }

            if (separationValue.boolValue)
            {
                Rect r = EditorGUILayout.GetControlRect();

                var positionA = EditorGUI.PrefixLabel(r, GUIUtility.GetControlID(FocusType.Passive), new GUIContent("End Radius"));

                float w = positionA.width;
                var sliderRect = new Rect(positionA.x, r.y, Mathf.Max(w - 35, 0), lineHight);

                using (var check = new EditorGUI.ChangeCheckScope())
                {
                    var newSize = EditorGUI.Slider(sliderRect, size.y, 0.001f, 0.5f);
                    ApplyMultiSelection<MagicaCapsuleCollider>(check.changed, undoName, x => x.SetSizeY(newSize));
                }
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
