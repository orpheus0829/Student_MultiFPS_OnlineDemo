using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.Profiling;
using Unity.Profiling;
using Stopwatch = System.Diagnostics.Stopwatch;

[InitializeOnLoad]
public static class CombatResourceMonitor
{
    private const string EnabledKey = "GunDemo.CombatResourceMonitor.Enabled";
    private const double HitchThresholdMilliseconds = 50d;
    private const int MaximumHitches = 25;
    private const double SnapshotInterval = 15d;

    private sealed class Metric
    {
        public readonly string Name;
        public readonly string Label;
        public readonly ProfilerCategory Category;
        public readonly string Unit;
        public ProfilerRecorder Recorder;
        public long Current;
        public long Maximum;
        public double Total;
        public int Samples;

        public Metric(string name, string label, ProfilerCategory category, string unit = "ms")
        {
            Name = name;
            Label = label;
            Category = category;
            Unit = unit;
        }
    }

    private sealed class ResourceCost
    {
        public int Count;
        public int Failures;
        public int InRoundCount;
        public double TotalMilliseconds;
        public double MaximumMilliseconds;
    }

    private readonly struct Hitch
    {
        public readonly double Milliseconds;
        public readonly string Description;

        public Hitch(double milliseconds, string description)
        {
            Milliseconds = milliseconds;
            Description = description;
        }
    }

    private static readonly Metric[] Metrics =
    {
        new Metric("Main Thread", "主线程", ProfilerCategory.Internal),
        new Metric("Render Thread", "渲染线程", ProfilerCategory.Internal),
        new Metric("GC.Collect", "垃圾回收", ProfilerCategory.Memory),
        new Metric("Physics.Simulate", "物理模拟", ProfilerCategory.Physics),
        new Metric("Animator.Update", "动画更新", ProfilerCategory.Animation),
        new Metric("Gfx.WaitForPresentOnGfxThread", "画面提交等待", ProfilerCategory.Render),
        new Metric("WaitForTargetFPS", "帧率限制等待", ProfilerCategory.Internal),
        new Metric("GunDemo.ObjectPool.Instantiate", "对象池创建实例", ProfilerCategory.Scripts),
        new Metric("GunDemo.ObjectPool.Warmup", "对象池预热", ProfilerCategory.Scripts),
        new Metric("GunDemo.ObjectPool.Spawn", "对象池取用及激活", ProfilerCategory.Scripts),
        new Metric("GunDemo.MatchPrewarm.PoolWarmup", "比赛分批预热", ProfilerCategory.Scripts),
        new Metric("GunDemo.ResourceMgr.LoadRequest", "发起资源加载", ProfilerCategory.Scripts),
        new Metric("GunDemo.MatchReplay.CaptureAnchor", "回放动作起点", ProfilerCategory.Scripts),
        new Metric("GunDemo.MatchReplay.CreateClip", "回放事件归并与截取", ProfilerCategory.Scripts),
        new Metric("GunDemo.AI.ThrowableAim", "人机投掷弹道搜索", ProfilerCategory.Scripts),
        new Metric("GunDemo.IncendiaryFlame.Update", "火焰更新", ProfilerCategory.Scripts),
        new Metric("GunDemo.IncendiaryFlame.Spawn", "火焰蔓延生成", ProfilerCategory.Scripts),
        new Metric("GunDemo.IncendiaryFlame.GroundCheck", "火焰地面射线", ProfilerCategory.Scripts),
        new Metric("GC Allocated In Frame", "每帧托管分配", ProfilerCategory.Memory, "bytes"),
        new Metric("Texture Memory", "纹理内存", ProfilerCategory.Memory, "bytes"),
        new Metric("Mesh Memory", "网格内存", ProfilerCategory.Memory, "bytes"),
        new Metric("Audio Used Memory", "音频内存", ProfilerCategory.Memory, "bytes"),
        new Metric("Draw Calls Count", "绘制调用", ProfilerCategory.Render, "count"),
        new Metric("Batches Count", "渲染批次", ProfilerCategory.Render, "count"),
        new Metric("SetPass Calls Count", "材质通道切换", ProfilerCategory.Render, "count"),
        new Metric("Triangles Count", "渲染三角形", ProfilerCategory.Render, "count")
    };

