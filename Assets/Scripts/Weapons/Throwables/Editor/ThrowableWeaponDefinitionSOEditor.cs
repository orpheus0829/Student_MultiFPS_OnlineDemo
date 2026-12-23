using System;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ThrowableWeaponDefinitionSO), true)]
public sealed class ThrowableWeaponDefinitionSOEditor : Editor
{
    private bool _showBasic = true;
    private bool _showThrowable = true;
    private bool _showAudio = true;
    private bool _showGrip = true;
    private bool _showSpecial = true;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        DrawTitle();
        DrawBasicSection();
        DrawThrowableSection();
        DrawAudioSection();
        DrawGripSection();
        DrawSpecialSection();

        serializedObject.ApplyModifiedProperties();
    }

    private void DrawTitle()
    {
        SerializedProperty nameProperty = Find("_basic._weaponName");
        string displayName = nameProperty != null &&
            !string.IsNullOrWhiteSpace(nameProperty.stringValue)
            ? nameProperty.stringValue
            : "未命名投掷物";

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField(displayName, EditorStyles.boldLabel);
        EditorGUILayout.Space(4f);
    }

    private void DrawBasicSection()
    {
        _showBasic = EditorGUILayout.BeginFoldoutHeaderGroup(_showBasic, "基础信息");
        if (_showBasic)
        {
            Draw("_basic._weaponId", "投掷物 ID");
            Draw("_basic._weaponName", "投掷物名称");
            Draw("_basic._category", "武器类别");
            Draw("_basic._tags", "投掷物标签");
            Draw("_basic._iconResourceId", "投掷物图标");
            Draw("_basic._silhouetteResourceId", "投掷物剪影");
            Draw("_basic._ragdollImpulse", "布娃娃冲击力");
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void DrawThrowableSection()
    {
        _showThrowable = EditorGUILayout.BeginFoldoutHeaderGroup(_showThrowable, "投掷物规则");
        if (_showThrowable)
        {
            DrawSubTitle("分类与携带");
            Draw("_category", "道具类别");
            Draw("_effectType", "效果类型");
            Draw("_carryCount", "最大携带数量");

            DrawSubTitle("投掷与效果");
            Draw("_fuseDuration", "最大引爆时间");
            Draw("_damage", "基础伤害");
            Draw("_effectRadius", "作用半径");
            Draw("_statusDuration", "状态持续时间");
            Draw("_elasticity", "弹性");

            DrawSubTitle("资源");
            Draw("_modelResourceId", "投掷物模型");
            Draw("_projectilePrefabResourceId", "飞行实体预制体");
            Draw("_warningIconResourceId", "投掷物警示图标");
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void DrawAudioSection()
    {
        _showAudio = EditorGUILayout.BeginFoldoutHeaderGroup(_showAudio, "音效与爆闪");
        if (_showAudio)
        {
            DrawResourceIdList(Find("_audio._effectSoundResourceIds"),
                "特效音效", typeof(AudioClip));
            Draw("_audio._audioBus", "音效轨道");
            Draw("_audio._pitchRange", "音调范围");
            Draw("_audio._volumeRange", "音量范围");
            Draw("_audio._minAudibleDistance", "最小可听距离");
            Draw("_audio._maxAudibleDistance", "最大可听距离和 AI 听觉半径");

            DrawSubTitle("爆闪光源");
            Draw("_burstLightIntensity", "光源强度");
            Draw("_burstLightRange", "光源范围");
            Draw("_burstLightDuration", "光源持续时间");
            Draw("_burstLightColor", "光源颜色");
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void DrawGripSection()
    {
        _showGrip = EditorGUILayout.BeginFoldoutHeaderGroup(_showGrip, "手掌附着与模型表现");
        if (_showGrip)
        {
            DrawSubTitle("第一人称");
            Draw("_firstPersonGripPosition", "手掌局部位置");
            Draw("_firstPersonGripRotation", "手掌局部旋转");

            DrawSubTitle("第三人称");
            Draw("_thirdPersonGripPosition", "手掌局部位置");
            Draw("_thirdPersonGripRotation", "手掌局部旋转");

            DrawSubTitle("模型");
            Draw("_modelScale", "模型缩放");
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void DrawSpecialSection()
    {
        _showSpecial = EditorGUILayout.BeginFoldoutHeaderGroup(_showSpecial, "专属效果参数");
        if (_showSpecial)
        {
            if (target is IncendiaryBottleDefinitionSO)
            {
                DrawSubTitle("燃烧区域");
                Draw("_burnDuration", "燃烧持续时间");
                Draw("_tickInterval", "伤害间隔");
                Draw("_tickDamageMultiplier", "每次伤害倍率");

                DrawSubTitle("火焰蔓延");
                Draw("_flameVisualResourceId", "单个火苗预制体");
                Draw("_flameSpreadSpeed", "火势蔓延速度");
                Draw("_flameGrowthSpeed", "火苗长大速度");
                Draw("_flameShrinkSpeed", "火苗缩小速度");
                Draw("_flameHeightTolerance", "蔓延高度容差");
                Draw("_flameSpawnIntervalRange", "火苗生成间隔范围");
                Draw("_flameDensity", "火苗密度（1为默认，2为上限）");
                Draw("_flameRandomSeed", "火焰随机种子");
                Draw("_maximumFlames", "火苗数量上限");
            }
            else if (target is ElectricPulseDefinitionSO)
            {
                DrawSubTitle("电能脉冲");
                Draw("_pulseRadius", "脉冲作用半径");
                Draw("_visualDuration", "闪电特效保持时间");

                DrawSubTitle("闪电表现");
                Draw("_visualPrefabResourceId", "球状闪电预制体");
                Draw("_visualExpandSpeed", "闪电放大速度");
                Draw("_visualRadiusMultiplier", "闪电视觉半径倍率");
                Draw("_visualShrinkDuration", "闪电收缩时间");
                Draw("_visualShrinkAcceleration", "闪电收缩加速度");
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "当前投掷物没有额外的专属参数。通用投掷规则在上方配置。",
                    MessageType.None);
            }
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void DrawResourceIdList(
        SerializedProperty property,
        string label,
        Type resourceType)
    {
        if (property == null)
        {
            return;
        }

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField(label, GUILayout.ExpandWidth(true));
        if (GUILayout.Button("添加", GUILayout.Width(48f)))
        {
            property.arraySize++;
        }
        if (GUILayout.Button("删除末项", GUILayout.Width(72f)) && property.arraySize > 0)
        {
            property.arraySize--;
        }
        EditorGUILayout.EndHorizontal();

        EditorGUI.indentLevel++;
        for (int i = 0; i < property.arraySize; i++)
        {
            SerializedProperty item = property.GetArrayElementAtIndex(i);
            ResourceIdDrawer.DrawLayout(
                item,
                new GUIContent("第 " + (i + 1) + " 个"),
                resourceType);
        }
        EditorGUI.indentLevel--;
    }

    private void DrawSubTitle(string label)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
    }

    private void Draw(string path, string label, string tooltip = "")
    {
        SerializedProperty property = Find(path);
        if (property != null)
        {
            EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip));
        }
    }

    private SerializedProperty Find(string path)
    {
        return serializedObject.FindProperty(path);
    }
}

