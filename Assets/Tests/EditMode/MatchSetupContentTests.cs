using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class MatchSetupContentTests
{
    [Test]
    public void CustomBombDefinition_DerivesTargetsFromSideLengths()
    {
        Object source = AssetDatabase.LoadMainAssetAtPath("Assets/SO/Modes/Bomb.asset");
        Object custom = Object.Instantiate(source);
        try
        {
            SerializedObject serialized = new SerializedObject(custom);
            serialized.FindProperty("_isBuiltIn").boolValue = false;
            SerializedProperty items = serialized.FindProperty("_items");
            for (int i = 0; i < items.arraySize; i++)
            {
                SerializedProperty item = items.GetArrayElementAtIndex(i);
                string key = item.FindPropertyRelative("_key").stringValue;
                if (key == "bomb.regulationHalfRounds")
                    item.FindPropertyRelative("_number").floatValue = 4f;
                if (key == "bomb.overtimeHalfRounds")
                    item.FindPropertyRelative("_number").floatValue = 7f;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            custom.GetType().GetMethod("OnValidate",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(custom, null);
            serialized.Update();
            Assert.That(serialized.FindProperty("_scoreToWin").intValue, Is.EqualTo(5));
            foreach (var expected in new[]
            {
                (Key: "match.totalRounds", Value: 8),
                (Key: "match.roundsToWin", Value: 5),
                (Key: "bomb.roundsToWin", Value: 5),
                (Key: "bomb.overtimeRoundsToWin", Value: 11)
            })
            {
                SerializedProperty item = null;
                for (int i = 0; i < items.arraySize; i++)
                {
                    SerializedProperty candidate = items.GetArrayElementAtIndex(i);
                    if (candidate.FindPropertyRelative("_key").stringValue == expected.Key)
                    {
                        item = candidate;
                        break;
                    }
                }
                Assert.That(item, Is.Not.Null, expected.Key);
                Assert.That(Mathf.RoundToInt(item.FindPropertyRelative("_number").floatValue),
                    Is.EqualTo(expected.Value), expected.Key);
            }
        }
        finally
        {
            Object.DestroyImmediate(custom);
        }
    }

    [Test]
    public void BombSeries_UsesConfigurableHalfRoundsAndAuthoredThreeLineTopScore()
    {
        Object bomb = AssetDatabase.LoadMainAssetAtPath(
            "Assets/SO/Modes/Bomb.asset");
        Assert.That(bomb, Is.Not.Null);
        SerializedProperty items = new SerializedObject(bomb).FindProperty("_items");
        SerializedProperty totalRounds = null;
        for (int i = 0; i < items.arraySize; i++)
        {
            SerializedProperty item = items.GetArrayElementAtIndex(i);
            if (item.FindPropertyRelative("_key").stringValue == "match.totalRounds")
            {
                totalRounds = item;
                break;
            }
        }
        Assert.That(totalRounds, Is.Not.Null);
        int total = Mathf.RoundToInt(totalRounds.FindPropertyRelative("_number").floatValue);
        Assert.That(total, Is.EqualTo(12));
        Assert.That(total % 2, Is.EqualTo(0));

        GameObject hud = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab");
        Assert.That(hud, Is.Not.Null);
        Component scoreboard = hud.GetComponentsInChildren<Component>(true)
            .FirstOrDefault(component => component && component.GetType().Name == "ScoreboardUI");
        Assert.That(scoreboard, Is.Not.Null);
        SerializedObject serialized = new SerializedObject(scoreboard);
        Component mode = serialized.FindProperty("_scoreCaptionText")
            .objectReferenceValue as Component;
        Component progress = serialized.FindProperty("_roundProgressText")
            .objectReferenceValue as Component;
        Component timer = serialized.FindProperty("_roundTimerText")
            .objectReferenceValue as Component;
        Assert.That(mode, Is.Not.Null);
        Assert.That(progress, Is.Not.Null);
        Assert.That(timer, Is.Not.Null);
        Assert.That(mode.name, Is.EqualTo("模式名称"));
        Assert.That(progress.name, Is.EqualTo("回合进度"));
        Assert.That(timer.name, Is.EqualTo("本小局计时"));
        Assert.That(mode.transform.parent, Is.EqualTo(progress.transform.parent));
        Assert.That(progress.transform.parent, Is.EqualTo(timer.transform.parent));
    }

    [Test]
    public void MatchSetupPrefabs_KeepAuthoredCanvasHierarchyAndUiRenderers()
    {
        GameObject tablet = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/UI/MatchSetup/MatchSetupTablet.prefab");
        Assert.That(tablet, Is.Not.Null);
        Assert.That(tablet.GetComponent<Canvas>(), Is.Not.Null);
        Transform motion = tablet.transform.Find("TabletMotionRoot");
        Transform mask = motion.Find("ScreenMask");
        Assert.That((motion as RectTransform).sizeDelta,
            Is.EqualTo(new Vector2(1698f, 1104f)));
        Assert.That((mask as RectTransform).sizeDelta,
            Is.EqualTo(new Vector2(1374f, 770f)));
        Assert.That(mask.Find("ScreenContentRoot/Header"), Is.Not.Null);
        Assert.That(mask.Find("ScreenContentRoot/Pages/ModePage"), Is.Not.Null);
        Assert.That(mask.Find("ScreenContentRoot/Pages/MapPage"), Is.Not.Null);
        Assert.That(mask.Find("ScreenContentRoot/Pages/TeamPage"), Is.Not.Null);
        Assert.That(motion.GetChild(motion.childCount - 1).name, Is.EqualTo("TabletFrame"));

        Component[] rounded = tablet.GetComponentsInChildren<Component>(true)
            .Where(item => item && item.GetType().Name == "RoundedRectGraphic")
            .ToArray();
        Assert.That(rounded.Length, Is.GreaterThan(0));
        Assert.That(rounded.All(item => item.GetComponent<CanvasRenderer>()), Is.True);
    }

    [Test]
    public void MatchSetupTablet_LoadingAndAiOptionsHaveClearAuthoredPresentation()
    {
        GameObject tablet = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/UI/MatchSetup/MatchSetupTablet.prefab");
        Assert.That(tablet, Is.Not.Null);

        Transform loading = tablet.transform.Find(
            "TabletMotionRoot/ScreenMask/LoadingOverlay/LoadingImage");
        Assert.That(loading, Is.Not.Null);
        RectTransform loadingRect = loading as RectTransform;
        Assert.That(loadingRect.anchorMin, Is.EqualTo(Vector2.zero));
        Assert.That(loadingRect.anchorMax, Is.EqualTo(Vector2.one));
        Assert.That(loadingRect.sizeDelta, Is.EqualTo(Vector2.zero));
        RectTransform loadingOverlay = loading.parent as RectTransform;
        RectTransform screenMask = loadingOverlay.parent as RectTransform;
        Assert.That(loadingOverlay.rect.size, Is.EqualTo(screenMask.rect.size));

        Component[] dropdowns = tablet.GetComponentsInChildren<Component>(true)
            .Where(item => item && item.GetType().Name == "TMP_Dropdown")
            .ToArray();
        Assert.That(dropdowns.Length, Is.GreaterThanOrEqualTo(2));
        for (int i = 0; i < dropdowns.Length; i++)
        {
            if (dropdowns[i].name != "ModelDropdown" &&
                dropdowns[i].name != "DifficultyDropdown")
            {
                continue;
            }

            SerializedObject dropdown = new SerializedObject(dropdowns[i]);
            RectTransform templateTransform = dropdown.FindProperty("m_Template")
                .objectReferenceValue as RectTransform;
            Image field = dropdowns[i].GetComponent<Image>();
            Graphic template = templateTransform
                ? templateTransform.GetComponent<Graphic>()
                : null;
            Assert.That(field, Is.Not.Null);
            Assert.That(template, Is.Not.Null);
            Assert.That(Vector4.Distance(field.color, Color.white),
                Is.GreaterThan(0.1f));
            Assert.That(Vector4.Distance(field.color, template.color),
                Is.GreaterThan(0.4f));
            Component caption = dropdown.FindProperty("m_CaptionText")
                .objectReferenceValue as Component;
            SerializedProperty captionColor = caption
                ? new SerializedObject(caption).FindProperty("m_fontColor")
                : null;
            Assert.That(captionColor, Is.Not.Null);
            Assert.That(captionColor.colorValue.grayscale, Is.LessThan(0.3f));
        }
    }

    [Test]
    public void MatchSetupTablet_ThirdPersonToggleIsVisibleConnectedAndEnabledByDefault()
    {
        GameObject tablet = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/UI/MatchSetup/MatchSetupTablet.prefab");
        Assert.That(tablet, Is.Not.Null);
        Component view = tablet.GetComponentsInChildren<Component>(true)
            .FirstOrDefault(item => item && item.GetType().Name == "MatchSetupTabletView");
        Assert.That(view, Is.Not.Null);

        SerializedObject serialized = new SerializedObject(view);
        Component toggle = serialized.FindProperty("_thirdPersonToggle")
            .objectReferenceValue as Component;
        Assert.That(toggle, Is.Not.Null);
        Assert.That(toggle.GetType().Name, Is.EqualTo("Toggle"));
        Assert.That(toggle.name, Is.EqualTo("ThirdPersonToggle"));
        Component label = toggle.GetComponentsInChildren<Component>(true)
            .FirstOrDefault(item => item && item.GetType().Name == "TextMeshProUGUI");
        Assert.That(label, Is.Not.Null);
        Assert.That(label.GetType().GetProperty("text").GetValue(label),
            Is.EqualTo("允许第三人称"));
        Assert.That(toggle.GetType().GetProperty("isOn").GetValue(toggle), Is.EqualTo(true));

        RectTransform teamPage = tablet.transform.Find(
            "TabletMotionRoot/ScreenMask/ScreenContentRoot/Pages/TeamPage") as RectTransform;
        RectTransform toggleRect = toggle.transform as RectTransform;
        RectTransform startButton = teamPage.Find("StartButton") as RectTransform;
        Assert.That(teamPage, Is.Not.Null);
        Assert.That(toggleRect.parent, Is.EqualTo(teamPage));
        Assert.That(startButton, Is.Not.Null);
        Rect toggleBounds = GetBoundsInParent(toggleRect, teamPage);
        Rect pageBounds = teamPage.rect;
        Rect startBounds = GetBoundsInParent(startButton, teamPage);
        Assert.That(pageBounds.Contains(toggleBounds.min), Is.True);
        Assert.That(pageBounds.Contains(toggleBounds.max), Is.True);
        Assert.That(toggleBounds.Overlaps(startBounds), Is.False);
    }

    private static Rect GetBoundsInParent(RectTransform child, RectTransform parent)
    {
        Vector3[] corners = new Vector3[4];
        child.GetWorldCorners(corners);
        Vector3 first = parent.InverseTransformPoint(corners[0]);
        Vector3 second = parent.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(first.x, first.y, second.x, second.y);
    }

    [Test]
    public void TestHall_IsNotAFormalBuildScene()
    {
        Assert.That(
            EditorBuildSettings.scenes.Any(scene =>
                scene.path == "Assets/A_Scenes/Test Hall.unity" && scene.enabled),
            Is.False);
        Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(
            "Assets/A_Scenes/Test Hall.unity"), Is.Not.Null);
    }

    [Test]
    public void LobbyMaps_HaveRegisteredPreviewIdsAndExcludeExample()
    {
        for (int index = 1; index <= 5; index++)
        {
            Object map = AssetDatabase.LoadMainAssetAtPath(
                $"Assets/SO/Maps/BattleField{index}.asset");
            SerializedObject serialized = new SerializedObject(map);
            Assert.That(serialized.FindProperty("_isLobbySelectable").boolValue, Is.True);
            Assert.That(serialized.FindProperty("_previewResourceId").stringValue,
                Is.EqualTo($"ui.match.map.battlefield{index}.preview"));
        }
        Object example = AssetDatabase.LoadMainAssetAtPath(
            "Assets/SO/Maps/Example.asset");
        SerializedObject serializedExample = new SerializedObject(example);
        Assert.That(serializedExample.FindProperty("_isLobbySelectable").boolValue, Is.False);
    }

    [Test]
    public void FormalBattlefields_KeepAuthoredLocalCombatPlayer()
    {
        for (int index = 1; index <= 5; index++)
        {
            string path = $"Assets/A_Scenes/BattleField{index}.unity";
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            int playerCount = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
            {
                playerCount += roots[rootIndex]
                    .GetComponentsInChildren<Component>(true)
                    .Count(item => item &&
                        item.GetType().Name == "PlayerControlAuthorityCtrl");
            }
            EditorSceneManager.CloseScene(scene, true);
            Assert.That(playerCount, Is.EqualTo(1), path);
        }
    }

}