    private static readonly List<Hitch> Hitches = new List<Hitch>(MaximumHitches);
    private static readonly List<string> Snapshots = new List<string>(40);
    private static readonly Dictionary<string, ResourceCost> Loads = new Dictionary<string, ResourceCost>();
    private static readonly Dictionary<string, ResourceCost> Creations = new Dictionary<string, ResourceCost>();
    private static bool _collecting;
    private static bool _active;
    private static long _lastTimestamp;
    private static long _startedAt;
    private static double _nextSnapshot;
    private static double _maximumFrameMilliseconds;
    private static double _totalFrameMilliseconds;
    private static double _monitorMilliseconds;
    private static double _maximumMonitorMilliseconds;
    private static int _sampledFrames;
    private static int _hitchCount;
    private static int _lastFrame = -1;
    private static int _lastGc0;
    private static int _lastGc1;
    private static int _lastGc2;
    private static int _gc0;
    private static int _gc1;
    private static int _gc2;

    static CombatResourceMonitor()
    {
        EditorApplication.playModeStateChanged += HandlePlayModeChanged;
        EditorApplication.pauseStateChanged += HandlePauseChanged;
        AssemblyReloadEvents.beforeAssemblyReload += HandleBeforeReload;
        EditorApplication.delayCall += ResumeCollection;
    }

    public static bool IsEnabled { get { return EditorPrefs.GetBool(EnabledKey, false); } }
    public static bool IsActive { get { return _active; } }

    public static void SetEnabled(bool enabled)
    {
        EditorPrefs.SetBool(EnabledKey, enabled);
        if (enabled)
        {
            ResumeCollection();
        }
        else
        {
            FinishAndReport("关闭资源监测");
        }
    }

    private static void ResumeCollection()
    {
        if (_collecting || !IsEnabled || !EditorApplication.isPlaying) return;
        _collecting = true;
        _lastTimestamp = Stopwatch.GetTimestamp();
        _lastFrame = -1;
        foreach (Metric metric in Metrics)
        {
            metric.Current = metric.Maximum = 0;
            metric.Total = 0;
            metric.Samples = 0;
            try
            {
                if (metric.Name.StartsWith("GunDemo.", StringComparison.Ordinal))
                {
                    _ = new ProfilerMarker(metric.Category, metric.Name);
                }
                metric.Recorder = ProfilerRecorder.StartNew(metric.Category, metric.Name, 1,
                    ProfilerRecorderOptions.StartImmediately |
                    ProfilerRecorderOptions.WrapAroundWhenCapacityReached |
                    ProfilerRecorderOptions.SumAllSamplesInFrame);
            }
            catch (Exception)
            {
                metric.Recorder = default;
            }
        }
        ResourceMgr.AssetLoadCompleted += HandleAssetLoad;
        ObjectPool.InstanceCreated += HandleInstanceCreated;
        PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
        RemoveMonitorLoop(ref loop);
        List<PlayerLoopSystem> children = new List<PlayerLoopSystem>(loop.subSystemList);
        children.Add(new PlayerLoopSystem { type = typeof(CombatResourceMonitor), updateDelegate = SampleFrame });
        loop.subSystemList = children.ToArray();
        PlayerLoop.SetPlayerLoop(loop);
    }

    private static bool TryBeginMatch()
    {
        if (_active) return true;
        MatchManager match = MatchManager.Current;
        if (!match || match.State == MatchState.Idle) return false;
        _active = true;
        _startedAt = Stopwatch.GetTimestamp();
        _nextSnapshot = 0;
        _maximumFrameMilliseconds = _totalFrameMilliseconds = 0;
        _monitorMilliseconds = _maximumMonitorMilliseconds = 0;
        _sampledFrames = _hitchCount = 0;
        _gc0 = _gc1 = _gc2 = 0;
        _lastGc0 = GC.CollectionCount(0);
        _lastGc1 = GC.CollectionCount(1);
        _lastGc2 = GC.CollectionCount(2);
        Hitches.Clear();
        Snapshots.Clear();
        Loads.Clear();
        Creations.Clear();
        Debug.Log("[战斗资源监测] 已开始采集比赛。停止 Play Mode 后会输出卡顿、资源、对象池和关键脚本耗时。");
        return true;
    }

