using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class InputActionCatalogTests
    {
        [TestCase("BattleField1", 0)]
        [TestCase("BattleField2", 39)]
        [TestCase("BattleField3", 13)]
        [TestCase("BattleField4", 92)]
        [TestCase("BattleField5", 2)]
        public void PlayableMapInteractionsUseUnifiedAction(string sceneName, int expectedCount)
        {
            Type interactableType = Type.GetType("WorldInteractable, Assembly-CSharp", true);
            Type actionType = Type.GetType("GJInputAction, Assembly-CSharp", true);
            object interact = Enum.Parse(actionType, "Interact");
            PropertyInfo inputAction = interactableType.GetProperty("InputAction");
            var scene = EditorSceneManager.OpenPreviewScene($"Assets/A_Scenes/{sceneName}.unity");
            try
            {
                int count = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Component component in root.GetComponentsInChildren(interactableType, true))
                    {
                        count++;
                        Assert.That(inputAction.GetValue(component), Is.EqualTo(interact),
                            $"{sceneName}/{AnimationUtility.CalculateTransformPath(component.transform, null)}");
                    }
                }
                Assert.That(count, Is.EqualTo(expectedCount), sceneName);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
        [Test]
        public void SerializedCatalogUsesFAndContainsOnlyRegisteredActions()
        {
            Type catalogType = Type.GetType("InputActionCatalogSO, Assembly-CSharp", true);
            UnityEngine.Object catalog = AssetDatabase.LoadAssetAtPath(
                "Assets/SO/Input/InputActionCatalog.asset", catalogType);
            Assert.That(catalog, Is.Not.Null);
            object actionType = Type.GetType("GJInputAction, Assembly-CSharp", true);
            object interact = Enum.Parse((Type)actionType, "Interact");
            object interaction = catalogType.GetMethod("Find").Invoke(catalog, new[] { interact });
            object bindings = interaction.GetType().GetProperty("Bindings").GetValue(interaction);
            object binding = ((IList)bindings)[0];
            Assert.That(binding.GetType().GetProperty("Path").GetValue(binding),
                Is.EqualTo("<Keyboard>/f"));
            object errors = catalogType.GetMethod("GetValidationErrors").Invoke(catalog, null);
            Assert.That(((ICollection)errors).Count, Is.Zero);
        }

        [Test]
        public void InputBindingLabelsAreLocalizedInEditorAndSettings()
        {
            Type actionType = Type.GetType("GJInputAction, Assembly-CSharp", true);
            Type editorType = Type.GetType("InputBindingEditorWindow, Assembly-CSharp-Editor", true);
            Type settingsType = Type.GetType("PauseSettingsMenuUI, Assembly-CSharp", true);
            MethodInfo editorName = editorType.GetMethod("GetActionName",
                BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo settingsName = settingsType.GetMethod("ActionName",
                BindingFlags.NonPublic | BindingFlags.Static, null,
                new[] { actionType }, null);
            foreach (object action in Enum.GetValues(actionType))
            {
                string internalName = action.ToString();
                string editorLabel = (string)editorName.Invoke(null, new[] { action });
                Assert.That(editorLabel, Is.Not.EqualTo(internalName), internalName);
                Assert.That(System.Text.RegularExpressions.Regex.IsMatch(editorLabel, "[A-Za-z]"),
                    Is.False, internalName);
                string settingsLabel = (string)settingsName.Invoke(null, new[] { action });
                Assert.That(settingsLabel, Is.Not.EqualTo(internalName), internalName);
                Assert.That(System.Text.RegularExpressions.Regex.IsMatch(settingsLabel, "[A-Za-z]"),
                    Is.False, internalName);
            }
        }

        [Test]
        public void InteractionUsesFAndHasNoSeparatePickupOrChatChannelAction()
        {
            Type actionType = Type.GetType("GJInputAction, Assembly-CSharp", true);
            Type catalogType = Type.GetType("InputActionCatalogSO, Assembly-CSharp", true);
            UnityEngine.Object catalog = ScriptableObject.CreateInstance(catalogType);
            try
            {
                catalogType.GetMethod("ResetToDefaults").Invoke(catalog, null);
                object interact = Enum.Parse(actionType, "Interact");
                object interaction = catalogType.GetMethod("Find").Invoke(catalog, new[] { interact });
                Assert.That(interaction, Is.Not.Null);
                object bindings = interaction.GetType().GetProperty("Bindings").GetValue(interaction);
                Assert.That(((ICollection)bindings).Count, Is.EqualTo(1));
                object binding = ((IList)bindings)[0];
                Assert.That(binding.GetType().GetProperty("Path").GetValue(binding),
                    Is.EqualTo("<Keyboard>/f"));
                Assert.That(Enum.IsDefined(actionType, 17), Is.False);
                Assert.That(Enum.IsDefined(actionType, 25), Is.False);
                object errors = catalogType.GetMethod("GetValidationErrors").Invoke(catalog, null);
                Assert.That(((ICollection)errors).Count, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
            }
        }
    }
}
