#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

public static class LobbyTimelineOrganizer
{
    private const string TimelineFolder = "Assets/Timelines/LobbyCharacters";
    private const string AnimationFolder = "Assets/Resource/Animations/LobbyIdle";
    private const string OldFolder = "Assets/Prefabs/Characters/LobbyIdle";
    private const string AnbiOldPath = OldFolder + "/Anbi.prefab";
    private const string AnbiNewPath = "Assets/Prefabs/Characters/Models/Anbi.prefab";

    private sealed class PresentationRecord
    {
        public string RoleName;
        public TimelineAsset Timeline;
        public DirectorUpdateMode UpdateMode;
        public DirectorWrapMode WrapMode;
        public bool PlayOnAwake;
        public double InitialTime;
        public string PrefabPath;
    }

    [MenuItem("GunDemo/角色/整理大厅角色 Timeline 与动画")]
    public static void Organize()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("大厅角色 Timeline 只能在编辑模式整理；已跳过本次播放模式调用。");
            return;
        }
        EnsureFolder(TimelineFolder);
        EnsureFolder(AnimationFolder);
        Transform lobby = FindTransform("LobbyModel");
        if (!lobby) throw new InvalidOperationException("当前场景找不到 LobbyModel。");

        List<PresentationRecord> records = new List<PresentationRecord>();
        foreach (Transform role in lobby.Cast<Transform>())
        {
            PlayableDirector source = role.GetComponentInChildren<PlayableDirector>(true);
            if (!source || !(source.playableAsset is TimelineAsset timeline)) continue;
            records.Add(new PresentationRecord
            {
                RoleName = role.name,
                Timeline = timeline,
                UpdateMode = source.timeUpdateMode,
                WrapMode = source.extrapolationMode,
                PlayOnAwake = source.playOnAwake,
                InitialTime = source.initialTime,
                PrefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(source.gameObject)
            });
        }

        if (records.Count == 0)
        {
            foreach (Transform role in lobby.Cast<Transform>())
            {
                PlayableDirector source = role.Find("TimelinePresentation")
                    ? role.Find("TimelinePresentation").GetComponent<PlayableDirector>() : null;
                if (!source || !(source.playableAsset is TimelineAsset timeline)) continue;
                records.Add(new PresentationRecord
                {
                    RoleName = role.name,
                    Timeline = timeline,
                    UpdateMode = source.timeUpdateMode,
                    WrapMode = source.extrapolationMode,
                    PlayOnAwake = source.playOnAwake,
                    InitialTime = source.initialTime
                });
            }
        }

        Dictionary<AnimationClip, AnimationClip> promoted = new Dictionary<AnimationClip, AnimationClip>();
        foreach (PresentationRecord record in records)
        {
            PromoteTimelineClips(record.Timeline, promoted);
            string oldPath = AssetDatabase.GetAssetPath(record.Timeline);
            if (!oldPath.StartsWith(TimelineFolder + "/", StringComparison.Ordinal))
            {
                string newPath = AssetDatabase.GenerateUniqueAssetPath(
                    TimelineFolder + "/" + Path.GetFileName(oldPath));
                string error = AssetDatabase.MoveAsset(oldPath, newPath);
                if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
            }
        }

        foreach (string prefabPath in records.Select(r => r.PrefabPath)
            .Where(path => !string.IsNullOrWhiteSpace(path)).Distinct())
        {
            RemoveDirectorsFromPrefab(prefabPath);
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(AnbiOldPath) &&
            !AssetDatabase.LoadAssetAtPath<GameObject>(AnbiNewPath))
        {
            string error = AssetDatabase.MoveAsset(AnbiOldPath, AnbiNewPath);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
        }

        lobby = FindTransform("LobbyModel");
        foreach (PresentationRecord record in records)
        {
            Transform role = lobby.Find(record.RoleName);
            if (!role) continue;
            Transform presentation = role.Find("TimelinePresentation");
            if (!presentation)
            {
                presentation = new GameObject("TimelinePresentation").transform;
                presentation.SetParent(role, false);
            }
            foreach (PlayableDirector legacy in role.GetComponentsInChildren<PlayableDirector>(true))
                if (legacy.transform != presentation)
                    Undo.DestroyObjectImmediate(legacy);
            PlayableDirector director = presentation.GetComponent<PlayableDirector>();
            if (!director) director = presentation.gameObject.AddComponent<PlayableDirector>();
            director.playableAsset = record.Timeline;
            director.timeUpdateMode = record.UpdateMode;
            director.extrapolationMode = DirectorWrapMode.Loop;
            director.playOnAwake = true;
            director.initialTime = record.InitialTime;
            Animator animator = role.GetComponentInChildren<Animator>(true);
            if (animator)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                EditorUtility.SetDirty(animator);
            }
            foreach (TrackAsset track in record.Timeline.GetOutputTracks())
                if (track is AnimationTrack) director.SetGenericBinding(track, animator);
            EditorUtility.SetDirty(director);
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log($"大厅 Timeline 整理完成：{records.Count} 个角色，{promoted.Values.Distinct().Count()} 个正式动画 Clip。");
    }

    private static void PromoteTimelineClips(TimelineAsset timeline,
        Dictionary<AnimationClip, AnimationClip> promoted)
    {
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (track is AnimationTrack animationTrack && animationTrack.infiniteClip)
            {
                AnimationClip promotedInfinite = Promote(animationTrack.infiniteClip, promoted);
                SerializedObject serializedTrack = new SerializedObject(animationTrack);
                SerializedProperty infiniteClip = serializedTrack.FindProperty("m_InfiniteClip");
                if (infiniteClip != null)
                {
                    infiniteClip.objectReferenceValue = promotedInfinite;
                    serializedTrack.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            foreach (TimelineClip timelineClip in track.GetClips())
            {
                if (!(timelineClip.asset is AnimationPlayableAsset playable) || !playable.clip) continue;
                playable.clip = Promote(playable.clip, promoted);
                EditorUtility.SetDirty(playable);
            }
        }
        EditorUtility.SetDirty(timeline);
    }

    private static AnimationClip Promote(AnimationClip source,
        Dictionary<AnimationClip, AnimationClip> promoted)
    {
        if (promoted.TryGetValue(source, out AnimationClip result)) return result;
        string sourcePath = AssetDatabase.GetAssetPath(source);
        if (sourcePath.StartsWith(AnimationFolder + "/", StringComparison.Ordinal))
        {
            result = source;
        }
        else
        {
            string safeName = string.Concat(source.name.Select(c =>
                Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            string path = AnimationFolder + "/" + safeName + ".anim";
            result = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!result)
            {
                result = new AnimationClip();
                EditorUtility.CopySerialized(source, result);
                result.name = source.name;
                AssetDatabase.CreateAsset(result, path);
            }
        }
        RegisterAnimation(result);
        promoted[source] = result;
        return result;
    }

    private static void RegisterAnimation(AnimationClip clip)
    {
        string path = AssetDatabase.GetAssetPath(clip);
        string slug = new string(clip.name.ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        AddressableAssetGroup group = settings.FindGroup("Characters") ?? settings.DefaultGroup;
        AddressableAssetEntry entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), group);
        entry.address = "animation.lobby_idle." + slug;
        entry.SetLabel("type.animation", true, true);
        EditorUtility.SetDirty(settings);
    }

    private static void RemoveDirectorsFromPrefab(string path)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            foreach (PlayableDirector director in root.GetComponentsInChildren<PlayableDirector>(true))
                UnityEngine.Object.DestroyImmediate(director);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static Transform FindTransform(string name)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
                if (item.name == name) return item;
        return null;
    }

    private static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
#endif
