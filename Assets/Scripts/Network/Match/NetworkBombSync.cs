using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkBombSync : MonoBehaviour
{
    private const float BroadcastInterval = 0.1f;

    private NetworkMgr _manager;
    private float _nextBroadcast;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager == null)
        {
            return;
        }
        _manager.HostPacketReceived += HandleHostPacket;
        _manager.ClientUdpPacketReceived += HandleClientUdp;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.ClientUdpPacketReceived -= HandleClientUdp;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsHost ||
            _manager.State != NetworkState.InMatch ||
            Time.unscaledTime < _nextBroadcast)
        {
            return;
        }
        _nextBroadcast = Time.unscaledTime + BroadcastInterval;
        MatchManager match = MatchManager.Instance;
        if (!match || match.IsNetworkMirror || match.Config == null ||
            !match.Config.Mode || match.Config.Mode.Kind != ModeKind.Bomb)
        {
            return;
        }
        NetBombStateMessage state = BuildState(match);
        _manager.BroadcastUdp(NetMessageId.BombState,
            NetProtocol.EncodeBombState(state));
    }

    public static NetBombStateMessage BuildState(MatchManager match)
    {
        BombRules rules = match ? match.BombRuntime : null;
        BombEntity bomb = rules ? rules.Bomb : null;
        byte state = bomb ? (byte)bomb.State : (byte)255;
        byte carrierSlot = 255;
        if (bomb && bomb.Carrier)
        {
            MatchParticipant carrier = match.GetParticipant(bomb.Carrier);
            if (carrier != null)
            {
                carrierSlot = (byte)carrier.Slot;
            }
        }
        byte siteIndex = 255;
        if (bomb && bomb.PlantedSite)
        {
            siteIndex = (byte)(bomb.PlantedSite.SiteId == "B" ? 1 : 0);
        }
        byte interaction = 0;
        byte interactionSlot = 255;
        float interactionProgress = 0f;
        CollectInteraction(match, ref interaction, ref interactionSlot,
            ref interactionProgress);
        BombEconomyService economy = match
            ? match.GetComponent<BombEconomyService>() : null;
        float buyWindowRemaining = economy ? economy.BuyWindowRemaining : 0f;
        bool buyWindowOpen = economy && economy.IsBuyWindowOpen;
        List<NetBombMoney> money = new List<NetBombMoney>();
        if (economy && match != null)
        {
            IReadOnlyList<MatchParticipant> roster = match.Roster;
            for (int i = 0; i < roster.Count && money.Count < 16; i++)
            {
                MatchParticipant participant = roster[i];
                if (participant == null || !participant.Info)
                {
                    continue;
                }
                BombEconomyService.Account account = economy.Bind(participant);
                if (account != null)
                {
                    money.Add(new NetBombMoney((byte)participant.Slot, account.Money));
                }
            }
        }
        return new NetBombStateMessage(state, carrierSlot, siteIndex,
            bomb ? bomb.transform.position : Vector3.zero,
            bomb ? bomb.FuseRemaining : 0f,
            interactionProgress, interaction, interactionSlot,
            rules ? rules.AttackerTeam : match.BombAttackerTeam,
            rules ? rules.DefenderTeam : match.BombDefenderTeam,
            buyWindowRemaining, buyWindowOpen,
            (byte)Mathf.Min(match.RoundIndex, byte.MaxValue), money);
    }

    private static void CollectInteraction(MatchManager match,
        ref byte interaction, ref byte interactionSlot, ref float progress)
    {
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null || !participant.Info)
            {
                continue;
            }
            BombInteractCtrl ctrl = participant.Info.GetComponent<BombInteractCtrl>();
            if (!ctrl || !ctrl.IsInteracting)
            {
                continue;
            }
            interaction = (byte)ctrl.Interaction;
            interactionSlot = (byte)participant.Slot;
            progress = ctrl.Progress;
            return;
        }
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null ||
            packet.Type != NetMessageId.ShopPurchase ||
            _manager == null || !_manager.IsHost)
        {
            return;
        }
        if (!NetProtocol.TryDecodeShopPurchase(packet.Payload, 0,
            packet.Payload.Length, out string itemId))
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        BombEconomyService economy = match
            ? match.GetComponent<BombEconomyService>() : null;
        if (!economy || !economy.IsBuyWindowOpen)
        {
            return;
        }
        MatchParticipant owner = null;
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant candidate = roster[i];
            if (candidate != null && string.Equals(candidate.ParticipantId,
                participant.ParticipantId, System.StringComparison.Ordinal))
            {
                owner = candidate;
                break;
            }
        }
        if (owner == null || !owner.Info)
        {
            return;
        }
        BombEconomyPlayerCtrl buyer = owner.Info.GetComponent<BombEconomyPlayerCtrl>();
        if (buyer)
        {
            _ = buyer.TryPurchaseAsync(itemId);
        }
    }

    private void HandleClientUdp(NetUdpPacket packet)
    {
        if (packet.Type != NetMessageId.BombState || _manager == null ||
            !_manager.IsClient || _manager.State != NetworkState.InMatch)
        {
            return;
        }
        if (!NetProtocol.TryDecodeBombState(packet.Payload, 0,
            packet.Payload.Length, out NetBombStateMessage state))
        {
            return;
        }
        NetworkBombView.Apply(state);
        MatchManager match = MatchManager.Instance;
        if (match)
        {
            match.ApplyNetworkBombState(state);
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            NetworkBombView.Clear();
        }
    }
}
