using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class AccountAccessoryDataTests
    {
        private string _directory;
        private string _storageDirectory;
        private Type _serviceType;
        private FieldInfo _storageField;
        private object _previousStorage;
        private object _storage;
        private readonly List<ScriptableObject> _temporaryMountSettings = new List<ScriptableObject>();

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoAccountAccessoryTests", Guid.NewGuid().ToString("N"));
            _storageDirectory = Path.Combine(_directory, "storage");
            _serviceType = FindType("AccountDataService");
            _storageField = _serviceType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            _previousStorage = _storageField.GetValue(null);
            _storage = Activator.CreateInstance(FindType("LocalAccountDataStorage"), _storageDirectory);
            _storageField.SetValue(null, _storage);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (ScriptableObject settings in _temporaryMountSettings)
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
            _temporaryMountSettings.Clear();
            if (_storageField != null)
            {
                _storageField.SetValue(null, _previousStorage);
            }
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Test]
        public void MultipleBindings_PersistAcrossReloadAndStayIsolatedBetweenAccounts()
        {
            object first = CreateService("accessory.first");
            IList bindings = CreateBindings(
                CreateBinding(" chest ", "hand-slot"),
                CreateBinding("shoulder", "shoulder-slot"),
                CreateBinding("weapon", null));

            Assert.That(SetBindings(first, bindings), Is.True);
            Assert.That(Read<int>(first, "AccessoryRevision"), Is.EqualTo(1));
            object reloaded = CreateService("accessory.first");
            IList saved = GetBindings(reloaded);
            Assert.That(saved.Count, Is.EqualTo(3));
            Assert.That(Field(saved[0], "BindingId"), Is.EqualTo("chest"));
            Assert.That(Field(saved[0], "MountId"), Is.EqualTo("hand-slot"));
            Assert.That(Field(saved[1], "MountId"), Is.EqualTo("shoulder-slot"));
            Assert.That(Field(saved[2], "MountId"), Is.Null.Or.Empty);

            object second = CreateService("accessory.second");
            Assert.That(GetBindings(second).Count, Is.Zero);
            Assert.That(SetBindings(second, CreateBindings(CreateBinding("other", "weapon-slot"))), Is.True);
            Assert.That(GetBindings(CreateService("accessory.first")).Count, Is.EqualTo(3));
            Assert.That(GetBindings(CreateService("accessory.second")).Count, Is.EqualTo(1));
            Assert.That(Read<int>(first, "AccessoryRevision"), Is.EqualTo(1));
        }

        [Test]
        public void SubmittedAndReturnedSnapshots_CannotMutateEquippedSelections()
        {
            object service = CreateService("accessory.snapshot");
            object entry = CreateBinding("body", "hand-slot");
            IList bindings = CreateBindings(entry, CreateBinding("default", null));
            Assert.That(SetBindings(service, bindings), Is.True);

            SetField(entry, "DefinitionResourceId", "changed.external");
            SetField(entry, "MountId", "changed-input");
            bindings.Clear();
            IList snapshot = GetBindings(service);
            Assert.That(snapshot.Count, Is.EqualTo(2));
            Assert.That(Field(snapshot[0], "DefinitionResourceId"), Is.EqualTo("character.accessory.medallion.data"));
            Assert.That(Field(snapshot[0], "MountId"), Is.EqualTo("hand-slot"));
            SetField(snapshot[0], "MountId", "changed-snapshot");
            SetField(snapshot[0], "BindingId", "changed.snapshot");
            snapshot.Clear();

            IList current = GetBindings(service);
            Assert.That(current.Count, Is.EqualTo(2));
            Assert.That(Field(current[0], "BindingId"), Is.EqualTo("body"));
            Assert.That(Field(current[0], "MountId"), Is.EqualTo("hand-slot"));
            Assert.That(Invoke(service, "SetNickname", "挂件测试"), Is.True);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(1));
            Assert.That(Field(GetBindings(service)[1], "MountId"), Is.Null);
            Assert.That(Field(GetBindings(CreateService("accessory.snapshot"))[1], "MountId"), Is.Null.Or.Empty);
        }

        [Test]
        public void FailedWrite_RetainsPreviousBindingsRevisionAndSavedDocument()
        {
            object service = CreateService("accessory.rollback");
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("saved", "hand-slot"))), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string previousJson = File.ReadAllText(file);
            string preservedDirectory = Path.Combine(_directory, "preserved");
            Directory.Move(_storageDirectory, preservedDirectory);
            File.WriteAllText(_storageDirectory, "阻止创建目录");

            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
            bool success = SetBindings(service, CreateBindings(CreateBinding("failed", "weapon-slot")));

            Assert.That(success, Is.False);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(1));
            Assert.That(Field(GetBindings(service)[0], "BindingId"), Is.EqualTo("saved"));
            Assert.That(File.ReadAllText(Path.Combine(preservedDirectory, Path.GetFileName(file))), Is.EqualTo(previousJson));
        }

        [Test]
        public void OldVersionOneDocumentWithoutAccessories_LoadsAndPreservesExistingData()
        {
            string json = "{\"Version\":1,\"AccountId\":\"accessory.legacy\",\"Identity\":{\"Nickname\":\"旧账户\",\"LastModelId\":\"character.ellen\"}}";
            Assert.That(Invoke(_storage, "TryWrite", "accessory.legacy", json), Is.True);

            object service = CreateService("accessory.legacy");

            Assert.That(Read<bool>(service, "CanSave"), Is.True);
            Assert.That(GetBindings(service).Count, Is.Zero);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.Zero);
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("new", null))), Is.True);
            object reloaded = CreateService("accessory.legacy");
            Assert.That(Read<string>(reloaded, "Nickname"), Is.EqualTo("旧账户"));
            Assert.That(Read<string>(reloaded, "LastModelId"), Is.EqualTo("character.ellen"));
            Assert.That(Field(GetBindings(reloaded)[0], "MountId"), Is.Null.Or.Empty);
        }

        [Test]
        public void LegacyMixedEquipmentMigratesOnlyWeaponCordSelectionsAndKeepsExplicitEmptyHosts()
        {
            string weapon = "{\"BindingId\":\"cord\",\"DefinitionResourceId\":\"character.accessory.c4_pocket.data\",\"Target\":2,\"MountId\":\"7bd8d23dfe124da29fc826f4a9b5fa96\"}";
            string character = "{\"BindingId\":\"body\",\"DefinitionResourceId\":\"character.accessory.guitar.data\",\"Target\":1,\"MountId\":\"b9729e531ab94960928f7414184b929d\"}";
            string wear = "{\"BindingId\":\"wear\",\"DefinitionResourceId\":\"character.accessory.medallion.data\",\"Target\":2,\"MountId\":\"1aa0e15ef3454f8e915edb837e4f6470\"}";
            string equipment = "{\"Bindings\":[" + character + "," + wear + "," + weapon + "],\"Hosts\":[" +
                "{\"Target\":1,\"HostId\":\"character.anbi\",\"Bindings\":[" + character + "]}," +
                "{\"Target\":2,\"HostId\":\"ak\",\"Bindings\":[" + wear + "," + weapon + "]}," +
                "{\"Target\":2,\"HostId\":\"m1911\",\"Bindings\":[]}]}";
            string document = "{\"Version\":1,\"AccountId\":\"accessory.migrate\",\"Identity\":{\"Nickname\":\"旧账户\",\"LastModelId\":\"character.ellen\"},\"Accessories\":" + equipment + "}";
            Assert.That(Invoke(_storage, "TryWrite", "accessory.migrate", document), Is.True);

            object service = CreateService("accessory.migrate");

            Assert.That(Read<bool>(service, "CanSave"), Is.True);
            Assert.That(GetBindings(service).Count, Is.EqualTo(1));
            Assert.That(Field(GetBindings(service)[0], "BindingId"), Is.EqualTo("cord"));
            Assert.That(GetHosts(service).Count, Is.EqualTo(2));
            Assert.That(GetEffectiveBindings(service, "ak").Count, Is.EqualTo(1));
            Assert.That(GetEffectiveBindings(service, "m1911"), Is.Empty);
            string snapshot = JsonUtility.ToJson(Read<object>(service, "Accessories"));
            Assert.That(snapshot, Does.Not.Contain("\"Target\""));
            Assert.That(snapshot, Does.Not.Contain("character.anbi"));
            Assert.That(snapshot, Does.Not.Contain("1aa0e15ef3454f8e915edb837e4f6470"));
            Assert.That(Field(Read<object>(service, "Accessories"), "Version"), Is.EqualTo(2));
            Assert.That(Invoke(service, "SetNickname", "迁移保存"), Is.True);
            object reloaded = CreateService("accessory.migrate");
            Assert.That(JsonUtility.ToJson(Read<object>(reloaded, "Accessories")), Is.EqualTo(snapshot));
            Assert.That(Read<string>(reloaded, "Nickname"), Is.EqualTo("迁移保存"));
            Assert.That(Read<string>(reloaded, "LastModelId"), Is.EqualTo("character.ellen"));
        }

        [TestCase(0)]
        [TestCase(3)]
        public void ExplicitUnknownNestedAccessoryVersionCannotLoadOrOverwriteAnAccount(int version)
        {
            const string accountId = "accessory.invalid-nested-version";
            string document = "{\"Version\":1,\"AccountId\":\"" + accountId + "\",\"Identity\":{\"Nickname\":\"保留旧昵称\"},\"Accessories\":{\"Version\":" + version + ",\"Bindings\":[],\"Hosts\":[]}}";
            Assert.That(Invoke(_storage, "TryWrite", accountId, document), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            LogAssert.Expect(LogType.Error, "账户数据未能安全加载，本次禁止覆盖存档：" + accountId);

            object service = CreateService(accountId);

            Assert.That(Read<bool>(service, "CanSave"), Is.False);
            Assert.That(Invoke(service, "SetNickname", "覆盖测试"), Is.False);
            Assert.That(Invoke(service, "SaveChanged"), Is.False);
            Assert.That(File.ReadAllText(file), Is.EqualTo(document));
        }

        [TestCase(3, false, false)]
        [TestCase(17, false, false)]
        [TestCase(2, true, false)]
        [TestCase(3, false, true)]
        [TestCase(17, false, true)]
        [TestCase(2, true, true)]
        public void CorruptLegacyBindingCannotBeSilentlyRemovedAndPermitAccountOverwrite(int target, bool nullBinding, bool hostBinding)
        {
            const string accountId = "accessory.corrupt-legacy";
            string binding = nullBinding ? "null" : "{\"BindingId\":\"invalid\",\"DefinitionResourceId\":\"character.accessory.c4_pocket.data\",\"Target\":" + target + "}";
            string equipment = hostBinding
                ? "{\"Bindings\":[],\"Hosts\":[{\"Target\":2,\"HostId\":\"ak\",\"Bindings\":[" + binding + "]}]}"
                : "{\"Bindings\":[" + binding + "],\"Hosts\":[]}";
            string document = "{\"Version\":1,\"AccountId\":\"" + accountId + "\",\"Identity\":{\"Nickname\":\"保留旧昵称\"},\"Accessories\":" + equipment + "}";
            Assert.That(Invoke(_storage, "TryWrite", accountId, document), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            LogAssert.Expect(LogType.Error, "账户数据未能安全加载，本次禁止覆盖存档：" + accountId);

            object service = CreateService(accountId);

            Assert.That(Read<bool>(service, "CanSave"), Is.False);
            Assert.That(Invoke(service, "SetNickname", "覆盖测试"), Is.False);
            Assert.That(Invoke(service, "ClearAccessories"), Is.False);
            Assert.That(File.ReadAllText(file), Is.EqualTo(document));
        }

        [TestCase(0)]
        [TestCase(3)]
        [TestCase(999)]
        public void UnknownAccessoryFormatCannotBeReadAsCurrentWeaponEquipment(int version)
        {
            object[] arguments = { "{\"Version\":" + version + ",\"Bindings\":[],\"Hosts\":[]}", null };
            Assert.That(FindType("AccountAccessoryData").GetMethod("TryReadJson").Invoke(null, arguments), Is.False);
            Assert.That(arguments[1], Is.Null);
        }

        [TestCase("null-list")]
        [TestCase("null-binding")]
        [TestCase("empty-id")]
        [TestCase("duplicate-id")]
        [TestCase("empty-resource")]
        public void InvalidBindings_AreRejectedWithoutChangingAccountOrDisk(string invalid)
        {
            object service = CreateService("accessory.invalid");
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("saved", null))), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string previousJson = File.ReadAllText(file);
            object binding = CreateBinding("candidate", "hand-slot");
            IList bindings = CreateBindings(binding);
            switch (invalid)
            {
                case "null-list": bindings = null; break;
                case "null-binding": bindings.Add(null); break;
                case "empty-id": SetField(binding, "BindingId", " "); break;
                case "duplicate-id": bindings.Add(CreateBinding(" candidate ", null)); break;
                case "empty-resource": SetField(binding, "DefinitionResourceId", " "); break;
            }

            Assert.That(SetBindings(service, bindings), Is.False);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(1));
            Assert.That(Field(GetBindings(service)[0], "BindingId"), Is.EqualTo("saved"));
            Assert.That(File.ReadAllText(file), Is.EqualTo(previousJson));
        }

        [Test]
        public void EmptyBindings_RemoveAllEquipmentAndPersistTheRemoval()
        {
            object service = CreateService("accessory.clear");
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("saved", "hand-slot"))), Is.True);

            Assert.That(SetBindings(service, CreateBindings()), Is.True);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(2));
            Assert.That(GetBindings(CreateService("accessory.clear")).Count, Is.Zero);
        }

        [Test]
        public void MountId_IsNormalizedPersistedAndClonedWithoutAnyPositionData()
        {
            object service = CreateService("accessory.slot");
            object binding = CreateBinding("body", null);
            SetField(binding, "MountId", "  fixed-slot  ");

            Assert.That(SetBindings(service, CreateBindings(binding)), Is.True);

            SetField(binding, "MountId", "changed-input");
            IList saved = GetBindings(CreateService("accessory.slot"));
            Assert.That(Field(saved[0], "MountId"), Is.EqualTo("fixed-slot"));
            Assert.That(JsonUtility.ToJson(saved[0]), Does.Not.Contain("\"Mount\""));
            SetField(saved[0], "MountId", "changed-output");
            Assert.That(Field(GetBindings(service)[0], "MountId"), Is.EqualTo("fixed-slot"));
        }

        [Test]
        public void HostSelectionsAndExplicitEmptyOverridesPersistWhileUnconfiguredHostsKeepLegacyEquipment()
        {
            object service = CreateService("accessory.hosts");
            Assert.That(SetBindings(service, CreateBindings(
                CreateBinding("legacy-weapon", "weapon-slot"))), Is.True);
            Assert.That(SetHostBindings(service, " as-val ",
                CreateBinding("anbi-guitar", "hand-slot")), Is.True);
            Assert.That(SetHostBindings(service, "g3"), Is.True);
            Assert.That(SetHostBindings(service, "ak",
                CreateBinding("ak-headset", "weapon-slot")), Is.True);
            Assert.That(SetHostBindings(service, "pdw90"), Is.True);

            object reloaded = CreateService("accessory.hosts");

            Assert.That(GetEffectiveBindings(reloaded, "as-val").Count, Is.EqualTo(1));
            Assert.That(Field(GetEffectiveBindings(reloaded, "as-val")[0], "BindingId"), Is.EqualTo("anbi-guitar"));
            Assert.That(GetEffectiveBindings(reloaded, "g3").Count, Is.Zero);
            Assert.That(Field(GetEffectiveBindings(reloaded, "svd")[0], "BindingId"), Is.EqualTo("legacy-weapon"));
            Assert.That(Field(GetEffectiveBindings(reloaded, "ak")[0], "BindingId"), Is.EqualTo("ak-headset"));
            Assert.That(GetEffectiveBindings(reloaded, "pdw90").Count, Is.Zero);
            Assert.That(Field(GetEffectiveBindings(reloaded, "mp5")[0], "BindingId"), Is.EqualTo("legacy-weapon"));
            Assert.That(GetHosts(reloaded).Count, Is.EqualTo(4));
            Assert.That(GetHosts(CreateService("accessory.unrelated")).Count, Is.Zero);
            Assert.That(JsonUtility.ToJson(Read<object>(reloaded, "Accessories")), Does.Not.Contain("_position"));
        }

        [Test]
        public void ChangingLegacyEquipmentPreservesHostOverridesAndResettingAHostRestoresInheritance()
        {
            object service = CreateService("accessory.inheritance");
            Assert.That(SetHostBindings(service, "as-val"), Is.True);
            Assert.That(SetHostBindings(service, "ak", CreateBinding("ak", "gun-slot")), Is.True);

            Assert.That(SetBindings(service, CreateBindings(CreateBinding("shared", "weapon-slot"))), Is.True);

            Assert.That(GetEffectiveBindings(service, "as-val").Count, Is.Zero);
            Assert.That(GetEffectiveBindings(service, "ak").Count, Is.EqualTo(1));
            Assert.That(GetHosts(service).Count, Is.EqualTo(2));
            Assert.That(Invoke(service, "ResetAccessoryHostBindings", "as-val"), Is.True);
            Assert.That(Field(GetEffectiveBindings(service, "as-val")[0], "BindingId"), Is.EqualTo("shared"));
            Assert.That(GetHosts(CreateService("accessory.inheritance")).Count, Is.EqualTo(1));
        }

        [Test]
        public void HostSelectionInputsSnapshotsAndEffectiveQueriesCannotMutateSavedEquipment()
        {
            object service = CreateService("accessory.host-snapshots");
            object binding = CreateBinding("saved", "body-slot");
            IList inputs = CreateBindings(binding);
            Assert.That(Invoke(service, "SetAccessoryHostBindings", "as-val", inputs), Is.True);
            SetField(binding, "DefinitionResourceId", "changed.input");
            inputs.Clear();
            object snapshot = Read<object>(service, "Accessories");
            IList effective = (IList)Invoke(snapshot, "GetEffectiveBindings", "as-val");
            SetField(effective[0], "MountId", "changed.query");
            effective.Clear();
            IList hosts = (IList)Field(snapshot, "Hosts");
            SetField(((IList)Field(hosts[0], "Bindings"))[0], "DefinitionResourceId", "changed.snapshot");
            hosts.Clear();

            IList current = GetEffectiveBindings(service, "as-val");

            Assert.That(current.Count, Is.EqualTo(1));
            Assert.That(Field(current[0], "DefinitionResourceId"), Is.EqualTo("character.accessory.medallion.data"));
            Assert.That(Field(current[0], "MountId"), Is.EqualTo("body-slot"));
            Assert.That(GetHosts(CreateService("accessory.host-snapshots")).Count, Is.EqualTo(1));
        }

        [TestCase("empty-host")]
        [TestCase("null-list")]
        [TestCase("null-binding")]
        [TestCase("duplicate-binding")]
        public void InvalidHostEquipmentCannotChangeAccountRevisionOrDocument(string invalid)
        {
            object service = CreateService("accessory.invalid-host");
            Assert.That(SetHostBindings(service, "ak", CreateBinding("saved", "slot")), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string expected = File.ReadAllText(file);
            string hostId = "as-val";
            IList bindings = CreateBindings(CreateBinding("candidate", "slot"));
            switch (invalid)
            {
                case "empty-host": hostId = "  "; break;
                case "null-list": bindings = null; break;
                case "null-binding": bindings.Add(null); break;
                case "duplicate-binding": bindings.Add(CreateBinding("candidate", "other-slot")); break;
            }

            Assert.That(Invoke(service, "SetAccessoryHostBindings", hostId, bindings), Is.False);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(1));
            Assert.That(GetHosts(service).Count, Is.EqualTo(1));
            Assert.That(File.ReadAllText(file), Is.EqualTo(expected));
        }

        [Test]
        public void DuplicateNormalizedWeaponHostsAreRejected()
        {
            object data = Activator.CreateInstance(FindType("AccountAccessoryData"));
            IList hosts = (IList)Field(data, "Hosts");
            hosts.Add(CreateHost("ak"));
            hosts.Add(CreateHost("m1911"));
            Assert.That(TryCreateEquipment(data), Is.True);
            hosts.Add(CreateHost(" ak "));
            Assert.That(TryCreateEquipment(data), Is.False);
        }

        [Test]
        public void ClearingAccessoriesRemovesGenericAndAllHostOverridesWithoutChangingOtherAccountData()
        {
            object service = CreateService("accessory.clear-partition");
            Assert.That(Invoke(service, "SetNickname", "保留昵称"), Is.True);
            Assert.That(Invoke(service, "SetLastModelId", "character.anbi"), Is.True);
            object loadout = FindType("PlayerLoadoutProfile").GetMethod("CreateDefault").Invoke(null, null);
            Assert.That(Invoke(service, "SetLoadout", loadout, true), Is.True);
            string expectedLoadout = JsonUtility.ToJson(Read<object>(service, "Loadout"));
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("legacy", "slot"))), Is.True);
            Assert.That(SetHostBindings(service, "as-val", CreateBinding("anbi", "slot")), Is.True);
            Assert.That(SetHostBindings(service, "ak"), Is.True);
            object other = CreateService("accessory.other");
            Assert.That(SetHostBindings(other, "ak", CreateBinding("other", "slot")), Is.True);
            int revision = Read<int>(service, "AccessoryRevision");

            Assert.That(Invoke(service, "ClearAccessories"), Is.True);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(revision + 1));
            object reloaded = CreateService("accessory.clear-partition");
            Assert.That(GetBindings(reloaded).Count, Is.Zero);
            Assert.That(GetHosts(reloaded).Count, Is.Zero);
            Assert.That(Read<string>(reloaded, "Nickname"), Is.EqualTo("保留昵称"));
            Assert.That(Read<string>(reloaded, "LastModelId"), Is.EqualTo("character.anbi"));
            Assert.That(JsonUtility.ToJson(Read<object>(reloaded, "Loadout")), Is.EqualTo(expectedLoadout));
            Assert.That(GetHosts(CreateService("accessory.other")).Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailedHostSaveOrClearLeavesAllEquipmentAndRevisionUntouched(bool clear)
        {
            object service = CreateService("accessory.host-rollback");
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("legacy", "slot"))), Is.True);
            Assert.That(SetHostBindings(service, "as-val", CreateBinding("saved", "slot")), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string previousJson = File.ReadAllText(file);
            string preservedDirectory = Path.Combine(_directory, "preserved");
            Directory.Move(_storageDirectory, preservedDirectory);
            File.WriteAllText(_storageDirectory, "阻止创建目录");
            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));

            bool result = clear ? (bool)Invoke(service, "ClearAccessories") : SetHostBindings(service, "as-val");
            Assert.That(result, Is.False);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(2));
            Assert.That(Field(GetEffectiveBindings(service, "as-val")[0], "BindingId"), Is.EqualTo("saved"));
            Assert.That(Field(GetBindings(service)[0], "BindingId"), Is.EqualTo("legacy"));
            Assert.That(File.ReadAllText(Path.Combine(preservedDirectory, Path.GetFileName(file))), Is.EqualTo(previousJson));
        }

        [Test]
        public void WhitespaceMountId_IsRejectedWithoutChangingEquipment()
        {
            object service = CreateService("accessory.whitespace-slot");
            object binding = CreateBinding("body", null);
            SetField(binding, "MountId", "   ");

            Assert.That(SetBindings(service, CreateBindings(binding)), Is.False);

            Assert.That(GetBindings(service).Count, Is.Zero);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.Zero);
        }

        [Test]
        public void CharmDraftKeepsAccountUntouchedAndRestoringSelectionsClearsDirtyState()
        {
            object service = CreateService("charm.draft-revert");
            ScriptableObject mounts = CreateCharmMountSettings(out string first, out string second);
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("first", null),
                CreateBinding("second", second))), Is.True);
            Assert.That(SetHostBindings(service, "m1911"), Is.True);
            object session = CreateCharmSession(service, mounts);
            Assert.That(Read<string>(session, "AccountId"), Is.EqualTo("charm.draft-revert"));
            Assert.That(Invoke(session, "GetEquippedResourceId", "ak", first),
                Is.EqualTo("character.accessory.medallion.data"));
            Assert.That(Invoke(session, "GetEquippedResourceId", "m1911", first), Is.Empty);

            Assert.That(Invoke(session, "Equip", "ak", null, "character.accessory.c4_pocket.data"), Is.True);
            Assert.That(Read<bool>(session, "IsDirty"), Is.True);
            IList draft = (IList)Invoke(session, "GetBindings", "ak");
            Assert.That(Field(draft[1], "BindingId"), Is.EqualTo("first"));
            SetField(draft[1], "DefinitionResourceId", "external.mutation");
            draft.Clear();
            Assert.That(Invoke(session, "GetEquippedResourceId", "ak", first),
                Is.EqualTo("character.accessory.c4_pocket.data"));
            Assert.That(Field(GetEffectiveBindings(service, "ak")[0], "DefinitionResourceId"),
                Is.EqualTo("character.accessory.medallion.data"));
            Assert.That(Invoke(session, "Equip", "ak", first, ""), Is.True);
            Assert.That(Invoke(session, "Equip", "ak", first, "character.accessory.medallion.data"), Is.True);
            Assert.That(Read<bool>(session, "IsDirty"), Is.False);
            Assert.That(Invoke(session, "Equip", "ak", "missing-slot", "character.accessory.c4_pocket.data"), Is.False);
            Assert.That(Invoke(session, "Equip", "character.anbi", first, "character.accessory.c4_pocket.data"), Is.False);
            int revision = Read<int>(service, "AccessoryRevision");
            Assert.That(Invoke(session, "TrySave"), Is.True);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(revision));
            Assert.That(GetHosts(service).Count, Is.EqualTo(1));
        }

        [Test]
        public void CharmDraftCommitsMultipleHostsOnceAndMergesOtherCurrentAccountChanges()
        {
            object service = CreateService("charm.draft-merge");
            ScriptableObject mounts = CreateCharmMountSettings(out string first, out string second);
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("legacy", null))), Is.True);
            Assert.That(SetHostBindings(service, "m1911"), Is.True);
            object session = CreateCharmSession(service, mounts);
            Assert.That(Invoke(session, "Equip", "ak", first, ""), Is.True);
            Assert.That(Invoke(session, "Equip", "m1911", first, "character.accessory.c4_pocket.data"), Is.True);
            Assert.That(SetHostBindings(service, "mp5", CreateBinding("concurrent", second)), Is.True);
            Assert.That(Invoke(service, "SetNickname", "保留昵称"), Is.True);
            int revision = Read<int>(service, "AccessoryRevision");

            Assert.That(Invoke(session, "TrySave"), Is.True);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(revision + 1));
            Assert.That(Read<bool>(session, "IsDirty"), Is.False);
            object loaded = CreateService("charm.draft-merge");
            Assert.That(GetEffectiveBindings(loaded, "ak"), Is.Empty);
            Assert.That(Field(GetEffectiveBindings(loaded, "m1911")[0], "DefinitionResourceId"),
                Is.EqualTo("character.accessory.c4_pocket.data"));
            Assert.That(Field(GetEffectiveBindings(loaded, "mp5")[0], "BindingId"), Is.EqualTo("concurrent"));
            Assert.That(GetEffectiveBindings(loaded, "g3").Count, Is.EqualTo(1));
            Assert.That(GetBindings(loaded).Count, Is.EqualTo(1));
            Assert.That(Read<string>(loaded, "Nickname"), Is.EqualTo("保留昵称"));
            Assert.That(Invoke(session, "Equip", "m1911", first, "character.accessory.c4_pocket.data"), Is.True);
            Assert.That(Read<bool>(session, "IsDirty"), Is.False);
        }

        [Test]
        public void CharmDraftRejectsSameHostConflictsWithoutPartiallySavingAndRevertReadsLatest()
        {
            object service = CreateService("charm.draft-conflict");
            ScriptableObject mounts = CreateCharmMountSettings(out string first, out string second);
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("legacy", null))), Is.True);
            object session = CreateCharmSession(service, mounts);
            Assert.That(Invoke(session, "Equip", "ak", first, "character.accessory.guitar.data"), Is.True);
            Assert.That(Invoke(session, "Equip", "m1911", first, "character.accessory.guitar.data"), Is.True);
            object concurrent = CreateBinding("concurrent", first);
            SetField(concurrent, "DefinitionResourceId", "character.accessory.c4_pocket.data");
            Assert.That(SetHostBindings(service, "ak", concurrent), Is.True);
            string expected = JsonUtility.ToJson(Read<object>(service, "Accessories"));
            int revision = Read<int>(service, "AccessoryRevision");

            Assert.That(Invoke(session, "TrySave"), Is.False);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(revision));
            Assert.That(JsonUtility.ToJson(Read<object>(service, "Accessories")), Is.EqualTo(expected));
            Assert.That(Read<bool>(session, "IsDirty"), Is.True);
            Assert.That(Field(GetEffectiveBindings(service, "m1911")[0], "DefinitionResourceId"),
                Is.EqualTo("character.accessory.medallion.data"));
            Invoke(session, "Revert");
            Assert.That(Read<bool>(session, "IsDirty"), Is.False);
            Assert.That(Invoke(session, "GetEquippedResourceId", "ak", first),
                Is.EqualTo("character.accessory.c4_pocket.data"));
        }

        [Test]
        public void CharmDraftIgnoresBindingIdsOrderAndFirstMountAliasesDuringConflictChecks()
        {
            object service = CreateService("charm.draft-semantic");
            ScriptableObject mounts = CreateCharmMountSettings(out string first, out string second);
            Assert.That(SetHostBindings(service, "ak", CreateBinding("old-first", null),
                CreateBinding("old-second", second)), Is.True);
            object session = CreateCharmSession(service, mounts);
            Assert.That(Invoke(session, "Equip", "ak", first, "character.accessory.c4_pocket.data"), Is.True);
            Assert.That(SetHostBindings(service, "ak", CreateBinding("new-second", second),
                CreateBinding("new-first", first)), Is.True);

            Assert.That(Invoke(session, "TrySave"), Is.True);

            Assert.That(Read<bool>(session, "IsDirty"), Is.False);
            Assert.That(Invoke(session, "GetEquippedResourceId", "ak", null),
                Is.EqualTo("character.accessory.c4_pocket.data"));
        }

        [Test]
        public void FailedCharmDraftSavePreservesEveryHostAndKeepsDraftForRetry()
        {
            object service = CreateService("charm.draft-failure");
            ScriptableObject mounts = CreateCharmMountSettings(out string first, out string second);
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("legacy", null))), Is.True);
            object session = CreateCharmSession(service, mounts);
            Assert.That(Invoke(session, "Equip", "ak", first, "character.accessory.c4_pocket.data"), Is.True);
            Assert.That(Invoke(session, "Equip", "m1911", second, "character.accessory.guitar.data"), Is.True);
            string expected = JsonUtility.ToJson(Read<object>(service, "Accessories"));
            int revision = Read<int>(service, "AccessoryRevision");
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string saved = File.ReadAllText(file);
            string preserved = Path.Combine(_directory, "preserved");
            Directory.Move(_storageDirectory, preserved);
            File.WriteAllText(_storageDirectory, "阻止创建目录");
            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));

            Assert.That(Invoke(session, "TrySave"), Is.False);

            Assert.That(Read<bool>(session, "IsDirty"), Is.True);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(revision));
            Assert.That(JsonUtility.ToJson(Read<object>(service, "Accessories")), Is.EqualTo(expected));
            Assert.That(File.ReadAllText(Path.Combine(preserved, Path.GetFileName(file))), Is.EqualTo(saved));
            File.Delete(_storageDirectory);
            Directory.Move(preserved, _storageDirectory);
            Assert.That(Invoke(session, "TrySave"), Is.True);
            Assert.That(Read<bool>(session, "IsDirty"), Is.False);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(revision + 1));
        }

        private ScriptableObject CreateCharmMountSettings(out string first, out string second)
        {
            ScriptableObject settings = ScriptableObject.CreateInstance(FindType("AccessoryMountSettingsSO"));
            _temporaryMountSettings.Add(settings);
            first = Read<string>(Invoke(settings, "AddSlot", "枪口"), "Id");
            second = Read<string>(Invoke(settings, "AddSlot", "握柄"), "Id");
            return settings;
        }

        private static object CreateCharmSession(object service, ScriptableObject settings)
        {
            return Activator.CreateInstance(FindType("WeaponCharmEditSession"), service, settings);
        }

        private object CreateService(string accountId)
        {
            return Activator.CreateInstance(_serviceType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { accountId }, null);
        }

        private static object CreateBinding(string bindingId, string mountId)
        {
            object binding = Activator.CreateInstance(FindType("AccessoryEquipmentData"));
            SetField(binding, "BindingId", bindingId);
            SetField(binding, "DefinitionResourceId", "character.accessory.medallion.data");
            SetField(binding, "MountId", mountId);
            return binding;
        }

        private static IList CreateBindings(params object[] bindings)
        {
            IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(FindType("AccessoryEquipmentData")));
            foreach (object binding in bindings)
            {
                list.Add(binding);
            }
            return list;
        }

        private static IList GetBindings(object service)
        {
            return (IList)Field(Read<object>(service, "Accessories"), "Bindings");
        }

        private static IList GetHosts(object service)
        {
            return (IList)Field(Read<object>(service, "Accessories"), "Hosts");
        }

        private static IList GetEffectiveBindings(object service, string hostId)
        {
            return (IList)Invoke(Read<object>(service, "Accessories"), "GetEffectiveBindings", hostId);
        }

        private static bool SetHostBindings(object service, string hostId, params object[] bindings)
        {
            return (bool)Invoke(service, "SetAccessoryHostBindings", hostId, CreateBindings(bindings));
        }

        private static object CreateHost(string hostId)
        {
            object host = Activator.CreateInstance(FindType("AccessoryHostEquipmentData"));
            SetField(host, "HostId", hostId);
            return host;
        }

        private static bool TryCreateEquipment(object source)
        {
            return (bool)FindType("AccountAccessoryData").GetMethod("TryCreateEquipment").Invoke(null, new object[] { source, null });
        }

        private static bool SetBindings(object service, IList bindings)
        {
            return (bool)Invoke(service, "SetAccessoryBindings", bindings);
        }

        private static T Read<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property).GetValue(target);
        }

        private static object Field(object target, string field)
        {
            return target.GetType().GetField(field).GetValue(target);
        }

        private static void SetField(object target, string field, object value)
        {
            target.GetType().GetField(field).SetValue(target, value);
        }

        private static object Invoke(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public).Invoke(target, arguments);
        }

        private static Type FindType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Missing type: " + name);
            return type;
        }
    }
}
