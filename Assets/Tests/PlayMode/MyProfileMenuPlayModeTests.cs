#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GunDemo.Tests
{
    public sealed partial class MyProfileMenuPlayModeTests
    {
        private const string PrefabPath = "Assets/Prefabs/UI/Profile/MyProfileMenu.prefab";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
        private object _account;
        private object _previousStorage;
        private FieldInfo _storageField;
        private string _previousAccountId;
        private string _accountId;
        private string _directory;
        private GameObject _host;
        private GameObject _actor;
        private Component _menu;
        private CursorLockMode _previousLock;
        private bool _previousVisible;
        private bool _previousModal;
        private InputAction _settingsAction;
        private Keyboard _keyboard;
        private string _previousOverride;
        private bool _settingsEnabled;
        private bool _changedName;

        [Test]
        public void AvatarImportChecksDecodedPixelCountBeforeCreatingTexture()
        {
            Type menuType = RuntimeType("MyProfileMenuUI");
            MethodInfo parse = menuType.GetMethod("TryGetAvatarDimensions", Private | BindingFlags.Static);
            MethodInfo allowed = menuType.GetMethod("IsAvatarImageSizeAllowed", Private | BindingFlags.Static);
            Assert.That(parse, Is.Not.Null);
            Assert.That(allowed, Is.Not.Null);

            object[] accepted = { CreatePngHeader(2048, 2048), 0, 0 };
            Assert.That((bool)parse.Invoke(null, accepted), Is.True);
            Assert.That(accepted[1], Is.EqualTo(2048));
            Assert.That(accepted[2], Is.EqualTo(2048));
            Assert.That((bool)allowed.Invoke(null, new[] { accepted[1], accepted[2] }), Is.True);

            object[] oversized = { CreatePngHeader(2049, 2048), 0, 0 };
            Assert.That((bool)parse.Invoke(null, oversized), Is.True);
            Assert.That((bool)allowed.Invoke(null, new[] { oversized[1], oversized[2] }), Is.False);
        }

        [SetUp]
        public void SetUp()
        {
            _previousLock = Cursor.lockState;
            _previousVisible = Cursor.visible;
            _previousModal = StaticProperty<bool>(RuntimeType("GameplayModalSession"), "IsAnyActive");
            Type service = RuntimeType("AccountDataService");
            _previousAccountId = StaticProperty<string>(service, "ActiveAccountId");
            _storageField = service.GetField("_storage", StaticPrivate);
            _previousStorage = _storageField.GetValue(null);
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoMyProfileTests", Guid.NewGuid().ToString("N"));
            _storageField.SetValue(null, Activator.CreateInstance(RuntimeType("LocalAccountDataStorage"), _directory));
            _accountId = "profile.menu.test." + Guid.NewGuid().ToString("N");
            _account = service.GetMethod("ForAccount").Invoke(null, new object[] { _accountId });
            service.GetMethod("SetActiveAccountId").Invoke(null, new object[] { _accountId });
            Assert.That((bool)Call(_account, "SetNickname", "档案测试玩家"), Is.True);
            Assert.That((bool)Call(_account, "SetLastModelId", "character.anbi"), Is.True);
            SeedHistory();
            _actor = new GameObject("我的界面测试玩家");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                if (_settingsAction != null)
                {
                    if (_previousOverride == null) _settingsAction.RemoveBindingOverride(0);
                    else _settingsAction.ApplyBindingOverride(0, _previousOverride);
                    if (!_settingsEnabled) _settingsAction.Disable();
                    _settingsAction = null;
                }
                if (_keyboard != null)
                {
                    InputSystem.RemoveDevice(_keyboard);
                    _keyboard = null;
                }
                if (_menu) Call(_menu, "CloseImmediately");
                if (_host) UnityEngine.Object.DestroyImmediate(_host);
                if (_actor) UnityEngine.Object.DestroyImmediate(_actor);
                yield return null;
            }
            finally
            {
                _storageField?.SetValue(null, _previousStorage);
                Type service = RuntimeType("AccountDataService");
                service.GetMethod("SetActiveAccountId").Invoke(null, new object[] { _previousAccountId });
                ((IDictionary)service.GetField("Accounts", StaticPrivate).GetValue(null)).Remove(_accountId);
                if (_changedName)
                {
                    RuntimeType("LocalPlayerNameService").GetMethod("ApplyToActiveLocalPlayer").Invoke(null, null);
                    _changedName = false;
                }
                if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
                Cursor.lockState = _previousLock;
                Cursor.visible = _previousVisible;
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator OfficialMenuHasThreeTabsAndReusesCompactRenameForm()
        {
            yield return OpenMenu();
            Assert.That(FindButton("我的档案"), Is.Not.Null);
            Assert.That(FindButton("战绩"), Is.Not.Null);
            FindButton("好友").onClick.Invoke();
            Assert.That(HasActiveText("单机版不支持此内容"), Is.True);
            FindButton("我的档案").onClick.Invoke();
            Assert.That(HasActiveText("档案测试玩家"), Is.True);
            FindButton("修改").onClick.Invoke();
            yield return null;
            Component[] forms = ActiveComponents("NameEntryForm");
            Assert.That(forms.Length, Is.EqualTo(1));
            object input = Field(forms[0], "_nameInput");
            Assert.That(Property<string>(input, "text"), Is.EqualTo("档案测试玩家"));
            RectTransform formRect = forms[0].GetComponent<RectTransform>();
            RectTransform canvasRect = _host.GetComponentInChildren<Canvas>(true).GetComponent<RectTransform>();
            Assert.That(formRect.rect.width * Mathf.Abs(formRect.lossyScale.x),
                Is.LessThan(canvasRect.rect.width * Mathf.Abs(canvasRect.lossyScale.x) * 0.9f));
            Assert.That(formRect.rect.height * Mathf.Abs(formRect.lossyScale.y),
                Is.LessThan(canvasRect.rect.height * Mathf.Abs(canvasRect.lossyScale.y) * 0.9f));
            Assert.That(HasTranslucentGreyBackdrop(canvasRect), Is.True);
            Assert.That(IsOpen(), Is.True);
            Assert.That(StaticProperty<bool>(RuntimeType("GameplayModalSession"), "IsAnyActive"), Is.True);
            ((Button)Field(_menu, "_renameCloseButton")).onClick.Invoke();
            Assert.That(ActiveComponents("NameEntryForm").Length, Is.Zero);
            Assert.That(IsOpen(), Is.True);
            FindButton("修改").onClick.Invoke();
            input.GetType().GetProperty("text").SetValue(input, "档案新名字");
            _changedName = true;
            ((Button)Field(forms[0], "_applyButton")).onClick.Invoke();
            Assert.That(Property<string>(_account, "Nickname"), Is.EqualTo("档案新名字"));
            Assert.That(HasActiveText("档案新名字"), Is.True);
            Assert.That(ActiveComponents("NameEntryForm").Length, Is.Zero);
            Assert.That(IsOpen(), Is.True);
        }

        [UnityTest]
        public IEnumerator RemappedSettingsAndCloseButtonReturnOneLayerAtATime()
        {
            yield return OpenMenu();
            BindSettingsToF8();
            FindButton("修改").onClick.Invoke();
            yield return null;
            Assert.That(ActiveComponents("NameEntryForm").Length, Is.EqualTo(1));
            PressMappedSettings();
            Assert.That(ActiveComponents("NameEntryForm").Length, Is.Zero);
            Assert.That(IsOpen(), Is.True);
            Assert.That(HasActiveText("档案测试玩家"), Is.True);
            ((Button)Field(_menu, "_avatarButton")).onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("PlayerAvatarOptionUI").Length > 1, "显示头像选项");
            yield return null;
            PressMappedSettings();
            Assert.That(ActiveComponents("PlayerAvatarOptionUI").Length, Is.Zero);
            Assert.That(IsOpen(), Is.True);
            FindButton("战绩").onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("MatchHistoryCardUI").Length == 2, "读取隔离账户战绩");
            Component card = ActiveComponents("MatchHistoryCardUI")[0];
            ((Button)Field(card, "_button")).onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("ScoreboardPlayerRowUI").Length == 2, "打开战绩详情");
            yield return null;
            PressMappedSettings();
            Assert.That(IsOpen(), Is.True);
            Assert.That(ActiveComponents("MatchHistoryCardUI").Length, Is.EqualTo(2));
            Assert.That(ActiveComponents("ScoreboardPlayerRowUI").Length, Is.Zero);
            Assert.That(StaticProperty<bool>(RuntimeType("GameplayModalSession"), "IsAnyActive"), Is.True);
            FindCloseButton().onClick.Invoke();
            Assert.That(IsOpen(), Is.False);
            Assert.That(StaticProperty<bool>(RuntimeType("GameplayModalSession"), "IsAnyActive"), Is.EqualTo(_previousModal));
        }

        [UnityTest]
        public IEnumerator HistoryCardsShowStoredScoresMapAndNativePressedFeedback()
        {
            yield return OpenMenu();
            FindButton("战绩").onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("MatchHistoryCardUI").Length == 2, "生成战绩卡片");
            Component card = FindHistoryCard("profile.tdm");
            Assert.That(TextField(card, "_outcomeText"), Is.EqualTo("胜利"));
            Assert.That(TextField(card, "_friendlyScoreText"), Is.EqualTo("50"));
            Assert.That(TextField(card, "_hostileScoreText"), Is.EqualTo("41"));
            Assert.That(TextField(card, "_mapNameText"), Is.EqualTo("小镇"));
            Assert.That(HasText(card.gameObject, "->点击详情"), Is.False);
            Assert.That(HasText(card.gameObject, "点击详情"), Is.True);
            Color friendly = Property<Color>(Field(card, "_friendlyScoreText"), "color");
            Color hostile = Property<Color>(Field(card, "_hostileScoreText"), "color");
            Assert.That(friendly.b, Is.GreaterThan(friendly.r));
            Assert.That(hostile.r, Is.GreaterThan(hostile.b));
            RectTransform friendlyScore = ((Component)Field(card, "_friendlyScoreText")).GetComponent<RectTransform>();
            RectTransform hostileScore = ((Component)Field(card, "_hostileScoreText")).GetComponent<RectTransform>();
            float scoreCenterGap = Mathf.Abs(
                (friendlyScore.anchorMin.x + friendlyScore.anchorMax.x) * 0.5f -
                (hostileScore.anchorMin.x + hostileScore.anchorMax.x) * 0.5f);
            Assert.That(scoreCenterGap, Is.LessThan(0.13f));
            Image map = (Image)Field(card, "_mapImage");
            yield return WaitFor(() => map.sprite, "加载战绩地图缩略图");
            Assert.That(map.enabled, Is.True);
            Assert.That(map.rectTransform.anchorMax.x - map.rectTransform.anchorMin.x,
                Is.GreaterThan(0.24f));
            Button button = (Button)Field(card, "_button");
            Assert.That(button.transition, Is.EqualTo(Selectable.Transition.ColorTint));
            Assert.That(button.targetGraphic, Is.Not.Null);
            Assert.That(button.colors.pressedColor.grayscale, Is.LessThan(button.colors.normalColor.grayscale));
            Assert.That(EventSystem.current, Is.Not.Null);
            PointerEventData pointer = new PointerEventData(EventSystem.current);
            button.OnPointerEnter(pointer);
            button.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(button.colors.fadeDuration + 0.05f);
            Color pressed = button.targetGraphic.canvasRenderer.GetColor();
            Color expected = button.colors.pressedColor * button.colors.colorMultiplier;
            Assert.That(pressed.r, Is.EqualTo(expected.r).Within(0.025f));
            Assert.That(pressed.g, Is.EqualTo(expected.g).Within(0.025f));
            Assert.That(pressed.b, Is.EqualTo(expected.b).Within(0.025f));
            button.OnPointerUp(pointer);
            button.OnPointerExit(pointer);
            Component loss = FindHistoryCard("profile.bomb");
            Assert.That(TextField(loss, "_outcomeText"), Is.EqualTo("战败"));
            Assert.That(TextField(loss, "_friendlyScoreText"), Is.EqualTo("05"));
            Assert.That(TextField(loss, "_hostileScoreText"), Is.EqualTo("07"));
        }

        [UnityTest]
        public IEnumerator ProfileDisplaysCareerStatisticsWithNativeSlicedCorners()
        {
            yield return OpenMenu();
            Array values = (Array)Field(_menu, "_careerStatValues");
            Assert.That(values.Length, Is.EqualTo(16));
            Assert.That(Property<string>(values.GetValue(0), "text"), Is.EqualTo("2"));
            Assert.That(Property<string>(values.GetValue(1), "text"), Is.EqualTo(.5f.ToString("0.0%")));
            Assert.That(Property<string>(values.GetValue(4), "text"), Is.EqualTo("34"));
            Assert.That(Property<string>(values.GetValue(5), "text"), Is.EqualTo("16"));
            GameObject profilePage = (GameObject)Field(_menu, "_profilePage");
            Assert.That(profilePage.GetComponent<ScrollRect>(), Is.Not.Null);
            Transform content = profilePage.transform.Find("档案纵向视口/档案纵向内容");
            Assert.That(content, Is.Not.Null);
            Transform originalCareerData = content.Find("原有生涯数据");
            Transform screenshotOverview = content.Find("档案概况");
            Assert.That(originalCareerData, Is.Not.Null);
            Assert.That(screenshotOverview, Is.Not.Null);
            Assert.That(originalCareerData.Find("原有生涯数据显示区域"), Is.Not.Null);
            Transform careerTitle = screenshotOverview.Find("游玩概览标题/游玩概览");
            Assert.That(careerTitle, Is.Not.Null);
            Assert.That(careerTitle.gameObject.activeInHierarchy, Is.True);
            Assert.That(((Component)values.GetValue(0)).transform.IsChildOf(
                originalCareerData.Find("原有生涯数据显示区域")), Is.True);
            Transform modePanel = screenshotOverview.Find("三列档案内容/模式场次");
            Transform weaponPanel = screenshotOverview.Find("三列档案内容/常用枪械");
            Transform rankingPanel = screenshotOverview.Find("三列档案内容/熟练度排行");
            Assert.That(modePanel, Is.Not.Null);
            Assert.That(weaponPanel, Is.Not.Null);
            Assert.That(rankingPanel, Is.Not.Null);
            Type roundedGraphicType = RuntimeType("RoundedRectGraphic");
            Assert.That(Property<Color>(weaponPanel.GetComponent(roundedGraphicType), "color").a,
                Is.Zero);
            Assert.That(careerTitle.parent.GetComponent(roundedGraphicType), Is.Null);
            Vector3[] titleCorners = new Vector3[4];
            Vector3[] modeCorners = new Vector3[4];
            Vector3[] rankingCorners = new Vector3[4];
            careerTitle.GetComponent<RectTransform>().GetWorldCorners(titleCorners);
            modePanel.GetComponent<RectTransform>().GetWorldCorners(modeCorners);
            rankingPanel.GetComponent<RectTransform>().GetWorldCorners(rankingCorners);
            Assert.That(titleCorners[0].x, Is.EqualTo(modeCorners[0].x).Within(0.01f));
            Assert.That(titleCorners[2].x, Is.EqualTo(rankingCorners[2].x).Within(0.01f));
            Assert.That(Property<float>(modePanel.GetComponent(roundedGraphicType), "Radius"),
                Is.EqualTo(16f));
            Transform modeRow = modePanel.Find("模式场次行");
            Assert.That(Property<float>(modeRow.GetComponent(roundedGraphicType), "Radius"),
                Is.EqualTo(10f));
            Transform matchProgress = modeRow.Find("场次占比");
            Assert.That(matchProgress.GetComponent(roundedGraphicType), Is.Not.Null);
            Transform matchFill = matchProgress.Find("进度填充");
            Assert.That(matchFill.GetComponent<RectTransform>().anchorMax.x,
                Is.EqualTo(0.5f).Within(0.01f));
            Color selectedColor = (Color)RuntimeType("MyProfileMenuUI")
                .GetField("SelectedTabColor", BindingFlags.Public | BindingFlags.Static).GetValue(null);
            Color expectedProgressColor = Color.Lerp(new Color32(86, 115, 137, 255),
                selectedColor, 0.5f);
            Color actualProgressColor = Property<Color>(matchFill.GetComponent(roundedGraphicType),
                "color");
            Assert.That(actualProgressColor.r, Is.EqualTo(expectedProgressColor.r).Within(0.01f));
            Assert.That(actualProgressColor.g, Is.EqualTo(expectedProgressColor.g).Within(0.01f));
            Assert.That(actualProgressColor.b, Is.EqualTo(expectedProgressColor.b).Within(0.01f));
            Transform performanceViewport = weaponPanel.Find("枪械表现视口");
            Transform rankingViewport = rankingPanel.Find("熟练度排名视口");
            Assert.That(performanceViewport.GetComponent<Image>().color.a, Is.Zero);
            Assert.That(performanceViewport.GetComponent<ScrollRect>().content,
                Is.EqualTo(performanceViewport.Find("枪械表现列表")));
            Assert.That(rankingViewport.GetComponent<ScrollRect>().content,
                Is.EqualTo(rankingViewport.Find("熟练度排名列表")));
            Assert.That((bool)RuntimeType("AccountWeaponProficiencyData")
                .GetMethod("IsExcludedWeapon", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, new object[] { "weapon.kolibri.data" }), Is.True);
            Image button = ((Button)Field(_menu, "_renameButton")).targetGraphic as Image;
            Assert.That(button, Is.Not.Null);
            Assert.That(button.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(button.sprite.border.x, Is.GreaterThan(0f));
            Assert.That(button.sprite.border.y, Is.GreaterThan(0f));
            Assert.That(button.sprite.border.x / button.pixelsPerUnitMultiplier, Is.LessThanOrEqualTo(12f));
            Transform frame = null;
            foreach (Transform child in _host.GetComponentsInChildren<Transform>(true))
                if (child.name == "头像底框") frame = child;
            Assert.That(frame, Is.Not.Null);
            Image frameImage = frame.GetComponent<Image>();
            Assert.That(frameImage.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(frameImage.color.grayscale, Is.InRange(0.15f, 0.4f));
            Image portrait = (Image)Field(_menu, "_profileAvatar");
            Assert.That(frame.GetSiblingIndex(), Is.LessThan(portrait.transform.GetSiblingIndex()));
            Assert.That(frame.GetComponent<RectTransform>().rect.width,
                Is.GreaterThan(portrait.rectTransform.rect.width));
        }

        [UnityTest]
        public IEnumerator AvatarSelectionPersistsAndCanReturnToCharacterDefault()
        {
            yield return OpenMenu();
            ((Button)Field(_menu, "_avatarButton")).onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("PlayerAvatarOptionUI").Length > 1, "加载可选头像");
            Component chosen = null;
            Component followCharacter = null;
            foreach (Component option in ActiveComponents("PlayerAvatarOptionUI"))
            {
                Assert.That(HasText(option.gameObject, "安比表情包"), Is.False);
                if (string.IsNullOrEmpty((string)Field(option, "_avatarId"))) followCharacter = option;
                else if (chosen == null) chosen = option;
            }
            Assert.That(chosen, Is.Not.Null);
            Assert.That(followCharacter, Is.Not.Null);
            Image portrait = (Image)Field(chosen, "_portrait");
            yield return WaitFor(() => portrait.sprite, "加载头像图片");
            string avatarId = (string)Field(chosen, "_avatarId");
            ((Button)Field(chosen, "_button")).onClick.Invoke();
            Assert.That(Property<string>(_account, "AvatarId"), Is.EqualTo(avatarId));
            Assert.That(((GameObject)Field(chosen, "_selected")).activeSelf, Is.True);
            Assert.That(((GameObject)Field(followCharacter, "_selected")).activeSelf, Is.False);
            Image profileAvatar = (Image)Field(_menu, "_profileAvatar");
            yield return WaitFor(() => profileAvatar.sprite == portrait.sprite, "刷新档案头像");
            ((Button)Field(_menu, "_avatarCloseButton")).onClick.Invoke();
            Assert.That(IsOpen(), Is.True);
            Assert.That(ActiveComponents("PlayerAvatarOptionUI").Length, Is.Zero);
            Call(_menu, "CloseImmediately");
            yield return null;
            Type service = RuntimeType("AccountDataService");
            IDictionary cache = (IDictionary)service.GetField("Accounts", StaticPrivate).GetValue(null);
            cache.Remove(_accountId);
            _account = service.GetMethod("ForAccount").Invoke(null, new object[] { _accountId });
            Assert.That(Property<string>(_account, "AvatarId"), Is.EqualTo(avatarId));
            Assert.That((bool)Call(_menu, "OpenForAccount", _actor, _account), Is.True);
            ((Button)Field(_menu, "_avatarButton")).onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("PlayerAvatarOptionUI").Length > 1, "重新打开头像选项");
            foreach (Component option in ActiveComponents("PlayerAvatarOptionUI"))
            {
                string id = (string)Field(option, "_avatarId");
                Assert.That(((GameObject)Field(option, "_selected")).activeSelf, Is.EqualTo(id == avatarId));
                if (string.IsNullOrEmpty(id)) followCharacter = option;
            }
            ((Button)Field(followCharacter, "_button")).onClick.Invoke();
            Assert.That(Property<string>(_account, "AvatarId"), Is.Empty);
        }

        [UnityTest]
        public IEnumerator ImportedAvatarPortraitAppliesExistingImageAndOnlyImportLabelOpensPicker()
        {
            const string importedId = "avatar.imported.local";
            IDictionary sprites = (IDictionary)RuntimeType("PlayerAvatarLocalImage")
                .GetField("Sprites", StaticPrivate).GetValue(null);
            Texture2D texture = new Texture2D(4, 4);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), Vector2.one * 0.5f);
            try
            {
                yield return OpenMenu();
                ((Button)Field(_menu, "_avatarButton")).onClick.Invoke();
                yield return WaitFor(() => ActiveComponents("PlayerAvatarOptionUI").Length > 1, "加载头像选项");
                Component imported = null;
                Component standard = null;
                foreach (Component option in ActiveComponents("PlayerAvatarOptionUI"))
                {
                    if ((string)Field(option, "_avatarId") == importedId) imported = option;
                    else if (!string.IsNullOrEmpty((string)Field(option, "_avatarId"))) standard = option;
                }
                Assert.That(imported, Is.Not.Null);
                Assert.That(standard, Is.Not.Null);
                Button portraitButton = (Button)Field(imported, "_button");
                Button importButton = (Button)Field(imported, "_importButton");
                Component label = (Component)Field(imported, "_nameText");
                Assert.That(portraitButton.interactable, Is.False, "尚未导入时图片不能应用。");
                Assert.That(importButton.isActiveAndEnabled && importButton.IsInteractable(), Is.True);
                int importCount = 0;
                imported.GetType().GetField("_import", Private).SetValue(imported, (Action)(() => importCount++));
                GameObject labelHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(label.gameObject);
                Assert.That(labelHandler, Is.SameAs(importButton.gameObject));
                ExecuteEvents.Execute(labelHandler, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                Assert.That(importCount, Is.EqualTo(1));
                Assert.That(Property<string>(_account, "AvatarId"), Is.Empty);

                sprites[_accountId] = sprite;
                Call(imported, "SetPortrait", sprite);
                Assert.That(portraitButton.interactable, Is.True);
                Image portrait = (Image)Field(imported, "_portrait");
                GameObject portraitHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(portrait.gameObject);
                Assert.That(portraitHandler, Is.SameAs(portraitButton.gameObject));
                ExecuteEvents.Execute(portraitHandler, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                Assert.That(Property<string>(_account, "AvatarId"), Is.EqualTo(importedId));
                Assert.That(importCount, Is.EqualTo(1), "点图片只应用已导入头像。");
                Assert.That(((GameObject)Field(imported, "_selected")).activeSelf, Is.True);

                Assert.That((bool)Call(_account, "SetAvatarId", string.Empty), Is.True);
                ExecuteEvents.Execute(labelHandler, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                Assert.That(importCount, Is.EqualTo(2));
                Assert.That(Property<string>(_account, "AvatarId"), Is.Empty, "点导入文字不会同时应用图片。");
                Assert.That(((Button)Field(standard, "_importButton")).enabled, Is.False);
                Component standardLabel = (Component)Field(standard, "_nameText");
                Assert.That(Property<bool>(standardLabel, "raycastTarget"), Is.False);
                Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(standardLabel.gameObject),
                    Is.SameAs(((Button)Field(standard, "_button")).gameObject));
            }
            finally
            {
                if (_menu) Call(_menu, "CloseImmediately");
                sprites.Remove(_accountId);
                UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [UnityTest]
        public IEnumerator EmptyHistoryAndReplayPagesShowCenteredPlaceholders()
        {
            Type recordType = RuntimeType("MatchHistoryRecord");
            IList emptyRecords = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(recordType));
            Assert.That((bool)Call(_account, "SetMatchHistory", emptyRecords), Is.True);

            yield return OpenMenu();
            FindButton("战绩").onClick.Invoke();
            yield return WaitFor(() => (bool)Field(_menu, "_historyLoaded"), "加载空战绩列表");

            Component placeholder = (Component)Field(_menu, "_historyEmptyText");
            Assert.That(Property<string>(placeholder, "text"), Is.EqualTo("暂时无战绩记录"));
            Assert.That(placeholder.gameObject.activeInHierarchy, Is.True);
            Assert.That(ActiveComponents("MatchHistoryCardUI"), Is.Empty);
            FindButton("最佳回放").onClick.Invoke();
            yield return WaitFor(() => (bool)Field(_menu, "_replaysLoaded"), "加载空回放列表");
            Component replayPlaceholder = (Component)Field(_menu, "_replayEmptyText");
            Assert.That(Property<string>(replayPlaceholder, "text"), Is.EqualTo("暂时没有比赛精华回放"));
            Assert.That(replayPlaceholder.gameObject.activeInHierarchy, Is.True);
            Assert.That(placeholder.gameObject.activeInHierarchy, Is.False);
        }

        [UnityTest]
        public IEnumerator DetailRowsKeepSavedStatisticsPortraitsAndModeSpecificWeapons()
        {
            yield return OpenMenu();
            FindButton("战绩").onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("MatchHistoryCardUI").Length == 2, "加载战绩列表");
            Component card = FindHistoryCard("profile.tdm");
            ((Button)Field(card, "_button")).onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("ScoreboardPlayerRowUI").Length == 2, "创建详情行");
            Assert.That(TextField(_menu, "_detailOutcomeText"), Is.EqualTo("胜利"));
            Assert.That(TextField(_menu, "_detailFriendlyScoreText"), Is.EqualTo("50"));
            Assert.That(TextField(_menu, "_detailHostileScoreText"), Is.EqualTo("41"));
            Assert.That(TextField(_menu, "_detailMapNameText"), Is.EqualTo("小镇"));
            Image map = (Image)Field(_menu, "_detailMapImage");
            yield return WaitFor(() => map.sprite, "加载详情地图缩略图");
            Component[] rows = ActiveComponents("ScoreboardPlayerRowUI");
            foreach (Component row in rows)
            {
                Image portrait = (Image)Field(row, "_portrait");
                Image weapon = (Image)Field(row, "_primaryWeaponSilhouette");
                yield return WaitFor(() => portrait.sprite && weapon.sprite, "加载头像与当场主枪剪影");
                Assert.That(portrait.gameObject.activeInHierarchy, Is.True);
                Assert.That(weapon.gameObject.activeInHierarchy, Is.True);
                Image deadIcon = (Image)Field(row, "_deadIcon");
                if (deadIcon) Assert.That(deadIcon.gameObject.activeSelf, Is.False);
            }
            Assert.That(TextField(rows[0], "_nameText"), Does.Contain("档案测试玩家"));
            Assert.That(TextField(rows[0], "_killsText"), Is.EqualTo("17"));
            Assert.That(TextField(rows[0], "_deathsText"), Is.EqualTo("8"));
            Assert.That(TextField(rows[0], "_assistsText"), Is.EqualTo("4"));
            Assert.That(TextField(rows[0], "_scoreText"), Is.EqualTo("1825"));
            ((Button)Field(_menu, "_detailCloseButton")).onClick.Invoke();
            Assert.That(IsOpen(), Is.True);
            Component bomb = FindHistoryCard("profile.bomb");
            ((Button)Field(bomb, "_button")).onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("ScoreboardPlayerRowUI").Length == 2, "打开爆破详情");
            Assert.That(TextField(_menu, "_detailOutcomeText"), Is.EqualTo("战败"));
            foreach (Component row in ActiveComponents("ScoreboardPlayerRowUI"))
            {
                RectTransform rank = ((Component)Field(row, "_rankText")).GetComponent<RectTransform>();
                RectTransform stripe = ((Image)Field(row, "_teamStripe")).rectTransform;
                Assert.That(rank.localPosition.x - rank.rect.width * rank.pivot.x,
                    Is.GreaterThan(stripe.localPosition.x + stripe.rect.width * (1f - stripe.pivot.x) + 1f));
                Image portrait = (Image)Field(row, "_portrait");
                yield return WaitFor(() => portrait.sprite, "加载爆破头像");
                Image weapon = (Image)Field(row, "_primaryWeaponSilhouette");
                Assert.That(weapon.gameObject.activeSelf, Is.False);
                Assert.That(weapon.sprite, Is.Null);
            }
        }

        [UnityTest]
        public IEnumerator SoloHistoryComparesLocalKillsToFirstOrNextPlayerAndSortsByRank()
        {
            yield return OpenMenu();
            object record = MakeSoloRecord(false);
            Call(_menu, "ShowMatchDetail", record);
            Assert.That(TextField(_menu, "_detailFriendlyScoreText"), Is.EqualTo("18"));
            Assert.That(TextField(_menu, "_detailHostileScoreText"), Is.EqualTo("23"));
            Component[] rows = ActiveComponents("ScoreboardPlayerRowUI");
            Assert.That(rows.Length, Is.EqualTo(3));
            Assert.That(TextField(FindRankedRow(rows, 1), "_nameText"), Does.Contain("高分玩家"));
            Assert.That(TextField(FindRankedRow(rows, 2), "_nameText"), Does.Contain("第三名玩家"));
            Assert.That(TextField(FindRankedRow(rows, 3), "_nameText"), Does.Contain("档案测试玩家"));

            Call(_menu, "ShowMatchDetail", MakeSoloRecord(true));
            Assert.That(TextField(_menu, "_detailFriendlyScoreText"), Is.EqualTo("30"));
            Assert.That(TextField(_menu, "_detailHostileScoreText"), Is.EqualTo("23"));
            rows = ActiveComponents("ScoreboardPlayerRowUI");
            Assert.That(TextField(FindRankedRow(rows, 1), "_nameText"), Does.Contain("档案测试玩家"));
            Assert.That(TextField(FindRankedRow(rows, 2), "_nameText"), Does.Contain("高分玩家"));
            Assert.That(TextField(FindRankedRow(rows, 3), "_nameText"), Does.Contain("第三名玩家"));
        }

        [UnityTest]
        public IEnumerator LegacyBombScoresStayUnknownAndMapUsesCatalogFallback()
        {
            yield return OpenMenu();
            string json = JsonUtility.ToJson(MakeRecord(true));
            json = json.Replace("\"_hasScoreSnapshot\":true", "\"_hasScoreSnapshot\":false")
                .Replace("ui.match.map.battlefield1.preview", string.Empty);
            object record = JsonUtility.FromJson(json, RuntimeType("MatchHistoryRecord"));
            Call(_menu, "ShowMatchDetail", record);
            Assert.That(TextField(_menu, "_detailFriendlyScoreText"), Is.EqualTo("—"));
            Assert.That(TextField(_menu, "_detailHostileScoreText"), Is.EqualTo("—"));
            Image map = (Image)Field(_menu, "_detailMapImage");
            yield return WaitFor(() => map.sprite, "为旧战绩回填地图缩略图");
        }

        [UnityTest]
        public IEnumerator ClosingDuringAvatarLoadAndSwitchingAccountsReleaseModalAndResources()
        {
            yield return OpenMenu();
            Call(_menu, "OpenAvatarPicker");
            object scope = Field(_menu, "_scope");
            Call(_menu, "CloseImmediately");
            yield return null;
            yield return null;
            Assert.That(Property<bool>(scope, "IsDisposed"), Is.True);
            Assert.That(((IList)Field(_menu, "_avatarOptions")).Count, Is.Zero);
            Assert.That(IsOpen(), Is.False);
            Assert.That((bool)Call(_menu, "OpenForAccount", _actor, _account), Is.True);
            RuntimeType("AccountDataService").GetMethod("SetActiveAccountId")
                .Invoke(null, new object[] { _previousAccountId });
            yield return null;
            Assert.That(IsOpen(), Is.False);
            Assert.That(Field(_menu, "_scope"), Is.Null);
            Assert.That(StaticProperty<bool>(RuntimeType("GameplayModalSession"), "IsAnyActive"),
                Is.EqualTo(_previousModal));
        }

        private IEnumerator OpenMenu()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(prefab, Is.Not.Null, "正式我的界面 Prefab 必须存在。");
            _host = UnityEngine.Object.Instantiate(prefab);
            _menu = _host.GetComponent(RuntimeType("MyProfileMenuUI"));
            Assert.That(_menu, Is.Not.Null);
            Assert.That((bool)Call(_menu, "OpenForAccount", _actor, _account), Is.True);
            PropertyInfo loading = _menu.GetType().GetProperty("LoadingTask");
            if (loading != null && loading.GetValue(_menu) is Task task)
            {
                yield return WaitFor(() => task.IsCompleted, "加载我的界面");
                Assert.That(task.IsFaulted, Is.False, task.Exception?.ToString());
                Assert.That(task.IsCanceled, Is.False);
            }
            yield return WaitFor(() => HasActiveText("档案测试玩家"), "显示当前账户档案");
            yield return null;
        }

        private void SeedHistory()
        {
            Type recordType = RuntimeType("MatchHistoryRecord");
            IList records = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(recordType));
            records.Add(MakeRecord(false));
            records.Add(MakeRecord(true));
            Assert.That((bool)Call(_account, "SetMatchHistory", records), Is.True);
        }

        private static object MakeRecord(bool bomb)
        {
            string json = "{\"_matchId\":\"" + (bomb ? "profile.bomb" : "profile.tdm") +
                "\",\"_finishedAtUtc\":\"2026-12-11T02:00:00.0000000Z\",\"_modeId\":\"" +
                (bomb ? "mode.bomb" : "mode.tdm") + "\",\"_modeName\":\"" +
                (bomb ? "爆破" : "团队竞技") + "\",\"_rulesType\":\"" + (bomb ? "bomb" : "tdm") +
                "\",\"_mapId\":\"map.battlefield1\",\"_mapName\":\"小镇\",\"_mapPreviewResourceId\":\"ui.match.map.battlefield1.preview\"," +
                "\"_localSlot\":0,\"_localTeam\":0,\"_hasLocalTeam\":true,\"_hasScoreSnapshot\":true,\"_friendlyScore\":" +
                (bomb ? "5" : "50") + ",\"_hostileScore\":" + (bomb ? "7" : "41") +
                ",\"_winningTeam\":" + (bomb ? "1" : "0") + ",\"_outcome\":" + (bomb ? "0" : "1") +
                ",\"_players\":[{\"_slot\":0,\"_team\":0,\"_playerName\":\"档案测试玩家\",\"_modelId\":\"character.anbi\"," +
                "\"_selectedPrimaryWeaponResourceId\":\"weapon.ak.data\",\"_kills\":17,\"_deaths\":8,\"_assists\":4,\"_score\":1825}," +
                "{\"_slot\":1,\"_team\":1,\"_isAI\":true,\"_playerName\":\"对方测试人机\",\"_modelId\":\"character.ellen\"," +
                "\"_selectedPrimaryWeaponResourceId\":\"weapon.mps5.data\",\"_kills\":13,\"_deaths\":11,\"_assists\":2,\"_score\":1460}]}";
            return JsonUtility.FromJson(json, RuntimeType("MatchHistoryRecord"));
        }

        private static object MakeSoloRecord(bool localFirst)
        {
            int localKills = localFirst ? 30 : 18;
            string json = "{\"_matchId\":\"profile.solo\",\"_modeId\":\"mode.solo\",\"_modeName\":\"个人战\",\"_rulesType\":\"solo\",\"_localSlot\":0,\"_hasScoreSnapshot\":true,\"_friendlyScore\":999,\"_hostileScore\":998," +
                "\"_players\":[{\"_slot\":0,\"_team\":0,\"_playerName\":\"档案测试玩家\",\"_modelId\":\"character.anbi\",\"_kills\":" + localKills + ",\"_deaths\":8,\"_score\":1825}," +
                "{\"_slot\":1,\"_team\":1,\"_isAI\":true,\"_playerName\":\"高分玩家\",\"_modelId\":\"character.ellen\",\"_kills\":23,\"_deaths\":4,\"_score\":2300}," +
                "{\"_slot\":2,\"_team\":2,\"_isAI\":true,\"_playerName\":\"第三名玩家\",\"_modelId\":\"character.zhuyuan\",\"_kills\":22,\"_deaths\":5,\"_score\":2200}]}";
            return JsonUtility.FromJson(json, RuntimeType("MatchHistoryRecord"));
        }

        private void BindSettingsToF8()
        {
            object input = RuntimeType("InputMgr").GetProperty("instance",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
            object action = Enum.Parse(RuntimeType("GJInputAction"), "Settings");
            _settingsAction = (InputAction)Call(input, "GetAction", action);
            _previousOverride = _settingsAction.bindings[0].overridePath;
            _settingsEnabled = _settingsAction.enabled;
            _settingsAction.ApplyBindingOverride(0, "<Keyboard>/f8");
            _settingsAction.Enable();
            _keyboard = InputSystem.AddDevice<Keyboard>();
        }

        private void PressMappedSettings()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.Update();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.F8));
            InputSystem.Update();
            Assert.That(_settingsAction.WasPressedThisFrame(), Is.True,
                $"keyboardEnabled={_keyboard.enabled}, keyPressed={_keyboard.f8Key.isPressed}, " +
                $"actionEnabled={_settingsAction.enabled}, controls={_settingsAction.controls.Count}, " +
                $"focused={Application.isFocused}, background={InputSystem.settings.backgroundBehavior}, " +
                $"editorInput={InputSystem.settings.editorInputBehaviorInPlayMode}");
            MethodInfo update = _menu.GetType().GetMethod("Update", Private);
            Assert.That(update, Is.Not.Null);
            update.Invoke(_menu, null);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.Update();
        }

        private Component FindHistoryCard(string matchId)
        {
            foreach (Component card in ActiveComponents("MatchHistoryCardUI"))
                if (Property<string>(Field(card, "_record"), "MatchId") == matchId) return card;
            Assert.Fail("缺少战绩卡片：" + matchId);
            return null;
        }

        private static Component FindRankedRow(Component[] rows, int rank)
        {
            string expected = rank.ToString("00");
            foreach (Component row in rows)
                if (TextField(row, "_rankText") == expected) return row;
            Assert.Fail("缺少名次行：" + expected);
            return null;
        }

        private Button FindButton(string label)
        {
            foreach (Button button in _host.GetComponentsInChildren<Button>(true))
                if (button.gameObject.activeInHierarchy && HasText(button.gameObject, label)) return button;
            Assert.Fail("缺少可见按钮：" + label);
            return null;
        }

        private Button FindCloseButton()
        {
            string[] fields = { "_renameCloseButton", "_avatarCloseButton", "_detailCloseButton", "_closeButton" };
            foreach (string field in fields)
            {
                Button button = (Button)Field(_menu, field);
                if (button && button.gameObject.activeInHierarchy) return button;
            }
            Assert.Fail("缺少可见关闭按钮。");
            return null;
        }

        private bool IsOpen()
        {
            return Property<bool>(_menu, "IsOpen");
        }

        private Component[] ActiveComponents(string typeName)
        {
            List<Component> result = new List<Component>();
            foreach (Component component in _host.GetComponentsInChildren(RuntimeType(typeName), true))
                if (component.gameObject.activeInHierarchy) result.Add(component);
            return result.ToArray();
        }

        private bool HasActiveText(string value)
        {
            return HasText(_host, value, true);
        }

        private static bool HasText(GameObject root, string value, bool activeOnly = false)
        {
            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                if (!component || activeOnly && !component.gameObject.activeInHierarchy) continue;
                PropertyInfo text = component.GetType().GetProperty("text");
                if (text != null && text.PropertyType == typeof(string) && (string)text.GetValue(component) == value) return true;
            }
            return false;
        }

        private bool HasTranslucentGreyBackdrop(RectTransform canvas)
        {
            float width = canvas.rect.width * Mathf.Abs(canvas.lossyScale.x);
            float height = canvas.rect.height * Mathf.Abs(canvas.lossyScale.y);
            foreach (Image image in _host.GetComponentsInChildren<Image>(true))
            {
                Color color = image.color;
                RectTransform rect = image.rectTransform;
                if (image.gameObject.activeInHierarchy && color.a > 0.1f && color.a < 0.95f &&
                    Mathf.Abs(color.r - color.g) < 0.04f && Mathf.Abs(color.g - color.b) < 0.04f &&
                    rect.rect.width * Mathf.Abs(rect.lossyScale.x) >= width * 0.95f &&
                    rect.rect.height * Mathf.Abs(rect.lossyScale.y) >= height * 0.95f) return true;
            }
            return false;
        }

        private static IEnumerator WaitFor(Func<bool> predicate, string operation)
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!predicate() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(predicate(), Is.True, operation + "超时。");
        }

        private static byte[] CreatePngHeader(int width, int height)
        {
            byte[] data = { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82,
                0, 0, 0, 0, 0, 0, 0, 0 };
            WriteBigEndianUInt32(data, 16, (uint)width);
            WriteBigEndianUInt32(data, 20, (uint)height);
            return data;
        }

        private static void WriteBigEndianUInt32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)(value >> 24);
            data[offset + 1] = (byte)(value >> 16);
            data[offset + 2] = (byte)(value >> 8);
            data[offset + 3] = (byte)value;
        }

        private static string TextField(object owner, string name)
        {
            return Property<string>(Field(owner, name), "text");
        }

        private static object Field(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, Private | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, owner.GetType().Name + " 缺少字段：" + name);
            return field.GetValue(owner);
        }

        private static T Property<T>(object owner, string name)
        {
            PropertyInfo property = owner.GetType().GetProperty(name);
            Assert.That(property, Is.Not.Null, owner.GetType().Name + " 缺少属性：" + name);
            return (T)property.GetValue(owner);
        }

        private static T StaticProperty<T>(Type type, string name)
        {
            return (T)type.GetProperty(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);
        }

        private static object Call(object owner, string name, params object[] arguments)
        {
            MethodInfo method = owner.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.Instance);
            Assert.That(method, Is.Not.Null, owner.GetType().Name + " 缺少方法：" + name);
            return method.Invoke(owner, arguments);
        }

        private static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型：" + name);
            return type;
        }
    }
}
#endif
