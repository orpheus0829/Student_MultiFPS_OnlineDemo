#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GunDemo.Tests
{
    public sealed partial class MyProfileMenuPlayModeTests
    {
        [UnityTest]
        public IEnumerator SavedReplayPageUsesAccountArchiveAndSelectsNativeSquareCards()
        {
            object library = Activator.CreateInstance(RuntimeType("AccountReplayService"),
                System.IO.Path.Combine(_directory, "replays"));
            SeedReplay(library, _accountId, "local.best", 0, 1);
            SeedReplay(library, _accountId, "local.personal", 1, 2);
            SeedReplay(library, _accountId + ".other", "foreign.best", 0, 3);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            _host = UnityEngine.Object.Instantiate(prefab);
            _menu = _host.GetComponent(RuntimeType("MyProfileMenuUI"));
            _menu.GetType().GetField("_replayService", Private).SetValue(_menu, library);
            Assert.That((bool)Call(_menu, "OpenForAccount", _actor, _account), Is.True);
            FindButton("最佳回放").onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("MatchReplayCardUI").Length == 2,
                "读取当前账户的最佳回放");
            yield return WaitFor(() => ((TaskStatusOfLoading()) && ReplayImagesReady()),
                "加载回放地图和当局角色头像");
            Assert.That(HasActiveText("全场最佳"), Is.True);
            Assert.That(HasActiveText("亮眼表现"), Is.True);
            Assert.That(((Component)Field(_menu, "_replayEmptyText")).gameObject.activeInHierarchy, Is.False);
            Assert.That(((GameObject)Field(_menu, "_replayActions")).activeSelf, Is.False);
            Component[] cards = ActiveComponents("MatchReplayCardUI");
            Component first = cards[0];
            Component second = cards[1];
            Button firstButton = (Button)Field(first, "_button");
            Assert.That(firstButton.transition, Is.EqualTo(Selectable.Transition.ColorTint));
            firstButton.onClick.Invoke();
            Assert.That(((Outline)Field(first, "_selectionOutline")).enabled, Is.True);
            Assert.That(((Outline)Field(second, "_selectionOutline")).enabled, Is.False);
            Assert.That(((GameObject)Field(_menu, "_replayActions")).activeSelf, Is.True);
            Assert.That(FindButton("播放"), Is.Not.Null);
            Assert.That(FindButton("下载"), Is.Not.Null);
            Assert.That(FindButton("下载位置"), Is.Not.Null);
            object pathLabel = Field(_menu, "_replayDownloadPathText");
            Assert.That(Property<string>(pathLabel, "text"), Is.EqualTo(
                RuntimeType("ReplayVideoExportSettings").GetProperty("DownloadDirectory").GetValue(null)));
            float deadline = Time.realtimeSinceStartup + 0.3f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            RectTransform visual = (RectTransform)Field(first, "_visualRoot");
            Assert.That(visual.localScale.x, Is.GreaterThan(1.015f));
            Image map = (Image)Field(first, "_mapImage");
            RectTransform mapSquare = (RectTransform)map.transform.parent;
            Assert.That(mapSquare.rect.width, Is.EqualTo(mapSquare.rect.height).Within(0.1f));
            ((Button)Field(second, "_button")).onClick.Invoke();
            Assert.That(((Outline)Field(first, "_selectionOutline")).enabled, Is.False);
            Assert.That(((Outline)Field(second, "_selectionOutline")).enabled, Is.True);
            BindSettingsToF8();
            yield return null;
            PressMappedSettings();
            Assert.That(IsOpen(), Is.False);
            Assert.That(((IList)Field(_menu, "_replayCards")).Count, Is.Zero);
        }

        [UnityTest]
        public IEnumerator UndownloadedReplayCanDeleteItsCardIndexAndInstructionData()
        {
            object library = Activator.CreateInstance(RuntimeType("AccountReplayService"),
                System.IO.Path.Combine(_directory, "replays"));
            SeedReplay(library, _accountId, "local.remove", 1, 1);
            SeedReplay(library, _accountId, "local.keep", 0, 2);
            _host = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            _menu = _host.GetComponent(RuntimeType("MyProfileMenuUI"));
            _menu.GetType().GetField("_replayService", Private).SetValue(_menu, library);
            Assert.That((bool)Call(_menu, "OpenForAccount", _actor, _account), Is.True);
            FindButton("最佳回放").onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("MatchReplayCardUI").Length == 2 &&
                TaskStatusOfLoading(), "加载未下载的回放卡片");
            Component card = Array.Find(ActiveComponents("MatchReplayCardUI"),
                value => Property<string>(value, "ReplayId") == "local.remove.replay");
            Assert.That(card, Is.Not.Null);
            ((Button)Field(card, "_button")).onClick.Invoke();
            Button play = (Button)Field(_menu, "_replayPlayButton");
            Button download = (Button)Field(_menu, "_replayDownloadButton");
            Button delete = FindButton("删除回放");
            Assert.That(delete, Is.Not.Null);
            Assert.That(delete.gameObject.activeInHierarchy, Is.True);
            Assert.That(delete.transition, Is.EqualTo(Selectable.Transition.ColorTint));
            Assert.That(download.gameObject.activeInHierarchy, Is.True);
            Assert.That(((Button)Field(_menu, "_replayRevealButton")).gameObject.activeSelf, Is.False);
            RectTransform playRect = (RectTransform)play.transform;
            RectTransform downloadRect = (RectTransform)download.transform;
            RectTransform deleteRect = (RectTransform)delete.transform;
            Assert.That(playRect.anchoredPosition.x + playRect.rect.width * 0.5f,
                Is.LessThan(downloadRect.anchoredPosition.x - downloadRect.rect.width * 0.5f));
            Assert.That(downloadRect.anchoredPosition.x + downloadRect.rect.width * 0.5f,
                Is.LessThan(deleteRect.anchoredPosition.x - deleteRect.rect.width * 0.5f));
            delete.onClick.Invoke();
            IList records = (IList)Call(library, "GetRecords", _accountId);
            Assert.That(records.Count, Is.EqualTo(1));
            Assert.That(records[0].GetType().GetField("ReplayId").GetValue(records[0]),
                Is.EqualTo("local.keep.replay"));
            Assert.That(System.IO.Directory.GetFiles(_directory, "*.replay.gz",
                System.IO.SearchOption.AllDirectories).Length, Is.EqualTo(1));
            Assert.That(ActiveComponents("MatchReplayCardUI").Length, Is.EqualTo(1));
            Assert.That(((GameObject)Field(_menu, "_replayActions")).activeSelf, Is.False);
            Assert.That(((Component)Field(_menu, "_replayEmptyText")).gameObject.activeSelf, Is.False);
            card = ActiveComponents("MatchReplayCardUI")[0];
            ((Button)Field(card, "_button")).onClick.Invoke();
            delete.onClick.Invoke();
            Assert.That(((IList)Call(library, "GetRecords", _accountId)).Count, Is.Zero);
            Assert.That(System.IO.Directory.GetFiles(_directory, "*.replay.gz",
                System.IO.SearchOption.AllDirectories), Is.Empty);
            Assert.That(ActiveComponents("MatchReplayCardUI"), Is.Empty);
            Assert.That(HasActiveText("暂时没有比赛精华回放"), Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DownloadedReplayUsesNativeButtonsAndDeletesVideoAndReplayTogether()
        {
            object library = Activator.CreateInstance(RuntimeType("AccountReplayService"),
                System.IO.Path.Combine(_directory, "replays"));
            SeedReplay(library, _accountId, "local.downloaded", 0, 1);
            string videoPath = System.IO.Path.Combine(_directory, "stored video.avi");
            System.IO.File.WriteAllBytes(videoPath, new byte[] { 1, 2, 3, 4 });
            Assert.That((bool)Call(library, "SetDownloadedVideoPath", _accountId,
                "local.downloaded.replay", videoPath), Is.True);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            _host = UnityEngine.Object.Instantiate(prefab);
            _menu = _host.GetComponent(RuntimeType("MyProfileMenuUI"));
            _menu.GetType().GetField("_replayService", Private).SetValue(_menu, library);
            Assert.That((bool)Call(_menu, "OpenForAccount", _actor, _account), Is.True);
            FindButton("最佳回放").onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("MatchReplayCardUI").Length == 1 &&
                TaskStatusOfLoading(), "加载已下载的回放卡片");
            Component card = ActiveComponents("MatchReplayCardUI")[0];
            Assert.That(Property<bool>(card, "IsDownloaded"), Is.True);
            Assert.That(((Component)Field(card, "_downloadedText")).gameObject.activeInHierarchy, Is.True);
            ((Button)Field(card, "_button")).onClick.Invoke();
            Button reveal = (Button)Field(_menu, "_replayRevealButton");
            Button delete = (Button)Field(_menu, "_replayDeleteButton");
            Assert.That(reveal.gameObject.activeInHierarchy, Is.True);
            Assert.That(delete.gameObject.activeInHierarchy, Is.True);
            Assert.That(reveal.transition, Is.EqualTo(Selectable.Transition.ColorTint));
            Assert.That(delete.transition, Is.EqualTo(Selectable.Transition.ColorTint));
            Assert.That(((Button)Field(_menu, "_replayDownloadButton")).gameObject.activeSelf, Is.False);
            using (System.IO.FileStream locked = new System.IO.FileStream(videoPath,
                System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
            {
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("无法删除回放文件"));
                LogAssert.Expect(LogType.Warning, "无法删除回放记录。");
                delete.onClick.Invoke();
                Assert.That(ActiveComponents("MatchReplayCardUI").Length, Is.EqualTo(1));
                Assert.That(delete.gameObject.activeInHierarchy, Is.True);
            }
            delete.onClick.Invoke();
            Assert.That(System.IO.File.Exists(videoPath), Is.False);
            Assert.That(((IList)Call(library, "GetRecords", _accountId)).Count, Is.Zero);
            Assert.That(System.IO.Directory.GetFiles(_directory, "*.replay.gz",
                System.IO.SearchOption.AllDirectories), Is.Empty);
            Assert.That(ActiveComponents("MatchReplayCardUI"), Is.Empty);
            Assert.That(((GameObject)Field(_menu, "_replayActions")).activeSelf, Is.False);
            Assert.That(HasActiveText("暂时没有比赛精华回放"), Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExternallyRemovedVideoClearsBadgeAndRestoresDownloadButton()
        {
            object library = Activator.CreateInstance(RuntimeType("AccountReplayService"),
                System.IO.Path.Combine(_directory, "replays"));
            SeedReplay(library, _accountId, "local.external", 1, 1);
            string videoPath = System.IO.Path.Combine(_directory, "external video.avi");
            System.IO.File.WriteAllBytes(videoPath, new byte[] { 1, 2, 3, 4 });
            Assert.That((bool)Call(library, "SetDownloadedVideoPath", _accountId,
                "local.external.replay", videoPath), Is.True);
            _host = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            _menu = _host.GetComponent(RuntimeType("MyProfileMenuUI"));
            _menu.GetType().GetField("_replayService", Private).SetValue(_menu, library);
            Assert.That((bool)Call(_menu, "OpenForAccount", _actor, _account), Is.True);
            FindButton("最佳回放").onClick.Invoke();
            yield return WaitFor(() => ActiveComponents("MatchReplayCardUI").Length == 1 &&
                TaskStatusOfLoading(), "加载外部删除验证卡片");
            Component card = ActiveComponents("MatchReplayCardUI")[0];
            ((Button)Field(card, "_button")).onClick.Invoke();
            System.IO.File.Delete(videoPath);
            yield return WaitFor(() => !Property<bool>(card, "IsDownloaded"),
                "自动刷新外部删除的视频状态");
            Assert.That(Property<bool>(card, "IsDownloaded"), Is.False);
            Assert.That(((Component)Field(card, "_downloadedText")).gameObject.activeSelf, Is.False);
            Assert.That(((Button)Field(_menu, "_replayDownloadButton")).gameObject.activeInHierarchy, Is.True);
            Assert.That(((Button)Field(_menu, "_replayRevealButton")).gameObject.activeSelf, Is.False);
            Button delete = (Button)Field(_menu, "_replayDeleteButton");
            Assert.That(delete.gameObject.activeInHierarchy, Is.True);
            Assert.That(((IList)Call(library, "GetRecords", _accountId)).Count, Is.EqualTo(1));
            delete.onClick.Invoke();
            Assert.That(((IList)Call(library, "GetRecords", _accountId)).Count, Is.Zero);
            Assert.That(System.IO.Directory.GetFiles(_directory, "*.replay.gz",
                System.IO.SearchOption.AllDirectories), Is.Empty);
            Assert.That(ActiveComponents("MatchReplayCardUI"), Is.Empty);
            Assert.That(HasActiveText("暂时没有比赛精华回放"), Is.True);
            yield return null;
        }

        private bool TaskStatusOfLoading()
        {
            return Property<System.Threading.Tasks.Task>(_menu, "LoadingTask").IsCompleted;
        }

        private bool ReplayImagesReady()
        {
            foreach (Component card in ActiveComponents("MatchReplayCardUI"))
                if (!((Image)Field(card, "_mapImage")).sprite ||
                    !((Image)Field(card, "_characterPortrait")).sprite) return false;
            return true;
        }

        private static void SeedReplay(object service, string accountId, string matchId, int kind, int day)
        {
            object clip = Activator.CreateInstance(RuntimeType("MatchReplayClip"));
            SetReplayField(clip, "ModeId", "mode.tdm");
            SetReplayField(clip, "MapId", "map.battlefield1");
            SetReplayField(clip, "HighlightSlot", 0);
            SetReplayField(clip, "HighlightOwnerSlot", 0);
            SetReplayField(clip, "Kind", Enum.ToObject(RuntimeType("MatchReplayKind"), kind));
            SetReplayField(clip, "StartTime", 0d);
            SetReplayField(clip, "EndTime", 3d);
            ((IList)clip.GetType().GetField("Bootstraps").GetValue(clip))
                .Add(Activator.CreateInstance(RuntimeType("MatchReplayBootstrap")));
            IList stream = (IList)clip.GetType().GetField("Instructions").GetValue(clip);
            stream.Add(Activator.CreateInstance(RuntimeType("MatchReplayInstruction")));
            stream.Add(Activator.CreateInstance(RuntimeType("MatchReplayInstruction")));
            object record = JsonUtility.FromJson("{\"ReplayId\":\"" + matchId +
                ".replay\",\"MatchId\":\"" + matchId +
                "\",\"CreatedAtUtc\":\"2026-12-0" + day +
                "T00:00:00.0000000Z\",\"ModeId\":\"mode.tdm\",\"ModeName\":\"团队竞技\"," +
                "\"MapId\":\"map.battlefield1\",\"MapName\":\"小镇\"," +
                "\"MapPreviewResourceId\":\"ui.match.map.battlefield1.preview\"," +
                "\"ModelId\":\"character.ellen\",\"Kind\":" + kind + "}",
                RuntimeType("AccountReplayRecord"));
            Assert.That((bool)service.GetType().GetMethod("SaveReplay").Invoke(service,
                new[] { accountId, record, clip }), Is.True);
        }

        private static void SetReplayField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance)
                .SetValue(target, value);
        }
    }
}
#endif
