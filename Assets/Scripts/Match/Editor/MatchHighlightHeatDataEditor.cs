using System.Reflection;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(MatchHighlightHeatData))]
public sealed class MatchHighlightHeatDataEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        float previousWidth = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = Mathf.Max(220f, EditorGUIUtility.currentViewWidth * 0.55f);
        try
        {
            SerializedProperty property = serializedObject.GetIterator();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.propertyPath == "m_Script") continue;
                FieldInfo field = typeof(MatchHighlightHeatData).GetField(property.name, BindingFlags.Instance | BindingFlags.NonPublic);
                InspectorNameAttribute label = field?.GetCustomAttribute<InspectorNameAttribute>();
                EditorGUILayout.PropertyField(property, new GUIContent(label?.displayName ?? property.displayName), true);
            }
        }
        finally
        {
            EditorGUIUtility.labelWidth = previousWidth;
        }
        serializedObject.ApplyModifiedProperties();
    }
}
