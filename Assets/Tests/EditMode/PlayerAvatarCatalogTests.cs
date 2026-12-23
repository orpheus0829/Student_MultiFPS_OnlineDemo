using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class PlayerAvatarCatalogTests
    {
        [Test]
        public void HumanAvatarSelectionDoesNotReplaceAICharacterPortraits()
        {
            ScriptableObject catalog = ScriptableObject.CreateInstance(RuntimeType("PlayerAvatarCatalogSO"));
            ScriptableObject portraits = ScriptableObject.CreateInstance(RuntimeType("MatchReplayPortraitCatalogSO"));
            try
            {
                object portraitEntry = Activator.CreateInstance(RuntimeType("MatchReplayPortraitEntry"));
                SetField(portraitEntry, "_modelId", "character.anbi");
                SetField(portraitEntry, "_portraitResourceId", "portrait.character.anbi");
                SetEntries(portraits, portraitEntry);
                object avatar = Activator.CreateInstance(RuntimeType("PlayerAvatarEntry"));
                SetField(avatar, "_avatarId", "avatar.custom");
                SetField(avatar, "_displayName", "自定义头像");
                SetField(avatar, "_spriteResourceId", "portrait.custom");
                SetEntries(catalog, avatar);
                SetField(catalog, "_characterPortraits", portraits);
                MethodInfo resolve = catalog.GetType().GetMethod("FindResourceId");

                Assert.That(resolve.Invoke(catalog, new object[] { "avatar.custom", "character.anbi", false }),
                    Is.EqualTo("portrait.custom"));
                Assert.That(resolve.Invoke(catalog, new object[] { "avatar.custom", "character.anbi", true }),
                    Is.EqualTo("portrait.character.anbi"));
                Assert.That(resolve.Invoke(catalog, new object[] { "avatar.removed", "character.anbi", false }),
                    Is.EqualTo("portrait.character.anbi"));
                Assert.That(resolve.Invoke(catalog, new object[] { string.Empty, "character.anbi", false }),
                    Is.EqualTo("portrait.character.anbi"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(portraits);
            }
        }

        private static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null);
            return type;
        }

        private static void SetField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(target, value);
        }

        private static void SetEntries(object catalog, object entry)
        {
            Array entries = Array.CreateInstance(entry.GetType(), 1);
            entries.SetValue(entry, 0);
            SetField(catalog, "_entries", entries);
        }
    }
}