    private static void SampleFrame()
    {
        long now = Stopwatch.GetTimestamp();
        double frameMilliseconds = _lastTimestamp == 0 ? 0 : ElapsedMilliseconds(_lastTimestamp, now);
        _lastTimestamp = now;
        if (!_collecting || !EditorApplication.isPlaying || EditorApplication.isPaused ||
            Time.frameCount == _lastFrame || !TryBeginMatch()) return;
        _lastFrame = Time.frameCount;
        _sampledFrames++;
        _totalFrameMilliseconds += frameMilliseconds;
        _maximumFrameMilliseconds = Math.Max(_maximumFrameMilliseconds, frameMilliseconds);
        foreach (Metric metric in Metrics)
        {
            metric.Current = metric.Recorder.Valid && metric.Recorder.Count > 0
                ? metric.Recorder.LastValue : 0;
            if (!metric.Recorder.Valid || metric.Recorder.Count == 0) continue;
            metric.Samples++;
            metric.Total += metric.Current;
            metric.Maximum = Math.Max(metric.Maximum, metric.Current);
        }
        int gc0 = GC.CollectionCount(0);
        int gc1 = GC.CollectionCount(1);
        int gc2 = GC.CollectionCount(2);
        int delta0 = gc0 - _lastGc0;
        int delta1 = gc1 - _lastGc1;
        int delta2 = gc2 - _lastGc2;
        _gc0 += delta0;
        _gc1 += delta1;
        _gc2 += delta2;
        _lastGc0 = gc0;
        _lastGc1 = gc1;
        _lastGc2 = gc2;
        MatchManager match = MatchManager.Current;
        if (frameMilliseconds >= HitchThresholdMilliseconds)
        {
            _hitchCount++;
            RecordHitch(match, frameMilliseconds, delta0, delta1, delta2);
        }
        double elapsed = ElapsedMilliseconds(_startedAt, now) / 1000d;
        if (elapsed >= _nextSnapshot)
        {
            _nextSnapshot = elapsed + SnapshotInterval;
            CaptureSnapshot(match, elapsed);
        }
        double overhead = ElapsedMilliseconds(now, Stopwatch.GetTimestamp());
        _monitorMilliseconds += overhead;
        _maximumMonitorMilliseconds = Math.Max(_maximumMonitorMilliseconds, overhead);
    }

    private static string MatchStage(MatchManager match)
    {
        if (!match) return "比赛已卸载";
        MatchPrewarmSystem prewarm = match.GetComponent<MatchPrewarmSystem>();
        return match.State + (prewarm && prewarm.IsPreparing ? " / " + prewarm.CurrentStage : string.Empty);
    }

    private static void CaptureSnapshot(MatchManager match, double elapsed)
    {
        if (Snapshots.Count == 40) Snapshots.RemoveAt(0);
        ObjectPool pool = ObjectPool.Existing;
        ResourceMgr resources = ResourceMgr.Existing;
        Snapshots.Add(string.Format(
            "{0:0.0}s，{1}，Unity 已用/保留内存 {2:0.0}/{3:0.0} MB，托管已用 {4:0.0} MB，已登记加载 {5} 项，资源实例 {6} 个，对象池 {7} 类，空闲 {8} 个",
            elapsed, MatchStage(match), Profiler.GetTotalAllocatedMemoryLong() / 1048576d,
            Profiler.GetTotalReservedMemoryLong() / 1048576d, Profiler.GetMonoUsedSizeLong() / 1048576d,
            resources ? resources.LoadedResourceCount : 0, resources ? resources.TrackedInstanceCount : 0,
            pool ? pool.BucketCount : 0, pool ? pool.TotalIdleCount : 0));
    }

