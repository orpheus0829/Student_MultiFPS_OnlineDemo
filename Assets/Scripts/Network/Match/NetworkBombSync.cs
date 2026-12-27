using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkBombSync : MonoBehaviour
{
    private const float BroadcastInterval = 0.1f;
    private const float EconomyInterval = 0.25f;

    private NetworkMgr _manager;
    private BombRules _rules;
    private BombEconomyService _economy;
    private BombEntity _mirrorBomb;
    private BombInteractCtrl _mirrorCarrierInteraction;
    private int _mirrorCarrierSlot = -1;
    private PlayerWeaponInventoryCtrl _localBombSlotInventory;
    private bool _mirrorLoading;
    private int _mirrorGeneration;
    private NetBombStateMessage _pendingMirrorState;
    private readonly Dictionary<int, NetEconomyUpdateMessage> _economySignatures =
        new Dictionary<int, NetEconomyUpdateMessage>();
    private float _nextBroadcast;
    private float _nextEconomy;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager == null)
        {
            return;
        }
        _manager.HostPacketReceived += HandleHostPacket;
        _manager.ClientPacketReceived += HandleClientPacket;
        _manager.ClientUdpPacketReceived += HandleClientUdp;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.ClientPacketReceived -= HandleClientPacket;
            _manager.ClientUdpPacketReceived -= HandleClientUdp;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        UnbindRules();
        ClearBombMirror();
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
            UnbindRules();
            return;
        }
        EnsureRulesBound(match);
        NetBombStateMessage state = BuildState(match);
        _manager.BroadcastUdp(NetMessageId.BombState,
            NetProtocol.EncodeBombState(state));
        BroadcastEconomy(match);
    }

    public static NetBombStateMessage BuildState(MatchManager match)
    {
        BombRules rules = match ? match.BombRuntime : null;
        BombEntity bomb = rules ? rules.Bomb : null;
        byte state = bomb ? (byte)bomb.State : (byte)255;
        byte carrierSlot = 255;
        bool carrierSelected = false;
        if (bomb && bomb.Carrier)
        {
            MatchParticipant carrier = match.GetParticipant(bomb.Carrier);
            if (carrier != null)
            {
                carrierSlot = (byte)carrier.Slot;
                PlayerWeaponInventoryCtrl carrierInventory =
                    bomb.Carrier.GetComponent<PlayerWeaponInventoryCtrl>();
                carrierSelected = carrierInventory && carrierInventory.IsBombSelected;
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
            bomb ? bomb.transform.rotation : Quaternion.identity,
            bomb ? bomb.FuseRemaining : 0f,
            interactionProgress, interaction, interactionSlot,
            rules ? rules.AttackerTeam : match.BombAttackerTeam,
            rules ? rules.DefenderTeam : match.BombDefenderTeam,
            buyWindowRemaining, buyWindowOpen,
            (byte)Mathf.Min(match.RoundIndex, byte.MaxValue), money,
            carrierSelected);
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

    private void EnsureRulesBound(MatchManager match)
    {
        BombRules rules = match.BombRuntime;
        if (rules != _rules)
        {
            UnbindRules();
            _rules = rules;
            if (_rules)
            {
                _rules.BombSpawned += HandleBombSpawned;
                _rules.BombPlanted += HandleBombPlanted;
                _rules.BombDefused += HandleBombDefused;
                _rules.BombExploded += HandleBombExploded;
                _rules.RoundWon += HandleRoundWon;
            }
        }
        _economy = match.GetComponent<BombEconomyService>();
    }

    private void UnbindRules()
    {
        if (_rules)
        {
            _rules.BombSpawned -= HandleBombSpawned;
            _rules.BombPlanted -= HandleBombPlanted;
            _rules.BombDefused -= HandleBombDefused;
            _rules.BombExploded -= HandleBombExploded;
            _rules.RoundWon -= HandleRoundWon;
        }
        _rules = null;
        _economy = null;
        _economySignatures.Clear();
    }

    private void BroadcastEconomy(MatchManager match)
    {
        if (!_economy || Time.unscaledTime < _nextEconomy)
        {
            return;
        }
        _nextEconomy = Time.unscaledTime + EconomyInterval;
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null || !participant.Info)
            {
                continue;
            }
            BombEconomyService.Account account = _economy.Bind(participant);
            if (account == null)
            {
                continue;
            }
            PlayerArmorCtrl armor = participant.Info.GetComponent<PlayerArmorCtrl>();
            float armorValue = armor ? armor.Armor : 0f;
            bool helmet = armor && armor.HasHelmet;
            float helmetDurability = armor ? armor.HelmetDurability : 0f;
            if (_economySignatures.TryGetValue(participant.Slot,
                    out NetEconomyUpdateMessage previous) &&
                previous.Money == account.Money &&
                Mathf.Approximately(previous.Armor, armorValue) &&
                previous.Helmet == helmet &&
                Mathf.Approximately(previous.HelmetDurability, helmetDurability))
            {
                continue;
            }
            NetEconomyUpdateMessage update = new NetEconomyUpdateMessage(
                (byte)participant.Slot, account.Money, armorValue, helmet, helmetDurability);
            _economySignatures[participant.Slot] = update;
            if (_manager != null)
            {
                _manager.BroadcastToParticipants(NetMessageId.EconomyUpdate,
                    NetProtocol.EncodeEconomyUpdate(update));
            }
        }
    }

    private void HandleBombSpawned(BombEntity bomb)
    {
        PublishBombEvent(NetBombEventKind.Spawned, 255, 255, 0);
    }

    private void HandleBombPlanted(PlayerInfo planter, BombSite site)
    {
        byte siteIndex = (byte)(site != null && site.SiteId == "B" ? 1 : 0);
        PublishBombEvent(NetBombEventKind.Planted, ResolveSlot(planter),
            siteIndex, 0);
    }

    private void HandleBombDefused(PlayerInfo defuser)
    {
        PublishBombEvent(NetBombEventKind.Defused, ResolveSlot(defuser), 255, 0);
    }

    private void HandleBombExploded()
    {
        PublishBombEvent(NetBombEventKind.Exploded, 255, 255, 0);
    }

    private void HandleRoundWon(int winningTeam)
    {
        PublishBombEvent(NetBombEventKind.RoundWon, 255, 255, winningTeam);
    }

    private static byte ResolveSlot(PlayerInfo info)
    {
        MatchManager match = MatchManager.Instance;
        MatchParticipant participant = match ? match.GetParticipant(info) : null;
        return participant != null ? (byte)participant.Slot : (byte)255;
    }

    private void PublishBombEvent(NetBombEventKind kind, byte slot,
        byte siteIndex, int winningTeam)
    {
        if (_manager == null || !_manager.IsHost)
        {
            return;
        }
        NetBombEventMessage message = new NetBombEventMessage(
            (byte)kind, slot, siteIndex, winningTeam);
        _manager.BroadcastToParticipants(NetMessageId.BombEvent,
            NetProtocol.EncodeBombEvent(message));
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null || _manager == null || !_manager.IsHost)
        {
            return;
        }
        if (packet.Type == NetMessageId.InteractRequest)
        {
            HandleInteractRequest(participant, packet);
            return;
        }
        if (packet.Type != NetMessageId.ShopPurchase)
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

    private void HandleInteractRequest(NetworkParticipant participant, NetPacket packet)
    {
        if (!NetProtocol.TryDecodeInteractRequest(packet.Payload, 0,
            packet.Payload.Length, out bool active))
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        if (!match || match.IsNetworkMirror)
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
        BombInteractCtrl ctrl = owner.Info.GetComponent<BombInteractCtrl>();
        if (!ctrl)
        {
            BombRules rules = match.BombRuntime;
            if (rules)
            {
                rules.RegisterPlayer(owner.Info);
                ctrl = owner.Info.GetComponent<BombInteractCtrl>();
            }
        }
        if (!ctrl)
        {
            return;
        }
        if (active)
        {
            ctrl.TryBeginDefuse();
        }
        else if (ctrl.Interaction == BombInteractionType.Defuse)
        {
            ctrl.CancelInteraction();
        }
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || _manager == null || !_manager.IsClient ||
            _manager.State != NetworkState.InMatch)
        {
            return;
        }
        if (packet.Type == NetMessageId.BombEvent)
        {
            if (!NetProtocol.TryDecodeBombEvent(packet.Payload, 0,
                packet.Payload.Length, out NetBombEventMessage message))
            {
                return;
            }
            MatchManager match = MatchManager.Instance;
            if (match)
            {
                match.ApplyNetworkBombEvent(message);
            }
            ApplyClientBombEvent(message);
            return;
        }
        if (packet.Type == NetMessageId.EconomyUpdate)
        {
            if (NetProtocol.TryDecodeEconomyUpdate(packet.Payload, 0,
                packet.Payload.Length, out NetEconomyUpdateMessage update))
            {
                NetworkBombView.ApplyEconomy(update);
            }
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
        ApplyClientBombState(state, match);
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            NetworkBombView.Clear();
            UnbindRules();
            ClearBombMirror();
        }
    }

    private void ApplyClientBombEvent(NetBombEventMessage message)
    {
        if (message == null || _manager == null || !_manager.IsClient)
        {
            return;
        }
        if (message.Kind == (byte)NetBombEventKind.Spawned ||
            message.Kind == (byte)NetBombEventKind.Exploded)
        {
            ClearBombMirror();
        }
    }

    private void ApplyClientBombState(NetBombStateMessage state, MatchManager match)
    {
        if (_manager == null || !_manager.IsClient || !match || !match.IsNetworkMirror)
        {
            return;
        }
        if (state == null || state.State > (byte)BombEntityState.Defused)
        {
            ClearBombMirror();
            return;
        }
        _pendingMirrorState = state;
        if (_mirrorBomb)
        {
            ApplyBombMirrorState(state, match);
            RefreshLocalMirrorPresentation(state, match);
            return;
        }
        if (!_mirrorLoading)
        {
            _mirrorLoading = true;
            _ = CreateBombMirrorAsync(state.Position);
        }
        RefreshLocalMirrorPresentation(state, match);
    }

    private async Task CreateBombMirrorAsync(Vector3 position)
    {
        int generation = _mirrorGeneration;
        ResourceMgr resources = ResourceMgr.Existing;
        GameObject instance = null;
        if (resources)
        {
            try
            {
                instance = await resources.InstantiateAsync(
                    BombRules.DefaultBombResourceId, position, Quaternion.identity);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("客户端炸弹镜像加载失败：" + exception.Message);
            }
        }
        _mirrorLoading = false;
        if (!instance)
        {
            return;
        }
        if (generation != _mirrorGeneration || _manager == null ||
            !_manager.IsClient || _manager.State != NetworkState.InMatch ||
            !instance.TryGetComponent(out BombEntity bomb))
        {
            if (resources)
            {
                resources.ReleaseInstance(instance);
            }
            return;
        }
        bomb.EnableNetworkMirror();
        _mirrorBomb = bomb;
        NetBombStateMessage pending = _pendingMirrorState;
        _pendingMirrorState = null;
        MatchManager match = MatchManager.Instance;
        if (pending != null && pending.State <= (byte)BombEntityState.Defused &&
            match && match.IsNetworkMirror)
        {
            ApplyBombMirrorState(pending, match);
        }
        RefreshLocalMirrorPresentation(pending, match);
    }

    private void ApplyBombMirrorState(NetBombStateMessage state, MatchManager match)
    {
        if (!_mirrorBomb || state == null)
        {
            return;
        }
        PlayerInfo carrier = null;
        if (state.CarrierSlot != 255 && match)
        {
            MatchParticipant participant = match.GetParticipantBySlot(state.CarrierSlot);
            carrier = participant != null ? participant.Info : null;
        }
        PlayerInfo defuser = null;
        if (state.Interaction == (byte)BombInteractionType.Defuse &&
            state.InteractionSlot != 255 && match)
        {
            MatchParticipant participant = match.GetParticipantBySlot(state.InteractionSlot);
            defuser = participant != null ? participant.Info : null;
        }
        _mirrorBomb.ApplyNetworkState((BombEntityState)state.State, carrier,
            state.Position, state.Rotation, state.FuseRemaining, defuser);
    }

    private void RefreshLocalMirrorPresentation(NetBombStateMessage state, MatchManager match)
    {
        if (_manager == null || !_manager.IsClient)
        {
            return;
        }
        MatchParticipant carrier = null;
        if (state != null && state.State == (byte)BombEntityState.Carried &&
            state.CarrierSlot != 255 && match)
        {
            carrier = match.GetParticipantBySlot(state.CarrierSlot);
        }
        SyncLocalCarrierBombSlot(state, carrier, match);
        int slot = carrier != null ? carrier.Slot : -1;
        if (slot != _mirrorCarrierSlot || !_mirrorCarrierInteraction)
        {
            if (_mirrorCarrierInteraction)
            {
                _mirrorCarrierInteraction.ClearMirrorPresentation();
            }
            _mirrorCarrierInteraction = null;
            _mirrorCarrierSlot = slot;
            if (carrier != null && carrier.Info)
            {
                if (!carrier.Info.TryGetComponent(out _mirrorCarrierInteraction))
                {
                    _mirrorCarrierInteraction =
                        carrier.Info.gameObject.AddComponent<BombInteractCtrl>();
                }
            }
        }
        if (_mirrorCarrierInteraction)
        {
            _mirrorCarrierInteraction.ApplyMirrorPresentation(state, _mirrorBomb, match);
        }
        else if (_mirrorBomb)
        {
            _mirrorBomb.SetLocalHidden(false);
        }
    }

    private void SyncLocalCarrierBombSlot(NetBombStateMessage state,
        MatchParticipant carrier, MatchManager match)
    {
        MatchParticipant local = match ? match.LocalParticipant : null;
        PlayerWeaponInventoryCtrl inventory = local != null && local.Info
            ? local.Info.GetComponent<PlayerWeaponInventoryCtrl>() : null;
        _localBombSlotInventory = inventory;
        if (!inventory)
        {
            return;
        }
        if (carrier != null && local != null && carrier.Slot == local.Slot)
        {
            if (!inventory.HasBombSlot)
            {
                inventory.AddBombSlot();
            }
            if (state != null)
            {
                if (state.CarrierSelected && !inventory.IsBombSelected)
                {
                    inventory.TrySelectBomb();
                }
                else if (!state.CarrierSelected && inventory.IsBombSelected)
                {
                    inventory.TryEquipIndex(PlayerWeaponInventoryCtrl.PrimarySlot);
                }
            }
            return;
        }
        RemoveLocalBombSlot();
    }

    private void RemoveLocalBombSlot()
    {
        if (_localBombSlotInventory && _localBombSlotInventory.HasBombSlot)
        {
            _ = _localBombSlotInventory.RemoveBombSlotAsync();
        }
    }

    private void ClearBombMirror()
    {
        _mirrorGeneration++;
        _pendingMirrorState = null;
        RemoveLocalBombSlot();
        _localBombSlotInventory = null;
        if (_mirrorCarrierInteraction)
        {
            _mirrorCarrierInteraction.ClearMirrorPresentation();
        }
        _mirrorCarrierInteraction = null;
        _mirrorCarrierSlot = -1;
        if (!_mirrorBomb)
        {
            _mirrorBomb = null;
            return;
        }
        BombEntity bomb = _mirrorBomb;
        _mirrorBomb = null;
        bomb.gameObject.SetActive(false);
        ResourceMgr resources = ResourceMgr.Existing;
        if (!resources || !resources.ReleaseInstance(bomb.gameObject))
        {
            Destroy(bomb.gameObject);
        }
    }
}
