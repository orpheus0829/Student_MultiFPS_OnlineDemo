using UnityEditor;

[CustomEditor(typeof(ModeDefinitionSO))]
public sealed class ModeDefinitionSOEditor : Editor
{
    private SerializedProperty _items;

    private void OnEnable()
    {
        _items = serializedObject.FindProperty("_items");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        DrawPropertiesExcluding(serializedObject, "m_Script", "_items");
        ModeDefinitionSO mode = (ModeDefinitionSO)target;
        if (mode.Kind == ModeKind.Bomb)
        {
            EditorGUILayout.HelpBox(
                "爆破由常规每边局数和加时每边局数决定。常规先到每边局数加 1 胜；打平后加时先到两项局数之和胜。各阶段打完一边的局数就换边，达到目标立即结束。",
                MessageType.Info);
        }
        if (mode.IsBuiltIn)
        {
            EditorGUILayout.LabelField("内置配置项（不可删除）", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true))
            {
                for (int i = 0; i < _items.arraySize; i++)
                {
                    EditorGUILayout.PropertyField(
                        _items.GetArrayElementAtIndex(i),
                        true);
                }
            }
        }
        else
        {
            EditorGUILayout.PropertyField(_items, true);
        }
        serializedObject.ApplyModifiedProperties();
    }
}
