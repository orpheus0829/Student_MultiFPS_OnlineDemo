using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace GunDemo.Tests
{
    public sealed class GameplayChatTests
    {
        private const string LobbyContext = "test.chat.lobby";
        private const string MatchContext = "test.chat.match";

        [TearDown]
        public void CleanUp()
        {
            InvokeChat("Clear", LobbyContext);
            InvokeChat("Clear", MatchContext);
        }

        [Test]
        public void HostRecordsAreSeparatedAndCappedAtFifteen()
        {
            for (int i = 0; i < 17; i++)
                InvokeChat("PublishNotice", LobbyContext, i.ToString());
            InvokeChat("PublishNotice", MatchContext, "match");

            System.Collections.IList lobby = (System.Collections.IList)
                InvokeChat("GetRecords", LobbyContext);
            System.Collections.IList match = (System.Collections.IList)
                InvokeChat("GetRecords", MatchContext);
            Assert.That(lobby.Count, Is.EqualTo(15));
            Assert.That(lobby[0].GetType().GetField("Text").GetValue(lobby[0]), Is.EqualTo("2"));
            Assert.That(match.Count, Is.EqualTo(1));
        }

        [Test]
        public void PlayerHudHasAuthoredChatCanvasAndMappedKeys()
        {
            GameObject hud = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab");
            ScriptableObject catalog = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/SO/Input/InputActionCatalog.asset");
            Assert.That(hud, Is.Not.Null);
            Assert.That(catalog, Is.Not.Null);
            MonoBehaviour chat = Array.Find(hud.GetComponentsInChildren<MonoBehaviour>(true),
                component => component && component.GetType().Name == "GameplayChatUI");
            Assert.That(chat, Is.Not.Null);
            Assert.That(chat.GetComponent<Canvas>(), Is.Not.Null);
            ScrollRect scroll = chat.GetComponentInChildren<ScrollRect>(true);
            Assert.That(scroll, Is.Not.Null);
            Assert.That(scroll.content.anchorMin.y, Is.EqualTo(0f));
            Assert.That(scroll.content.pivot.y, Is.EqualTo(0f));
            Assert.That(scroll.content.GetComponent<VerticalLayoutGroup>().childAlignment,
                Is.EqualTo(TextAnchor.LowerLeft));
            SerializedObject chatData = new SerializedObject(chat);
            Assert.That(chatData.FindProperty("_historyBackground").objectReferenceValue,
                Is.EqualTo(scroll.GetComponent<Image>()));
            Assert.That(chatData.FindProperty("_historyHoldSeconds").floatValue, Is.EqualTo(5f));
            Assert.That(chatData.FindProperty("_historyFadeSeconds").floatValue, Is.EqualTo(1f));
            SerializedProperty actions = new SerializedObject(catalog).FindProperty("_actions");
            bool[] found = new bool[2];
            HashSet<int> mappedActions = new HashSet<int>();
            Type actionType = Type.GetType("GJInputAction, Assembly-CSharp", true);
            for (int i = 0; i < actions.arraySize; i++)
            {
                SerializedProperty action = actions.GetArrayElementAtIndex(i);
                int id = action.FindPropertyRelative("_id").intValue;
                if (id >= 24 && id <= 25) found[id - 24] = true;
                Assert.That(Enum.IsDefined(actionType, id), Is.True);
                Assert.That(mappedActions.Add(id), Is.True, "同一输入动作不能重复登记");
                if (id == 25)
                {
                    string path = action.FindPropertyRelative("_bindings")
                        .GetArrayElementAtIndex(0).FindPropertyRelative("_path").stringValue;
                    Assert.That(path, Is.EqualTo("<Keyboard>/tab"));
                }
            }
            Assert.That(found, Is.All.True);
        }

        [Test]
        public void PostGameButtonCanvasStaysAboveResultCanvas()
        {
            GameObject stage = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Match/PostGame/赛后展示点.prefab");
            Assert.That(stage, Is.Not.Null);
            Transform result = stage.transform.Find("赛后UI/最终结算");
            Assert.That(result, Is.Not.Null);
            Canvas baseCanvas = result.GetComponentInParent<Canvas>(true);
            Canvas buttonCanvas = result.Find("结算按钮层").GetComponent<Canvas>();
            Assert.That(buttonCanvas.sortingOrder, Is.GreaterThan(baseCanvas.sortingOrder));
        }

        private static object InvokeChat(string method, params object[] args)
        {
            Type type = Type.GetType("LocalChatService, Assembly-CSharp");
            Assert.That(type, Is.Not.Null);
            MethodInfo info = type.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            Assert.That(info, Is.Not.Null);
            return info.Invoke(null, args);
        }
    }
}