    private static void RecordHitch(MatchManager match, double milliseconds, int gc0, int gc1, int gc2)
    {
        int replace = Hitches.Count;
        if (replace == MaximumHitches)
        {
            replace = 0;
            for (int i = 1; i < Hitches.Count; i++)
                if (Hitches[i].Milliseconds < Hitches[replace].Milliseconds) replace = i;
            if (milliseconds <= Hitches[replace].Milliseconds) return;
        }
        StringBuilder description = new StringBuilder();
        description.AppendFormat("帧 {0}，{1:0.0} ms，{2}，编辑器焦点 {3}，GC 增量 {4}/{5}/{6}",
            Time.frameCount, milliseconds, MatchStage(match), Application.isFocused, gc0, gc1, gc2);
        foreach (Metric metric in Metrics)
        {
            if (metric.Unit == "ms" && metric.Current >= 1000000)
                description.AppendFormat("，{0} {1:0.00} ms", metric.Label, metric.Current / 1000000d);
            if (metric.Name == "GC Allocated In Frame")
                description.AppendFormat("，托管分配 {0:0.0} KB", metric.Current / 1024d);
        }
        Hitch hitch = new Hitch(milliseconds, description.ToString());
        if (replace == Hitches.Count) Hitches.Add(hitch);
        else Hitches[replace] = hitch;
    }

    private static void HandleAssetLoad(string resourceId, double milliseconds, bool success)
    {
        if (!_collecting || !TryBeginMatch()) return;
        AddCost(Loads, resourceId, milliseconds, success);
    }

    private static void HandleInstanceCreated(string prefabName, double milliseconds, bool forWarmup)
    {
        if (!_collecting || !TryBeginMatch()) return;
        AddCost(Creations, prefabName + (forWarmup ? "（预热）" : "（池空临时创建）"), milliseconds, true);
    }

    private static void AddCost(Dictionary<string, ResourceCost> costs, string key, double milliseconds, bool success)
    {
        if (!costs.TryGetValue(key, out ResourceCost cost))
        {
            cost = new ResourceCost();
            costs.Add(key, cost);
        }
        cost.Count++;
        if (!success) cost.Failures++;
        if (MatchManager.Current && MatchManager.Current.State == MatchState.InRound) cost.InRoundCount++;
        cost.TotalMilliseconds += milliseconds;
        cost.MaximumMilliseconds = Math.Max(cost.MaximumMilliseconds, milliseconds);
    }

