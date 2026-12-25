using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BombEntity))]
public sealed class BombDefuseInteraction : MonoBehaviour, IWorldInteraction
{
    private BombEntity _bomb;

    private void Awake()
    {
        TryGetComponent(out _bomb);
    }

    public bool CanInteract(GameObject interactor)
    {
        if (!interactor || !_bomb || _bomb.State != BombEntityState.Planted ||
            interactor.scene != gameObject.scene ||
            !interactor.TryGetComponent(out PlayerInfo player))
        {
            return false;
        }
        if (_bomb.IsNetworkMirror)
        {
            return CanInteractAsMirror(player);
        }

        BombRules rules = _bomb.Rules;
        return rules && rules.Bomb == _bomb && rules.CanDefuse(player) &&
            (!rules.ActiveDefuser || rules.ActiveDefuser == player);
    }

    private static bool CanInteractAsMirror(PlayerInfo player)
    {
        MatchManager match = MatchManager.Instance;
        NetBombStateMessage state = NetworkBombView.Current;
        if (!match || !match.IsNetworkMirror || state == null ||
            state.State != (byte)BombEntityState.Planted)
        {
            return false;
        }
        MatchParticipant participant = match.GetParticipant(player);
        if (participant == null || participant.Team != state.DefenderTeam)
        {
            return false;
        }
        if (state.Interaction == (byte)BombInteractionType.Defuse &&
            state.InteractionSlot != 255 && state.InteractionSlot != participant.Slot)
        {
            return false;
        }
        return true;
    }

    public void Interact(GameObject interactor)
    {
        if (_bomb && _bomb.IsNetworkMirror)
        {
            return;
        }
        if (!CanInteract(interactor) ||
            !interactor.TryGetComponent(out BombInteractCtrl interaction))
        {
            return;
        }

        interaction.TryBeginDefuse();
    }
}
