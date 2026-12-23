using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerLeisurePresentationCtrl : MonoBehaviour
{
    [Header("休闲动作")]
    [SerializeField, InspectorName("休闲 Animator Controller")]
    private RuntimeAnimatorController _leisureController;
    [SerializeField, InspectorName("战斗动画协调器")]
    private PlayerAnimationCtrl _combatAnimationCtrl;
    [SerializeField, InspectorName("角色模型")]
    private PlayerCharacterModelCtrl _modelCtrl;
    [SerializeField, InspectorName("枪械表现")]
    private PlayerWeaponViewCtrl _weaponViewCtrl;

    private Animator _activeAnimator;
    private RuntimeAnimatorController _combatController;
    private bool _isLeisureMode;

    private void Awake()
    {
        if (!_combatAnimationCtrl)
        {
            TryGetComponent(out _combatAnimationCtrl);
        }
        if (!_modelCtrl)
        {
            TryGetComponent(out _modelCtrl);
        }
        if (!_weaponViewCtrl)
        {
            TryGetComponent(out _weaponViewCtrl);
        }
    }

    private void LateUpdate()
    {
        if (!_isLeisureMode || !_leisureController || !_modelCtrl)
        {
            return;
        }

        Animator animator = _modelCtrl.CurrentBodyAnimator;
        if (!animator)
        {
            return;
        }
        if (_activeAnimator != animator)
        {
            RestoreCombatPresentation();
            _activeAnimator = animator;
            _combatController = animator.runtimeAnimatorController;
        }
        if (animator.runtimeAnimatorController != _leisureController)
        {
            animator.runtimeAnimatorController = _leisureController;
            if (_combatAnimationCtrl)
            {
                _combatAnimationCtrl.enabled = false;
            }
        }
    }

    private void OnDisable()
    {
        RestoreCombatPresentation();
    }

    public void SetLeisureMode(bool enabledMode)
    {
        if (_isLeisureMode == enabledMode)
        {
            return;
        }

        _isLeisureMode = enabledMode;
        _weaponViewCtrl?.SetWeaponModelsVisible(!enabledMode);
        if (!enabledMode)
        {
            RestoreCombatPresentation();
        }
    }

    private void RestoreCombatPresentation()
    {
        if (_activeAnimator && _combatController)
        {
            _activeAnimator.runtimeAnimatorController = _combatController;
        }
        _activeAnimator = null;
        _combatController = null;
        if (_combatAnimationCtrl)
        {
            _combatAnimationCtrl.enabled = true;
        }
        if (!_isLeisureMode)
        {
            _weaponViewCtrl?.SetWeaponModelsVisible(true);
        }
    }
}
