using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerControlAuthorityCtrl : MonoBehaviour
{
    private static readonly List<PlayerControlAuthorityCtrl> Active =
        new List<PlayerControlAuthorityCtrl>();

    [Header("控制权")]
    [SerializeField, InspectorName("初始控制者")]
    private PlayerControlAuthority _initialAuthority = PlayerControlAuthority.LocalPlayer;

    private PlayerControlAuthority _authority;

    public PlayerControlAuthority Authority
    {
        get { return _authority; }
    }

    public bool IsLocallyControlled
    {
        get { return _authority == PlayerControlAuthority.LocalPlayer; }
    }

    public bool IsAIControlled
    {
        get { return _authority == PlayerControlAuthority.AI; }
    }

    public event Action<PlayerControlAuthority> AuthorityChanged;

    private void Awake()
    {
        _authority = _initialAuthority;
    }

    private void OnEnable()
    {
        if (!Active.Contains(this))
        {
            Active.Add(this);
        }
    }

    private void OnDisable()
    {
        Active.Remove(this);
    }

    public void SetAuthority(PlayerControlAuthority authority)
    {
        if (_authority == authority)
        {
            return;
        }

        _authority = authority;
        GameplaySimulation.RecordOperation(this, new GameplayOperation
        {
            Kind = GameplayOperationKind.Authority,
            IntValue = (int)authority
        });
        AuthorityChanged?.Invoke(authority);
    }

    public static bool TryGetLocal(out PlayerControlAuthorityCtrl authority)
    {
        for (int i = 0; i < Active.Count; i++)
        {
            PlayerControlAuthorityCtrl candidate = Active[i];
            if (candidate && candidate.IsLocallyControlled)
            {
                authority = candidate;
                return true;
            }
        }

        authority = null;
        return false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Active.Clear();
    }
}
