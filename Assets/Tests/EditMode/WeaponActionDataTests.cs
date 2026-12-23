using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using System.Reflection;

namespace GunDemo.Tests
{
    public sealed class WeaponActionDataTests
    {
        [Test]
        public void PlayableWeaponsHaveDistinctScoreAndRecoilData()
        {
            string[] names = { "AK", "ASVal", "KXG12", "Kar98k", "M1911", "MPS5", "PDW90" };
            System.Collections.Generic.HashSet<float> scoreRates =
                new System.Collections.Generic.HashSet<float>();
            for (int i = 0; i < names.Length; i++)
            {
                string path = "Assets/SO/Weapons/Data/" + names[i] + ".asset";
                Object weapon = AssetDatabase.LoadMainAssetAtPath(path);
                Assert.That(weapon, Is.Not.Null, path);
                SerializedObject data = new SerializedObject(weapon);
                float rate = data.FindProperty("_damage._damageScorePerHealth").floatValue;
                Assert.That(rate, Is.GreaterThan(0f), path);
                scoreRates.Add(rate);
                Assert.That(data.FindProperty("_gameplayRecoil._pattern").arraySize,
                    Is.GreaterThanOrEqualTo(2), path);
                Assert.That(data.FindProperty("_gameplayRecoil._kickSpeed").floatValue,
                    Is.GreaterThan(0f), path);
            }

            Assert.That(scoreRates.Count, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void Kxg12MagazineHoldsSixRounds()
        {
            Object weapon = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Weapons/Data/KXG12.asset");
            Assert.That(weapon, Is.Not.Null);
            SerializedObject data = new SerializedObject(weapon);
            Assert.That(data.FindProperty("_ammo._magazineCapacity").intValue,
                Is.EqualTo(6));
        }

        [Test]
        public void NewShotOnlyKeepsItsOwnRecoverableRecoil()
        {
            GameObject gameObject = new GameObject("连射回正测试");
            gameObject.SetActive(false);
            try
            {
                System.Type type = System.Type.GetType(
                    "WeaponCombatCtrl, Assembly-CSharp");
                Assert.That(type, Is.Not.Null);
                Component controller = gameObject.AddComponent(type);
                Object weapon = AssetDatabase.LoadMainAssetAtPath(
                    "Assets/SO/Weapons/Data/AK.asset");
                Assert.That(weapon, Is.Not.Null);

                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                FieldInfo weaponField = type.GetField("_weaponData", flags);
                FieldInfo targetField = type.GetField("_recoilTarget", flags);
                FieldInfo appliedField = type.GetField("_recoilApplied", flags);
                MethodInfo addShot = type.GetMethod("AddShotRecoil", flags);
                Assert.That(weaponField, Is.Not.Null);
                Assert.That(targetField, Is.Not.Null);
                Assert.That(appliedField, Is.Not.Null);
                Assert.That(addShot, Is.Not.Null);
                weaponField.SetValue(controller, weapon);

                for (int i = 0; i < 100; i++)
                {
                    targetField.SetValue(controller, new Vector2(1000f, 1000f));
                    appliedField.SetValue(controller, new Vector2(400f, 400f));
                    addShot.Invoke(controller, null);

                    Vector2 target = (Vector2)targetField.GetValue(controller);
                    Vector2 applied = (Vector2)appliedField.GetValue(controller);
                    Assert.That(target.magnitude, Is.LessThan(100f),
                        $"第 {i + 1} 发仍带着之前连射的回正量。");
                    Assert.That(applied, Is.EqualTo(Vector2.zero));
                }
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void OnlyPdw90HasNativeInspectAction()
        {
            string[] weaponGuids = AssetDatabase.FindAssets(
                "t:WeaponDefinitionSO",
                new[] { "Assets/SO/Weapons/Data" });
            for (int i = 0; i < weaponGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(weaponGuids[i]);
                Object weapon = AssetDatabase.LoadMainAssetAtPath(path);
                object animation = weapon.GetType().GetProperty("Animation").GetValue(weapon);
                bool canInspect = (bool)animation.GetType().GetProperty("CanInspect")
                    .GetValue(animation);
                bool hasNativeInspect = System.IO.Path.GetFileNameWithoutExtension(path) == "PDW90";
                Assert.That(canInspect, Is.EqualTo(hasNativeInspect), path);
            }
        }

        [Test]
        public void MagazineReloadAllowsFireOnlyAfterAmmoCommit()
        {
            GameObject gameObject = new GameObject("换弹动作测试");
            try
            {
                System.Type controllerType = System.Type.GetType("WeaponActionCtrl, Assembly-CSharp");
                System.Type actionType = System.Type.GetType("WeaponActionType, Assembly-CSharp");
                System.Type cancelType = System.Type.GetType("WeaponActionCancelReason, Assembly-CSharp");
                Assert.That(controllerType, Is.Not.Null);
                Assert.That(actionType, Is.Not.Null);
                Assert.That(cancelType, Is.Not.Null);
                Component controller = gameObject.AddComponent(controllerType);
                Object weapon = AssetDatabase.LoadMainAssetAtPath(
                    "Assets/SO/Weapons/Data/AK.asset");
                Object actions = AssetDatabase.LoadMainAssetAtPath(
                    "Assets/SO/Weapons/Actions/AK.asset");
                controllerType.GetMethod("SetWeaponData").Invoke(
                    controller, new object[] { weapon, actions });
                MethodInfo start = controllerType.GetMethod("TryStartAction");
                object reload = System.Enum.Parse(actionType, "Reload");
                object fire = System.Enum.Parse(actionType, "Fire");
                Assert.That(start.Invoke(controller, new[] { reload, (object)false }), Is.True);
                PropertyInfo canFire = controllerType.GetProperty("CanFireAfterReloadCommit");
                Assert.That(canFire.GetValue(controller), Is.False);

                MethodInfo tick = controllerType.GetMethod(
                    "TickAction", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(tick, Is.Not.Null);
                object reloadAction = actions.GetType().GetProperty("Reload").GetValue(actions);
                float duration = (float)reloadAction.GetType().GetProperty("Duration")
                    .GetValue(reloadAction);
                tick.Invoke(controller, new object[] { duration * 0.6f });
                Assert.That(canFire.GetValue(controller), Is.False);
                tick.Invoke(controller, new object[] { duration * 0.2f });
                Assert.That(canFire.GetValue(controller), Is.True);

                object manual = System.Enum.Parse(cancelType, "Manual");
                MethodInfo cancel = controllerType.GetMethod("CancelCurrentAction");
                Assert.That(cancel.Invoke(controller, new[] { manual, (object)true }), Is.True);
                Assert.That(start.Invoke(controller, new[] { fire, (object)false }), Is.True);
                Assert.That(canFire.GetValue(controller), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void EveryWeaponHasUsableActionSet()
        {
            string[] weaponGuids = AssetDatabase.FindAssets(
                "t:WeaponDefinitionSO",
                new[] { "Assets/SO/Weapons/Data" });
            string[] actionGuids = AssetDatabase.FindAssets(
                "t:WeaponActionSetSO",
                new[] { "Assets/SO/Weapons/Actions" });

            Assert.That(weaponGuids.Length, Is.EqualTo(20));
            Assert.That(actionGuids.Length, Is.EqualTo(weaponGuids.Length));

            for (int i = 0; i < weaponGuids.Length; i++)
            {
                string weaponPath = AssetDatabase.GUIDToAssetPath(weaponGuids[i]);
                Object weapon = AssetDatabase.LoadMainAssetAtPath(weaponPath);
                Assert.That(weapon, Is.Not.Null, weaponPath);
                SerializedObject serializedWeapon = new SerializedObject(weapon);
                Assert.That(
                    serializedWeapon.FindProperty("_actionSetResourceId").stringValue,
                    Is.Not.Empty,
                    weaponPath);

                string fileName = System.IO.Path.GetFileNameWithoutExtension(weaponPath);
                string actionPath = "Assets/SO/Weapons/Actions/" + fileName + ".asset";
                Object actionSet = AssetDatabase.LoadMainAssetAtPath(actionPath);
                Assert.That(actionSet, Is.Not.Null, actionPath);
                SerializedObject serializedActions = new SerializedObject(actionSet);
                Assert.That(serializedActions.FindProperty("_dataVersion").intValue, Is.EqualTo(1));
                Assert.That(
                    serializedActions.FindProperty("_fire._enabled").boolValue,
                    Is.True,
                    actionPath + " 未启用开火动作");

                AssertRequiredMarker(
                    serializedActions,
                    "_fire",
                    0,
                    actionPath);
                AssertReloadMarker(
                    serializedActions,
                    "_reload",
                    actionPath);
                AssertReloadMarker(
                    serializedActions,
                    "_emptyReload",
                    actionPath);
                AssertRequiredMarker(
                    serializedActions,
                    "_perRoundInsert",
                    2,
                    actionPath);
            }
        }

        [Test]
        public void ViperRevolverReloadInsertsSixRoundsDuringOneFullAnimation()
        {
            const string actionPath = "Assets/SO/Weapons/Actions/Viper-357.asset";
            Object actionSet = AssetDatabase.LoadMainAssetAtPath(actionPath);
            Assert.That(actionSet, Is.Not.Null);
            SerializedObject serializedActions = new SerializedObject(actionSet);

            AssertIncrementalCylinderReload(serializedActions, "_reload");
            AssertIncrementalCylinderReload(serializedActions, "_emptyReload");
            Assert.That(
                serializedActions.FindProperty("_perRoundInsert._enabled").boolValue,
                Is.False,
                "左轮应在一段完整动画内逐颗补弹，不能重复播放逐发循环状态。");
        }

        [Test]
        public void ViperRevolverReloadCanSkipUnusedSlotsToCylinderClosing()
        {
            GameObject gameObject = new GameObject("左轮收尾跳转测试");
            try
            {
                System.Type controllerType = System.Type.GetType(
                    "WeaponActionCtrl, Assembly-CSharp");
                System.Type actionType = System.Type.GetType(
                    "WeaponActionType, Assembly-CSharp");
                Assert.That(controllerType, Is.Not.Null);
                Assert.That(actionType, Is.Not.Null);

                Component controller = gameObject.AddComponent(controllerType);
                Object weapon = AssetDatabase.LoadMainAssetAtPath(
                    "Assets/SO/Weapons/Data/Viper-357.asset");
                Object actions = AssetDatabase.LoadMainAssetAtPath(
                    "Assets/SO/Weapons/Actions/Viper-357.asset");
                controllerType.GetMethod("SetWeaponData").Invoke(
                    controller, new object[] { weapon, actions });

                object reload = System.Enum.Parse(actionType, "Reload");
                Assert.That(
                    controllerType.GetMethod("TryStartAction").Invoke(
                        controller,
                        new[] { reload, (object)false }),
                    Is.True);
                Assert.That(
                    controllerType.GetMethod("TrySkipReloadToClosing").Invoke(
                        controller,
                        null),
                    Is.True);

                float progress = (float)controllerType.GetProperty("Progress")
                    .GetValue(controller);
                SerializedObject serializedActions = new SerializedObject(actions);
                SerializedProperty markers = serializedActions.FindProperty(
                    "_reload._markers");
                float lastCommit = markers.GetArrayElementAtIndex(
                    markers.arraySize - 1).FindPropertyRelative("_progress").floatValue;
                Assert.That(progress, Is.EqualTo(lastCommit).Within(0.001f));

                bool[] triggeredMarkers = (bool[])controllerType.GetField(
                    "_triggeredMarkers",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
                Assert.That(triggeredMarkers, Has.All.True);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ImportedCameraActionsHaveFramesAndTimelineCommitPoints()
        {
            Object actions = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Weapons/Actions/ASVal.asset");
            Assert.That(actions, Is.Not.Null);
            SerializedObject serializedActions = new SerializedObject(actions);
            SerializedProperty reload = serializedActions.FindProperty("_reload");
            Assert.That(reload.FindPropertyRelative("_cameraFrames").arraySize,
                Is.GreaterThan(100));
            Assert.That(reload.FindPropertyRelative("_duration").floatValue,
                Is.EqualTo(2.833333f).Within(0.01f));
            Assert.That(reload.FindPropertyRelative("_markers")
                .GetArrayElementAtIndex(0)
                .FindPropertyRelative("_progress").floatValue,
                Is.EqualTo(1.6666667f / 2.833333f).Within(0.001f));
        }

        [Test]
        public void KolibriIsNotSelectableFromWeaponCatalog()
        {
            Object catalog = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Weapons/Catalog/WeaponCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            bool selectable = (bool)catalog.GetType()
                .GetMethod("IsSelectableResourceId")
                .Invoke(catalog, new object[] { "weapon.kolibri.data" });
            Assert.That(selectable, Is.False);
        }

        private static void AssertRequiredMarker(
            SerializedObject actionSet,
            string actionPath,
            int markerType,
            string assetPath)
        {
            SerializedProperty action = actionSet.FindProperty(actionPath);
            if (!action.FindPropertyRelative("_enabled").boolValue)
            {
                return;
            }

            SerializedProperty markers = action.FindPropertyRelative("_markers");
            for (int i = 0; i < markers.arraySize; i++)
            {
                SerializedProperty marker = markers.GetArrayElementAtIndex(i);
                if (marker.FindPropertyRelative("_markerType").enumValueIndex == markerType)
                {
                    return;
                }
            }

            Assert.Fail(assetPath + " 的 " + actionPath + " 缺少类型 " + markerType + " 节点");
        }

        private static void AssertReloadMarker(
            SerializedObject actionSet,
            string actionPath,
            string assetPath)
        {
            SerializedProperty action = actionSet.FindProperty(actionPath);
            if (!action.FindPropertyRelative("_enabled").boolValue)
            {
                return;
            }

            SerializedProperty markers = action.FindPropertyRelative("_markers");
            for (int i = 0; i < markers.arraySize; i++)
            {
                int markerType = markers.GetArrayElementAtIndex(i)
                    .FindPropertyRelative("_markerType").enumValueIndex;
                if (markerType == 1 || markerType == 2)
                {
                    return;
                }
            }

            Assert.Fail(assetPath + " 的" + actionPath + "缺少补弹节点");
        }

        private static void AssertIncrementalCylinderReload(
            SerializedObject actionSet,
            string actionPath)
        {
            SerializedProperty action = actionSet.FindProperty(actionPath);
            Assert.That(action.FindPropertyRelative("_enabled").boolValue, Is.True);
            Assert.That(action.FindPropertyRelative("_duration").floatValue,
                Is.EqualTo(7.333333f).Within(0.01f));

            SerializedProperty markers = action.FindPropertyRelative("_markers");
            Assert.That(markers.arraySize, Is.EqualTo(6));
            float previousProgress = 0f;
            for (int i = 0; i < markers.arraySize; i++)
            {
                SerializedProperty marker = markers.GetArrayElementAtIndex(i);
                Assert.That(
                    marker.FindPropertyRelative("_markerType").enumValueIndex,
                    Is.EqualTo(2));
                float progress = marker.FindPropertyRelative("_progress").floatValue;
                Assert.That(progress, Is.GreaterThan(previousProgress));
                previousProgress = progress;
            }
        }
    }
}
