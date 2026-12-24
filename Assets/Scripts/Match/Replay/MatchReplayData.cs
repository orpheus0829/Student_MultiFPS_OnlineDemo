using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class MatchReplayActorFrame
{
    public int Slot;
    public int Team = -1;
    public string PlayerName;
    public string ModelId;
    public string WeaponResourceId;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 CameraPosition;
    public Quaternion CameraRotation;
    public float CameraFieldOfView;
    public float HealthNormalized;
    public float AimProgress;
    public float CrosshairSpreadDegrees;
    public int MagazineAmmo;
    public int ReserveAmmo;
    public float ArmorNormalized;
    public float HelmetNormalized;
    public bool HasHelmet;
    public bool IsBombSelected;
    public bool IsBombPlanting;
    public bool IsMeleeActive;
    public float MeleeProgress;
    public bool IsAlive;
    public bool IsThirdPerson;
}

public sealed class MatchReplayBombFrame
{
    public bool Exists;
    public BombEntityState State;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public int CarrierSlot = -1;
    public int DefuserSlot = -1;
}

public sealed class MatchReplayFrame
{
    public double Time;
    public int RoundIndex;
    public MatchState MatchState;
    public int FriendlyScore;
    public int HostileScore;
    public int FriendlyAlive;
    public int HostileAlive;
    public int CompletedRoundCount;
    public int TotalRoundCount;
    public float RoundTimeRemaining;
    public MatchReplayBombFrame Bomb = new MatchReplayBombFrame();
    public List<MatchReplayActorFrame> Actors = new List<MatchReplayActorFrame>();
}

public enum MatchReplayKind
{
    MatchBest,
    PersonalBest
}

[Serializable]
public sealed class MatchReplayClip
{
    public const int CurrentVersion = 25;

    public int Version = CurrentVersion;
    public bool HasAuthoritativeActorStates;
    public string ModeId;
    public string MapId;
    public string SceneResourceId;
    public ModeKind ModeKind;
    public List<ModeConfigItem> RuleSettings = new List<ModeConfigItem>();
    public MatchReplayKind Kind;
    public int HighlightSlot = -1;
    public int HighlightOwnerSlot = -1;
    public string HighlightPlayerName;
    public int FinalKills;
    public int FinalDeaths;
    public int FinalAssists;
    public float HighlightScore;
    public double StartTime;
    public double PeakTime;
    public double EndTime;
    public List<MatchReplayBootstrap> Bootstraps = new List<MatchReplayBootstrap>();
    public MatchReplayInstructionStream Instructions = new MatchReplayInstructionStream();

    public string Title
    {
        get { return GetTitle(Kind); }
    }

    public static string GetTitle(MatchReplayKind kind)
    {
        return kind == MatchReplayKind.PersonalBest ? "亮眼表现" : "全场最佳";
    }

    public float Duration
    {
        get { return Mathf.Max(0f, (float)(EndTime - StartTime)); }
    }

    public bool IsValid
    {
        get
        {
            return Version == CurrentVersion && HighlightSlot >= 0 &&
                HighlightOwnerSlot >= 0 && Bootstraps != null && Bootstraps.Count > 0 &&
                Instructions != null && Instructions.Count > 1 && EndTime > StartTime;
        }
    }

    public bool TryUpgradeForPlayback()
    {
        if (Version == CurrentVersion) return IsValid;
        if (Version >= 23 && Version <= 25)
        {
            Version = CurrentVersion;
            return IsValid;
        }
        if (Version != 22 || Instructions == null || Bootstraps == null) return false;
        MatchReplayInstructionStream upgraded = new MatchReplayInstructionStream();
        foreach (MatchReplayInstruction instruction in Instructions)
        {
            if (instruction.Kind == MatchReplayInstructionKind.Step &&
                instruction.Step != null && instruction.Step.TargetId != null &&
                instruction.Step.TargetId.EndsWith("|BulletImpactCtrl", StringComparison.Ordinal)) continue;
            if (instruction.Kind == MatchReplayInstructionKind.AsyncContinuation &&
                !string.IsNullOrEmpty(instruction.ContinuationId) &&
                Uri.UnescapeDataString(instruction.ContinuationId).Contains("|BulletImpactCtrl|BulletImpactCtrl.await.")) continue;
            upgraded.Add(instruction);
        }
        foreach (MatchReplayBootstrap bootstrap in Bootstraps)
        {
            bootstrap?.ContinuationSequences?.RemoveAll(sequence => sequence != null &&
                sequence.Source != null && sequence.Source.Contains("|BulletImpactCtrl|BulletImpactCtrl.await."));
        }
        Instructions = upgraded;
        Version = CurrentVersion;
        return IsValid;
    }
}

public interface IMatchReplayTransport
{
    void Publish(MatchReplayClip clip);
    bool TryGetAuthoritativeClip(out MatchReplayClip clip);
}

public sealed class LocalMatchReplayTransport : IMatchReplayTransport
{
    private MatchReplayClip _clip;

    public void Publish(MatchReplayClip clip)
    {
        _clip = clip;
    }

    public bool TryGetAuthoritativeClip(out MatchReplayClip clip)
    {
        clip = _clip;
        return clip != null && clip.IsValid;
    }
}

