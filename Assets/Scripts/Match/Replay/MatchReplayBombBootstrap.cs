using System;
using UnityEngine;

[Serializable]
public sealed class MatchReplayBombBootstrap
{
    public bool HasBomb;
    public bool RoundActive;
    public int AttackerTeam;
    public int DefenderTeam;
    public string RulesObjectId = "service.bomb";
    public string BombObjectId;
    public string CarrierObjectId;
    public string PlanterObjectId;
    public string SiteObjectId;
    public BombEntityState State;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 WorldScale;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;
    public float FuseRemaining;
    public float LightPulsePhase;
    public bool FuseRunning;
    public bool HasBeenDropped;

    public static MatchReplayBombBootstrap Capture(BombRules rules, GameplaySimulationContext context)
    {
        if (!rules || context == null)
        {
            return null;
        }
        context.RegisterObject("service.bomb", rules.gameObject);
        MatchReplayBombBootstrap state = new MatchReplayBombBootstrap
        {
            RoundActive = rules.IsRoundActive,
            AttackerTeam = rules.AttackerTeam,
            DefenderTeam = rules.DefenderTeam,
            HasBomb = rules.Bomb,
            PlanterObjectId = rules.Planter ? context.GetObjectId(rules.Planter.gameObject) : string.Empty
        };
        if (rules.Bomb)
        {
            state.BombObjectId = context.GetObjectId(rules.Bomb.gameObject);
            rules.Bomb.CaptureSimulationState(state, context);
        }
        return state;
    }
}
