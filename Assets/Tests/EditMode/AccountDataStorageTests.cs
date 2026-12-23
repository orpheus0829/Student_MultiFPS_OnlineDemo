using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System.Text.RegularExpressions;
using System.Collections;
using System.Collections.Generic;

namespace GunDemo.Tests
{
    public sealed class AccountDataStorageTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(),
                "GunDemoAccountDataTests", Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void IdentityCommandsSaveSnapshotsAndRollBackFailedWrites()
        {
            Type serviceType = GetRuntimeType("AccountDataService");
            FieldInfo storageField = serviceType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            object previousStorage = storageField.GetValue(null);
            string storageDirectory = Path.Combine(_directory, "storage");
            object storage = Activator.CreateInstance(GetRuntimeType("LocalAccountDataStorage"), storageDirectory);
            try
            {
                storageField.SetValue(null, storage);
                object service = Activator.CreateInstance(serviceType,
                    BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new object[] { "test.identity" }, null);
                MethodInfo setNickname = serviceType.GetMethod("SetNickname");
                MethodInfo setModel = serviceType.GetMethod("SetLastModelId");
                MethodInfo setAvatar = serviceType.GetMethod("SetAvatarId");
                Assert.That(serviceType.GetProperty("AvatarId").GetValue(service), Is.Empty);
                Assert.That(setAvatar.Invoke(service, new object[] { " avatar.ellen " }), Is.True);
                MethodInfo setGlove = serviceType.GetMethod("SetGloveSkin");
                Assert.That(serviceType.GetProperty("GloveSkinResourceId").GetValue(service),
                    Is.EqualTo("character.glove.default.data"));
                Assert.That(setGlove.Invoke(service, new object[] { "character.glove.bluewhite.data" }), Is.True);
                object reloaded = Activator.CreateInstance(serviceType,
                    BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new object[] { "test.identity" }, null);
                Assert.That(serviceType.GetProperty("AvatarId").GetValue(reloaded),
                    Is.EqualTo("avatar.ellen"));
                Assert.That(serviceType.GetProperty("GloveSkinResourceId").GetValue(reloaded),
                    Is.EqualTo("character.glove.bluewhite.data"));
                Assert.That(serviceType.GetProperty("Loadout").GetValue(service), Is.Null);
                Assert.That(serviceType.GetProperty("MatchHistory").GetValue(service), Is.Null);
                Assert.That(setNickname.Invoke(service, new object[] { "  测试玩家  " }), Is.True);
                Assert.That(setModel.Invoke(service, new object[] { "character.ellen" }), Is.True);
                Assert.That(serviceType.GetProperty("MatchHistory").GetValue(service), Is.Null,
                    "修改身份不能把尚未迁移的战绩标记成已迁移");
                MethodInfo setBinding = serviceType.GetMethod("SetInputBinding");
                Assert.That(setBinding.Invoke(service, new object[] { "test.catalog", "binding-v1" }), Is.True);
                object preferences = serviceType.GetProperty("Preferences").GetValue(service);
                ((IList)GetField(preferences, "Bindings")).Clear();
                object[] bindingArgs = { "test.catalog", null };
                Assert.That(serviceType.GetMethod("TryGetInputBinding").Invoke(service, bindingArgs), Is.True);
                Assert.That(bindingArgs[1], Is.EqualTo("binding-v1"));

                Type profileType = GetRuntimeType("PlayerLoadoutProfile");
                object profile = profileType.GetMethod("CreateDefault").Invoke(null, null);
                Assert.That(serviceType.GetMethod("SetLoadout").Invoke(service, new[] { profile, (object)true }), Is.True);
                profileType.GetMethod("SetRegularPlan", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(profile, new object[] { 1, "changed.sidearm", "changed.primary" });
                object savedProfile = serviceType.GetProperty("Loadout").GetValue(service);
                Assert.That(JsonUtility.ToJson(savedProfile), Does.Not.Contain("changed.primary"));

                Type recordType = GetRuntimeType("MatchHistoryRecord");
                IList history = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(recordType));
                history.Add(JsonUtility.FromJson("{\"_matchId\":\"test.match\"}", recordType));
                Assert.That(serviceType.GetMethod("SetMatchHistory").Invoke(service, new object[] { history }), Is.True);
                history.Clear();
                IList historySnapshot = (IList)serviceType.GetProperty("MatchHistory").GetValue(service);
                Assert.That(historySnapshot.Count, Is.EqualTo(1));
                historySnapshot.Clear();
                Assert.That(((IList)serviceType.GetProperty("MatchHistory").GetValue(service)).Count, Is.EqualTo(1));
                object snapshot = serviceType.GetProperty("Identity").GetValue(service);
                SetField(snapshot, "Nickname", "外部修改");
                SetField(snapshot, "AvatarId", "avatar.changed");
                Assert.That(serviceType.GetProperty("AvatarId").GetValue(service),
                    Is.EqualTo("avatar.ellen"));
                Assert.That(serviceType.GetProperty("Nickname").GetValue(service), Is.EqualTo("测试玩家"));
                Assert.That(setNickname.Invoke(service, new object[] { " " }), Is.False);

                Directory.Move(storageDirectory, Path.Combine(_directory, "saved"));
                File.WriteAllText(storageDirectory, "阻止创建存储目录");
                LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
                Assert.That(setNickname.Invoke(service, new object[] { "写入失败" }), Is.False);
                LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
                Assert.That(setModel.Invoke(service, new object[] { "character.belle" }), Is.False);
                LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
                Assert.That(setAvatar.Invoke(service, new object[] { "avatar.other" }), Is.False);
                Assert.That(serviceType.GetProperty("AvatarId").GetValue(service),
                    Is.EqualTo("avatar.ellen"));
                LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
                Assert.That(setGlove.Invoke(service, new object[] { "character.glove.default.data" }), Is.False);
                Assert.That(serviceType.GetProperty("GloveSkinResourceId").GetValue(service),
                    Is.EqualTo("character.glove.bluewhite.data"));
                LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
                Assert.That(setBinding.Invoke(service, new object[] { "test.catalog", "failed-write" }), Is.False);
                bindingArgs[1] = null;
                serviceType.GetMethod("TryGetInputBinding").Invoke(service, bindingArgs);
                Assert.That(bindingArgs[1], Is.EqualTo("binding-v1"));
                Assert.That(serviceType.GetProperty("Nickname").GetValue(service), Is.EqualTo("测试玩家"));
                Assert.That(serviceType.GetProperty("LastModelId").GetValue(service), Is.EqualTo("character.ellen"));
            }
            finally
            {
                storageField.SetValue(null, previousStorage);
            }
        }

