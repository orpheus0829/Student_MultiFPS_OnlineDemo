using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class MatchReplayDoorState
{
    public string ObjectId;
    public DoorSimulationState State;
}

public static class MatchReplayWorldPath
{
    internal const string Prefix = "map/";

    internal sealed class Index
    {
        private readonly Dictionary<Transform, string> _paths = new Dictionary<Transform, string>();
        private readonly HashSet<Transform> _indexedParents = new HashSet<Transform>();
        private readonly Dictionary<string, int> _ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _legacyIds;
        private readonly bool _numeric;

        internal Index(GameObject[] roots, MatchReplayBootstrap bootstrap = null, bool numeric = false)
        {
            _numeric = numeric;
            for (int i = 0; i < roots.Length; i++)
            {
                Add(roots[i], string.Empty);
            }
            if (bootstrap == null || bootstrap.UsesSceneMap)
            {
                return;
            }
            _legacyIds = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (MatchReplayWorldBootstrap state in bootstrap.WorldObjects)
            {
                if (state == null || string.IsNullOrEmpty(state.SourcePath))
                {
                    continue;
                }
                if (!_legacyIds.TryAdd(state.SourcePath, state.ObjectId))
                {
                    _legacyIds[state.SourcePath] = string.Empty;
                }
            }
        }

        internal string GetObjectId(Transform target)
        {
            string path = GetPath(target);
            if (path.Length == 0)
            {
                return string.Empty;
            }
            if (_numeric)
            {
                return BuildNumericObjectId(target);
            }
            if (_legacyIds == null)
            {
                return Prefix + path;
            }
            if (!_legacyIds.TryGetValue(path, out string objectId))
            {
                return string.Empty;
            }
            if (string.IsNullOrEmpty(objectId))
            {
                throw new InvalidOperationException("操作回放世界路径重复：" + path);
            }
            return objectId;
        }

        internal string GetPath(Transform target)
        {
            if (_paths.TryGetValue(target, out string path))
            {
                return path;
            }
            Transform parent = target.parent;
            if (!parent || !_indexedParents.Add(parent))
            {
                return string.Empty;
            }
            string parentPath = GetPath(parent);
            if (string.IsNullOrEmpty(parentPath))
            {
                return string.Empty;
            }
            _ordinals.Clear();
            for (int i = 0; i < parent.childCount; i++)
            {
                Add(parent.GetChild(i).gameObject, parentPath);
            }
            return _paths.TryGetValue(target, out path) ? path : string.Empty;
        }

        private void Add(GameObject instance, string parentPath)
        {
            if (GameplaySimulation.IsExcludedWorldObject(instance))
            {
                return;
            }
            string name = instance.name;
            _ordinals.TryGetValue(name, out int ordinal);
            _ordinals[name] = ordinal + 1;
            string segment = Uri.EscapeDataString(name) + ":" + ordinal.ToString(CultureInfo.InvariantCulture);
            _paths[instance.transform] = parentPath.Length == 0 ? segment : parentPath + "/" + segment;
        }
    }

    public static string Create(Transform target)
    {
        return target ? new Index(target.gameObject.scene.GetRootGameObjects()).GetPath(target) : string.Empty;
    }

    internal static string BuildNumericObjectId(Transform target)
    {
        if (!target)
        {
            return string.Empty;
        }
        List<int> indices = new List<int>();
        Transform current = target;
        while (current)
        {
            Transform parent = current.parent;
            if (!parent)
            {
                indices.Add(GetRootIndex(current));
                break;
            }
            indices.Add(current.GetSiblingIndex());
            current = parent;
        }
        indices.Reverse();
        return Prefix + string.Join("/", indices);
    }

    private static int GetRootIndex(Transform root)
    {
        Scene scene = root.gameObject.scene;
        if (!scene.IsValid())
        {
            return 0;
        }
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] && roots[i].transform == root)
            {
                return i;
            }
        }
        return 0;
    }

    public static void CaptureDoors(GameplaySimulationContext simulation, MatchReplayBootstrap bootstrap)
    {
        IReadOnlyList<WorldInteractable> items = WorldInteractable.Items;
        for (int i = 0; i < items.Count; i++)
        {
            WorldInteractable item = items[i];
            if (!item || item.gameObject.scene != simulation.Scene ||
                !item.TryGetInteraction(out DoorRotationInteraction door))
            {
                continue;
            }
            bootstrap.Doors.Add(new MatchReplayDoorState
            {
                ObjectId = simulation.GetObjectId(door.gameObject),
                State = door.CaptureSimulationState()
            });
        }
    }
}
