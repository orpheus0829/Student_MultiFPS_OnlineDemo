// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEditor;
using UnityEngine;

namespace MagicaCloth2
{
    [CustomPropertyDrawer(typeof(CheckSliderSerializeData))]
    public class CheckSliderSerializeDataDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            float lineHight = EditorGUIUtility.singleLineHeight;
            float y = position.y;

            EditorGUI.BeginProperty(position, label, property);

            var useProperty = property.FindPropertyRelative("use");
            var valueProperty = property.FindPropertyRelative("value");

            Rect positionA;
            using (new EditorGUI.DisabledScope(!useProperty.boolValue))
            {
                positionA = EditorGUI.PrefixLabel(position, GUIUtility.GetControlID(FocusType.Passive), label);
            }

            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            var minmax = MagicaClothEditor.GetPropertyMinMax(property.name);

            float w = positionA.width;
            const float toggleSize = 20;
            var buttonRect = new Rect(positionA.x, y, toggleSize, lineHight);
            var sliderRect = new Rect(positionA.x + toggleSize, y, Mathf.Max(w - toggleSize, 0), lineHight);

            EditorGUI.PropertyField(buttonRect, useProperty, GUIContent.none);
            using (new EditorGUI.DisabledScope(!useProperty.boolValue))
            {
                EditorGUI.Slider(sliderRect, valueProperty, minmax.x, minmax.y, GUIContent.none);
            }

            EditorGUI.indentLevel = indent;

            EditorGUI.EndProperty();
        }
    }
}