        [Test]
        public void MatchHistoryUsesAccountAuthorityForIdentity()
        {
            Type account = GetRuntimeType("AccountDataService");
            Type history = GetRuntimeType("MatchHistoryService");
            object original = account.GetProperty("ActiveAccountId").GetValue(null);
            try
            {
                account.GetMethod("SetActiveAccountId").Invoke(null, new object[] { " test.account " });
                Assert.That(history.GetProperty("ActiveAccountId").GetValue(null), Is.EqualTo("test.account"));
                history.GetMethod("SetActiveAccountId").Invoke(null, new object[] { "test.compatibility" });
                Assert.That(account.GetProperty("ActiveAccountId").GetValue(null), Is.EqualTo("test.compatibility"));
            }
            finally
            {
                account.GetMethod("SetActiveAccountId").Invoke(null, new[] { original });
            }
        }

        [Test]
        public void LocalStorageKeepsAccountsSeparateAndPreservesPreviousVersion()
        {
            Type storageType = GetRuntimeType("LocalAccountDataStorage");
            object storage = Activator.CreateInstance(storageType, _directory);
            Assert.That(TryRead(storageType, storage, "offline.local", out string missing), Is.True);
            Assert.That(missing, Is.Null);

            Assert.That(TryWrite(storageType, storage, "offline.local", "first"), Is.True);
            Assert.That(TryWrite(storageType, storage, "friend.local", "other"), Is.True);
            Assert.That(TryWrite(storageType, storage, "offline.local", "second"), Is.True);
            Assert.That(TryRead(storageType, storage, "offline.local", out string current), Is.True);
            Assert.That(current, Is.EqualTo("second"));
            Assert.That(TryRead(storageType, storage, "friend.local", out string other), Is.True);
            Assert.That(other, Is.EqualTo("other"));
            Assert.That(Directory.GetFiles(_directory, "*.bak").Length, Is.EqualTo(1));
        }

        [Test]
        public void AccountDocumentSeparatesIdentityPreferencesAndRangeLayout()
        {
            Type documentType = GetRuntimeType("AccountDataDocument");
            object source = Activator.CreateInstance(documentType);
            SetField(source, "AccountId", "offline.local");
            object identity = GetField(source, "Identity");
            SetField(identity, "Nickname", "测试玩家");
            SetField(identity, "LastModelId", "character.ellen");
            SetField(identity, "AvatarId", "avatar.ellen");
            object preferences = GetField(source, "Preferences");
            SetField(preferences, "Volumes", new[] { 0.5f, 0.3f });
            object range = GetField(source, "ShootingRange");
            SetField(range, "HasSavedLayout", true);

            object loaded = JsonUtility.FromJson(JsonUtility.ToJson(source), documentType);
            object loadedIdentity = GetField(loaded, "Identity");
            Assert.That(GetField(loadedIdentity, "Nickname"), Is.EqualTo("测试玩家"));
            Assert.That(GetField(loadedIdentity, "LastModelId"),
                Is.EqualTo("character.ellen"));
            Assert.That(GetField(loadedIdentity, "AvatarId"), Is.EqualTo("avatar.ellen"));
            object loadedPreferences = GetField(loaded, "Preferences");
            Assert.That(((float[])GetField(loadedPreferences, "Volumes"))[0],
                Is.EqualTo(0.5f));
            Assert.That(GetField(GetField(loaded, "ShootingRange"), "HasSavedLayout"),
                Is.EqualTo(true));
        }

        private static Type GetRuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null);
            return type;
        }

        private static object GetField(object owner, string fieldName)
        {
            return owner.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.Public).GetValue(owner);
        }

        private static void SetField(object owner, string fieldName, object value)
        {
            owner.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.Public).SetValue(owner, value);
        }

        private static bool TryWrite(Type type, object storage, string accountId, string json)
        {
            return (bool)type.GetMethod("TryWrite").Invoke(storage,
                new object[] { accountId, json });
        }

        private static bool TryRead(Type type, object storage, string accountId,
            out string json)
        {
            object[] arguments = { accountId, null };
            bool success = (bool)type.GetMethod("TryRead").Invoke(storage, arguments);
            json = arguments[1] as string;
            return success;
        }
    }
}
