using UnityEngine;

[DisallowMultipleComponent]
public sealed class AmmoRefillInteraction : MonoBehaviour, IWorldInteraction
{
    public bool CanInteract(GameObject interactor)
    {
        return enabled && ResolveCombat(interactor);
    }

    public void Interact(GameObject interactor)
    {
        WeaponCombatCtrl combat = ResolveCombat(interactor);
        if (!combat) return;

        combat.ResetAllAmmoToFull();
        PlayerThrowableCtrl throwable = interactor.GetComponent<PlayerThrowableCtrl>();
        if (!throwable) throwable = interactor.GetComponentInParent<PlayerThrowableCtrl>();
        if (!throwable) throwable = interactor.GetComponentInChildren<PlayerThrowableCtrl>(true);
        throwable?.RefillToCapacity();
        WeaponActionCtrl actions = ResolveActions(interactor);
        WeaponActionDefinition current = actions ? actions.CurrentAction : null;
        if (current != null && IsReloadAction(current.ActionType))
            actions.CancelCurrentAction(WeaponActionCancelReason.Manual, true);
    }

    private static WeaponCombatCtrl ResolveCombat(GameObject interactor)
    {
        if (!interactor) return null;
        WeaponCombatCtrl combat = interactor.GetComponent<WeaponCombatCtrl>();
        if (!combat) combat = interactor.GetComponentInParent<WeaponCombatCtrl>();
        if (!combat) combat = interactor.GetComponentInChildren<WeaponCombatCtrl>(true);
        return combat;
    }

    private static WeaponActionCtrl ResolveActions(GameObject interactor)
    {
        WeaponActionCtrl actions = interactor.GetComponent<WeaponActionCtrl>();
        if (!actions) actions = interactor.GetComponentInParent<WeaponActionCtrl>();
        if (!actions) actions = interactor.GetComponentInChildren<WeaponActionCtrl>(true);
        return actions;
    }

    private static bool IsReloadAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.Reload ||
            actionType == WeaponActionType.EmptyReload ||
            actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }
}