    private static void HandlePlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode) ResumeCollection();
        if (state == PlayModeStateChange.ExitingPlayMode) FinishAndReport("停止 Play Mode");
    }

    private static void HandlePauseChanged(PauseState state)
    {
        _lastTimestamp = 0;
    }

    private static void HandleBeforeReload()
    {
        FinishAndReport("脚本重编译，保留已采集结果");
    }

    private static void FinishAndReport(string reason)
    {
        StopCollection();
        if (!_active) return;
        _active = false;
        CaptureSnapshot(MatchManager.Current, ElapsedMilliseconds(_startedAt, Stopwatch.GetTimestamp()) / 1000d);
        StringBuilder report = new StringBuilder();
        report.AppendLine("[战斗资源监测] " + reason);
        report.AppendFormat("采样 {0} 帧，平均帧间隔 {1:0.00} ms，慢于 {2:0} ms 共 {3} 帧，最长 {4:0.00} ms。" + Environment.NewLine,
            _sampledFrames, _sampledFrames > 0 ? _totalFrameMilliseconds / _sampledFrames : 0,
            HitchThresholdMilliseconds, _hitchCount, _maximumFrameMilliseconds);
        report.AppendFormat("GC 增量 {0}/{1}/{2}，监测每帧平均/最大开销 {3:0.000}/{4:0.000} ms。" + Environment.NewLine,
            _gc0, _gc1, _gc2, _sampledFrames > 0 ? _monitorMilliseconds / _sampledFrames : 0, _maximumMonitorMilliseconds);
        report.AppendLine("资源与内存快照");
        foreach (string snapshot in Snapshots) report.AppendLine("  " + snapshot);
        report.AppendLine("关键采样点，平均/峰值。嵌套采样点耗时会互相包含，计数器对应最近完成的帧。");
        foreach (Metric metric in Metrics)
        {
            if (metric.Samples == 0)
            {
                report.AppendLine("  " + metric.Label + "，本次未取得采样");
                continue;
            }
            double scale = metric.Unit == "ms" ? 1000000d : metric.Unit == "bytes" ? 1048576d : 1d;
            string unit = metric.Unit == "bytes" ? "MB" : metric.Unit == "count" ? "" : "ms";
            report.AppendFormat("  {0}，{1:0.000}/{2:0.000} {3}" + Environment.NewLine, metric.Label,
                metric.Total / metric.Samples / scale, metric.Maximum / scale, unit);
        }
        AppendResourceCosts(report, "地址资源加载等待，按最长耗时排序，包含异步等待时间", Loads);
        AppendResourceCosts(report, "对象池实例创建，按最长耗时排序", Creations);
        report.AppendLine("最慢的 " + Hitches.Count + " 帧");
        Hitches.Sort((first, second) => second.Milliseconds.CompareTo(first.Milliseconds));
        foreach (Hitch hitch in Hitches) report.AppendLine("  " + hitch.Description);
        if (Hitches.Count == 0) report.AppendLine("  本次未超过慢帧阈值。");
        SessionState.SetString("GunDemo.CombatResourceMonitor.LastReport", report.ToString());
        Debug.Log(report.ToString());
    }

    private static void AppendResourceCosts(StringBuilder report, string label, Dictionary<string, ResourceCost> costs)
    {
        report.AppendLine(label);
        List<KeyValuePair<string, ResourceCost>> ordered = new List<KeyValuePair<string, ResourceCost>>(costs);
        ordered.Sort((first, second) => second.Value.MaximumMilliseconds.CompareTo(first.Value.MaximumMilliseconds));
        for (int i = 0; i < Math.Min(20, ordered.Count); i++)
        {
            ResourceCost cost = ordered[i].Value;
            report.AppendFormat("  {0}，{1} 次（实战 {2} 次），累计/最长 {3:0.00}/{4:0.00} ms，失败 {5} 次" + Environment.NewLine,
                ordered[i].Key, cost.Count, cost.InRoundCount, cost.TotalMilliseconds, cost.MaximumMilliseconds, cost.Failures);
        }
    }

    private static void StopCollection()
    {
        _collecting = false;
        ResourceMgr.AssetLoadCompleted -= HandleAssetLoad;
        ObjectPool.InstanceCreated -= HandleInstanceCreated;
        foreach (Metric metric in Metrics)
        {
            if (metric.Recorder.Valid) metric.Recorder.Dispose();
            metric.Recorder = default;
        }
        PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
        if (RemoveMonitorLoop(ref loop)) PlayerLoop.SetPlayerLoop(loop);
        _lastTimestamp = 0;
    }

    private static bool RemoveMonitorLoop(ref PlayerLoopSystem loop)
    {
        if (loop.subSystemList == null) return false;
        bool changed = false;
        List<PlayerLoopSystem> children = new List<PlayerLoopSystem>(loop.subSystemList.Length);
        foreach (PlayerLoopSystem original in loop.subSystemList)
        {
            PlayerLoopSystem child = original;
            if (child.type == typeof(CombatResourceMonitor))
            {
                changed = true;
                continue;
            }
            changed |= RemoveMonitorLoop(ref child);
            children.Add(child);
        }
        if (changed) loop.subSystemList = children.ToArray();
        return changed;
    }

    private static double ElapsedMilliseconds(long start, long end)
    {
        return (end - start) * 1000d / Stopwatch.Frequency;
    }
}
