using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

public static class GunDemoSignalCliCommands
{
    [CliGroupCommand("gundemo", "检查信号轮盘、快捷识别与 AI 反应资产", Name = "inspect_signals",
        Tags = new[] { "gundemo/signals" })]
    public static object InspectSignals()
    {
        SignalCatalogSO catalog = AssetDatabase.LoadAssetAtPath<SignalCatalogSO>("Assets/SO/Signals/SignalCatalog.asset");
        List<string> problems = new List<string>();
        List<object> options = new List<object>();
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        int wheelCount = 0;
        if (!catalog)
        {
            problems.Add("缺少统一信号数据盒");
        }
        else
        {
            for (int i = 0; i < catalog.Signals.Count; i++)
            {
                SignalDefinition signal = catalog.Signals[i];
                if (signal == null || string.IsNullOrWhiteSpace(signal.Id) || !ids.Add(signal.Id))
                {
                    problems.Add("信号 ID 为空或重复，索引 " + i);
                    continue;
                }
                if (signal.ShowInWheel)
                {
                    wheelCount++;
                }
                if (signal.QuickPriority > 0 && !signal.ShowInWheel)
                {
                    problems.Add(signal.Id + " 已退出轮盘，单点将不会使用它");
                }
                List<string> reactions = new List<string>();
                for (int j = 0; j < signal.Reactions.Count; j++)
                {
                    SignalReactionSO reaction = signal.Reactions[j];
                    if (!reaction || !(reaction is ISignalReaction) ||
                        !AssetDatabase.Contains(reaction))
                    {
                        problems.Add(signal.Id + " 的 AI 反应不是有效的接口 SO 资产，索引 " + j);
                        continue;
                    }
                    string path = AssetDatabase.GetAssetPath(reaction);
                    if (path.StartsWith("Assets/source_unselected/", StringComparison.OrdinalIgnoreCase))
                    {
                        problems.Add(signal.Id + " 的 AI 反应仍在候选目录");
                    }
                    reactions.Add(path);
                }
                options.Add(new { signal.Id, signal.Label, signal.ShowInWheel, signal.QuickPriority,
                    signal.TargetKind, signal.RecognitionRadius, signal.Range, signal.Duration,
                    Reactions = reactions });
            }
            SignalDefinition fallback = catalog.Find(catalog.QuickFallbackId);
            if (fallback == null || !fallback.ShowInWheel)
            {
                problems.Add("单点兜底没有指向轮盘已有选项");
            }
        }
        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Signals/SignalView.prefab");
        if (view)
        {
            Transform[] nodes = view.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].name == "当前选项" || nodes[i].name == "操作提示")
                {
                    problems.Add("轮盘仍有介绍文字节点：" + nodes[i].name);
                }
            }
        }
        List<object> receivers = new List<object>();
        for (int i = 0; i < AIPlayerCtrl.All.Count; i++)
        {
            AIPlayerCtrl ai = AIPlayerCtrl.All[i];
            if (ai)
            {
                receivers.Add(new { ai.name, ai.CanReceiveSignals, ai.SignalDecisionCount });
            }
        }
        MatchReplayClip clip = MatchManager.Current ? MatchManager.Current.BestReplayClip : null;
        int signalOperations = 0;
        if (clip != null)
        {
            for (int i = 0; i < clip.Instructions.Count; i++)
            {
                MatchReplayInstruction instruction = clip.Instructions[i];
                if (instruction.Kind == MatchReplayInstructionKind.Operation &&
                    instruction.Operation.Kind == GameplayOperationKind.Signal)
                {
                    signalOperations++;
                }
            }
        }
        return new { Passed = problems.Count == 0, WheelCount = wheelCount, Options = options,
            AIReceivers = receivers,
            Replay = new { Version = MatchReplayClip.CurrentVersion, HasClip = clip != null,
                SignalOperations = signalOperations }, Problems = problems };
    }
}
