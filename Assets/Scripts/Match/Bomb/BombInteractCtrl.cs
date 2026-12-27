using System;
using System.Collections.Generic;
using UnityEngine;

public enum BombInteractionType
{
    None = 0,
    Plant = 1,
    Defuse = 2
}

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInfo))]
[RequireComponent(typeof(PlayerActionCtrl))]
public sealed class BombInteractCtrl : MonoBehaviour
{
    private static readonly List<BombInteractCtrl> ActiveControllers =
        new List<BombInteractCtrl>();

    [Header("爆破交互")]
    [SerializeField, InspectorName("爆破规则")] private BombRules _rules;

    [Header("第一人称安放表现")]
    [SerializeField, InspectorName("C4 胸前位置")]
    private Vector3 _firstPersonBombPosition = new Vector3(0f, -0.3f, 0.62f);
    [SerializeField, InspectorName("C4 仪表盘朝向")]
    private Vector3 _firstPersonBombEuler = new Vector3(90f, 0f, 180f);
    [SerializeField, InspectorName("C4 入场偏移")]
    private Vector3 _firstPersonBombEnterOffset = new Vector3(0f, -0.22f, -0.08f);
    [SerializeField, Min(0.01f), InspectorName("C4 入场速度")]
    private float _firstPersonBombLerpSpeed = 8f;
    [SerializeField, Range(0f, 85f), InspectorName("安放低头角度")]
    private float _plantLookDownAngle = 52f;
    [SerializeField, Min(0.01f), InspectorName("安装低头速度")]
    private float _plantCameraLerpSpeed = 12f;
    [SerializeField, Min(0f), InspectorName("安装镜头下沉")]
    private float _plantCameraDrop = 0.34f;

    [Header("第三人称携带表现")]
    [SerializeField, InspectorName("双手中点偏移")]
    private Vector3 _thirdPersonBombPosition = new Vector3(0f, -0.04f, 0.02f);
    [SerializeField, InspectorName("C4 相对双手挂点位置")]
    private Vector3 _thirdPersonBombLocalPosition =
        new Vector3(0.046f, 0.025f, 0f);
    [SerializeField, InspectorName("双手间 C4 旋转")]
    private Vector3 _thirdPersonBombEuler =
        new Vector3(0.341683f, -118.0651f, 3.297782f);
    [SerializeField, Range(0.1f, 1f), InspectorName("第三人称 C4 尺寸")]
    private float _thirdPersonBombScale = 0.42f;

    private PlayerInfo _player;
    private PlayerActionCtrl _actionCtrl;
    private PlayerMoveCtrl _moveCtrl;
    private PlayerWeaponViewCtrl _weaponViewCtrl;
    private PlayerWeaponInventoryCtrl _weaponInventoryCtrl;
    private PlayerThrowableCtrl _throwableCtrl;
    private PlayerAnimationCtrl _animationCtrl;
    private PlayerInteractionCtrl _worldInteractionCtrl;
    private PlayerControlAuthorityCtrl _controlAuthority;
    private FirstPersonCameraCtrl _cameraCtrl;
    private CharacterHealth _health;
    private BombEntity _presentedBomb;
    private BombEntity _throwHiddenBomb;
    private BombEntity _mirrorBomb;
    private GameObject _mirrorFirstPersonBombVisual;
    private GameObject _mirrorThirdPersonBombVisual;
    private bool _mirrorPresentationActive;
    private bool _mirrorPlantingActive;
    private bool _mirrorPlanting;
    private bool _mirrorCarrierHere;
    private bool _mirrorLocalCarrier;
    private GameObject _thirdPersonBombVisual;
    private Transform _thirdPersonCarryAnchor;
    private Animator _thirdPersonCarryAnimator;
    private Transform _thirdPersonLeftHand;
    private Transform _thirdPersonRightHand;
    private BombInteractionType _interaction;
    private BombSite _plantSite;
    private float _progress;
    private bool _lockApplied;
    private bool _plantInputHeld;
    private bool _pendingPlantAfterSelection;
    private bool _suppressFireCancel;

    public bool IsInteracting { get { return _interaction != BombInteractionType.None; } }
    public BombInteractionType Interaction { get { return _interaction; } }
    public float Progress { get { return _progress; } }
    public PlayerInfo Player { get { return _player; } }
    public static IReadOnlyList<BombInteractCtrl> Active
    {
        get { return ActiveControllers; }
    }

    public event Action<BombInteractionType> InteractionStarted;
    public event Action<BombInteractionType, float> ProgressChanged;
    public event Action<BombInteractionType> InteractionCompleted;
    public event Action<BombInteractionType> InteractionCanceled;
    public event Action<bool> InteractionLockChanged;

    private void Awake()
    {
        TryGetComponent(out _player);
        TryGetComponent(out _actionCtrl);
        TryGetComponent(out _moveCtrl);
        TryGetComponent(out _weaponViewCtrl);
        TryGetComponent(out _weaponInventoryCtrl);
        TryGetComponent(out _throwableCtrl);
        TryGetComponent(out _animationCtrl);
        TryGetComponent(out _worldInteractionCtrl);
        TryGetComponent(out _controlAuthority);
        _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        TryGetComponent(out _health);
        if (!_player || !_actionCtrl || !_moveCtrl || !_health)
        {
            Debug.LogError($"{name} 的炸弹交互依赖未配置完整。", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (!ActiveControllers.Contains(this))
        {
            ActiveControllers.Add(this);
        }
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived += HandleCommand;
        }
        if (_weaponInventoryCtrl)
        {
            _weaponInventoryCtrl.BombSelectionChanged += HandleBombSelectionChanged;
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.ViewChanged += HandleViewChanged;
        }
        if (_health)
        {
            _health.Died += HandleDied;
        }
        SubscribeRules();
        SyncBombOwnership();
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (!IsInteracting)
        {
            return;
        }

        if (!IsStillValid())
        {
            CancelInteraction();
            return;
        }

        float duration = _interaction == BombInteractionType.Plant
            ? _rules.PlantDuration
            : _rules.DefuseDuration;
        _progress = Mathf.Clamp01(_progress + GameplaySimulation.DeltaTime(this) / Mathf.Max(0.1f, duration));
        ProgressChanged?.Invoke(_interaction, _progress);
        if (_progress >= 1f)
        {
            CompleteInteraction();
        }
    }

    private void LateUpdate()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(LateUpdate)))
        {
            return;
        }
        UpdateThrowVisibility();
        if (_mirrorPresentationActive)
        {
            UpdateMirrorPresentationPose();
            return;
        }
        if (_weaponInventoryCtrl && (_weaponInventoryCtrl.IsBombSelected ||
            IsRemotePresentationCarrier()) &&
            _rules && _rules.BombCarrier == _player)
        {
            UpdateThirdPersonCarryAnchor();
        }
    }

    private void UpdateThrowVisibility()
    {
        bool throwing = _throwableCtrl && _throwableCtrl.IsThrowing;
        BombEntity bomb = throwing && _weaponInventoryCtrl && _weaponInventoryCtrl.IsBombSelected &&
            _rules && _rules.Bomb && _rules.Bomb.Carrier == _player
            ? _rules.Bomb
            : null;
        if (_throwHiddenBomb && _throwHiddenBomb != bomb)
        {
            ReleaseThrowHiddenBomb();
        }
        if (bomb)
        {
            _throwHiddenBomb = bomb;
            bomb.SetLocalHidden(true);
        }
        bool showMirrorVisuals = !throwing;
        if (_mirrorFirstPersonBombVisual &&
            _mirrorFirstPersonBombVisual.activeSelf != showMirrorVisuals)
        {
            _mirrorFirstPersonBombVisual.SetActive(showMirrorVisuals);
        }
        if (_mirrorThirdPersonBombVisual &&
            _mirrorThirdPersonBombVisual.activeSelf != showMirrorVisuals)
        {
            _mirrorThirdPersonBombVisual.SetActive(showMirrorVisuals);
        }
    }

    private void ReleaseThrowHiddenBomb()
    {
        if (!_throwHiddenBomb)
        {
            return;
        }
        _throwHiddenBomb.SetLocalHidden(false);
        _throwHiddenBomb = null;
    }

    private void OnDisable()
    {
        ActiveControllers.Remove(this);
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived -= HandleCommand;
        }
        if (_weaponInventoryCtrl)
        {
            _weaponInventoryCtrl.BombSelectionChanged -= HandleBombSelectionChanged;
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.ViewChanged -= HandleViewChanged;
        }
        if (_health)
        {
            _health.Died -= HandleDied;
        }
        if (IsInteracting)
        {
            CancelInteraction();
        }
        ClearMirrorPresentation();
        ApplyInteractionLock(false);
        UnsubscribeRules();
        ClearCarryPresentation();
        DestroyThirdPersonCarryAnchor();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActiveControllers.Clear();
    }

    public void Configure(BombRules rules)
    {
        if (_rules == rules)
        {
            SyncBombOwnership();
            return;
        }

        if (IsInteracting)
        {
            CancelInteraction();
        }
        UnsubscribeRules();
        _rules = rules;
        SubscribeRules();
        SyncBombOwnership();
    }

    public void SetRules(BombRules rules)
    {
        Configure(rules);
    }

    public bool TryBeginInteraction()
    {
        if (IsInteracting || !_rules || !_rules.IsRoundActive || _health.IsDead)
        {
            return false;
        }

        if (_rules.CanPlant(_player, out BombSite site))
        {
            if (!_weaponInventoryCtrl || !_weaponInventoryCtrl.IsBombSelected)
            {
                _pendingPlantAfterSelection = _plantInputHeld;
                return _weaponInventoryCtrl && _weaponInventoryCtrl.TrySelectBomb();
            }

            BeginInteraction(BombInteractionType.Plant, site);
            return true;
        }
        return false;
    }

    public bool TryBeginDefuse()
    {
        if (IsInteracting || !_rules || !_rules.IsRoundActive || _health.IsDead ||
            !_rules.TryClaimDefuse(_player))
        {
            return false;
        }

        BeginInteraction(BombInteractionType.Defuse, null);
        return true;
    }

    public void CancelInteraction()
    {
        if (!IsInteracting)
        {
            return;
        }

        BombInteractionType canceled = _interaction;
        if (canceled == BombInteractionType.Defuse)
        {
            _rules?.ReleaseDefuser(_player);
        }
        _interaction = BombInteractionType.None;
        _plantSite = null;
        _progress = 0f;
        _pendingPlantAfterSelection = false;
        EndPlantPresentation(false);
        ApplyInteractionLock(false);
        InteractionLockChanged?.Invoke(false);
        InteractionCanceled?.Invoke(canceled);
    }

    private void BeginInteraction(BombInteractionType interaction, BombSite site)
    {
        _interaction = interaction;
        _plantSite = site;
        _progress = 0f;
        ApplyInteractionLock(true);
        if (interaction == BombInteractionType.Plant)
        {
            BeginPlantPresentation();
        }
        InteractionLockChanged?.Invoke(true);
        InteractionStarted?.Invoke(interaction);
        ProgressChanged?.Invoke(interaction, 0f);
    }

    private void CompleteInteraction()
    {
        BombInteractionType completed = _interaction;
        bool succeeded = completed == BombInteractionType.Plant
            ? _rules.TryPlant(_player, _plantSite)
            : _rules.TryDefuse(_player);
        if (!succeeded)
        {
            CancelInteraction();
            return;
        }

        _interaction = BombInteractionType.None;
        _plantSite = null;
        _progress = 1f;
        EndPlantPresentation(completed == BombInteractionType.Plant);
        ApplyInteractionLock(false);
        InteractionLockChanged?.Invoke(false);
        InteractionCompleted?.Invoke(completed);
    }

    private bool IsStillValid()
    {
        if (!_rules || !_rules.IsRoundActive || _health.IsDead)
        {
            return false;
        }
        if (_interaction == BombInteractionType.Plant)
        {
            return _rules.CanPlant(_player, out BombSite site) && site == _plantSite;
        }
        return _interaction == BombInteractionType.Defuse &&
            _rules.IsActiveDefuser(_player);
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (command.Action == GJInputAction.DropWeapon &&
            command.Phase == PlayerInputPhase.Started &&
            _weaponInventoryCtrl && _weaponInventoryCtrl.IsBombSelected)
        {
            CancelInteraction();
            _rules?.TryDrop(_player);
            return;
        }

        bool plantCommand = command.Action == GJInputAction.Interact ||
            (command.Action == GJInputAction.Fire &&
             (_weaponInventoryCtrl && _weaponInventoryCtrl.IsBombSelected ||
              IsRemotePresentationCarrier()));
        if (!plantCommand)
        {
            return;
        }

        if (command.Phase == PlayerInputPhase.Started)
        {
            _plantInputHeld = true;
            if (command.Action == GJInputAction.Interact && !_worldInteractionCtrl)
            {
                TryGetComponent(out _worldInteractionCtrl);
            }
            if (command.Action == GJInputAction.Interact &&
                _worldInteractionCtrl && _worldInteractionCtrl.HasCommandTarget)
            {
                _plantInputHeld = false;
                return;
            }

            TryBeginInteraction();
        }
        else if (command.Phase == PlayerInputPhase.Canceled)
        {
            if (command.Action == GJInputAction.Fire && _suppressFireCancel)
            {
                return;
            }
            _plantInputHeld = false;
            _pendingPlantAfterSelection = false;
            CancelInteraction();
        }
    }

    private void HandleDied()
    {
        CancelInteraction();
        if (!_rules)
        {
            ClearMirrorPresentation();
        }
    }

    public void ApplyMirrorPresentation(NetBombStateMessage state, BombEntity mirrorBomb, MatchManager match)
    {
        if (_rules)
        {
            ClearMirrorPresentation();
            return;
        }
        MatchParticipant owner = match && _player ? match.GetParticipant(_player) : null;
        bool carrierHere = mirrorBomb && state != null && owner != null &&
            state.State == (byte)BombEntityState.Carried &&
            state.CarrierSlot != 255 && state.CarrierSlot == owner.Slot;
        if (!carrierHere)
        {
            ClearMirrorPresentation();
            if (mirrorBomb)
            {
                mirrorBomb.SetLocalHidden(false);
            }
            return;
        }
        MatchParticipant local = match.LocalParticipant;
        bool localCarrier = local != null && local.Slot == owner.Slot;
        bool planting = state.Interaction == (byte)BombInteractionType.Plant &&
            state.InteractionSlot != 255 && state.InteractionSlot == owner.Slot;
        if (_mirrorBomb != mirrorBomb)
        {
            if (_mirrorBomb)
            {
                _mirrorBomb.SetLocalHidden(false);
            }
            DestroyMirrorBombVisuals();
            _mirrorBomb = mirrorBomb;
            _mirrorPresentationActive = false;
            _mirrorPlantingActive = false;
        }
        _mirrorCarrierHere = true;
        _mirrorLocalCarrier = localCarrier;
        _mirrorPlanting = planting;
        mirrorBomb.SetLocalHidden(true);
        bool selected = !localCarrier ||
            _weaponInventoryCtrl && _weaponInventoryCtrl.IsBombSelected;
        if (!selected)
        {
            DeactivateMirrorCarryPresentation();
            return;
        }
        ActivateMirrorCarryPresentation();
    }

    private void ActivateMirrorCarryPresentation()
    {
        if (!_mirrorCarrierHere || !_mirrorBomb)
        {
            return;
        }
        if (!_mirrorPresentationActive)
        {
            _mirrorPresentationActive = true;
            _mirrorPlantingActive = false;
            _weaponViewCtrl?.SetWeaponModelsVisible(false);
            BuildMirrorCarryVisual();
            _cameraCtrl?.RefreshCharacterVisibility();
        }
        if (_mirrorPlanting != _mirrorPlantingActive)
        {
            _mirrorPlantingActive = _mirrorPlanting;
            if (_mirrorPlantingActive)
            {
                BeginMirrorPlantPose();
            }
            else
            {
                EndMirrorPlantPose();
            }
        }
        _animationCtrl?.SetBombCarryState(true, _mirrorPlantingActive);
    }

    private void DeactivateMirrorCarryPresentation()
    {
        if (!_mirrorPresentationActive && !_mirrorFirstPersonBombVisual &&
            !_mirrorThirdPersonBombVisual)
        {
            return;
        }
        bool wasPlanting = _mirrorPlantingActive;
        _mirrorPresentationActive = false;
        _mirrorPlantingActive = false;
        if (wasPlanting && _cameraCtrl)
        {
            _cameraCtrl.EndForcedPitchImmediate();
            _cameraCtrl.EndForcedHeightDropImmediate();
        }
        DestroyMirrorBombVisuals();
        DestroyThirdPersonCarryAnchor();
        _animationCtrl?.SetBombCarryState(false, false);
        bool bombSlotSelected = _weaponInventoryCtrl && _weaponInventoryCtrl.IsBombSelected;
        _weaponViewCtrl?.SetWeaponModelsVisible(!bombSlotSelected);
        if (!_lockApplied && !bombSlotSelected && _weaponViewCtrl &&
            HasFirstPersonPresentation())
        {
            _weaponViewCtrl.SetFirstPersonArmsVisible(true);
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.RefreshCharacterVisibility();
        }
    }

    public void ClearMirrorPresentation()
    {
        if (!_mirrorPresentationActive && !_mirrorFirstPersonBombVisual &&
            !_mirrorThirdPersonBombVisual && !_mirrorBomb)
        {
            return;
        }
        bool wasPlanting = _mirrorPlantingActive;
        _mirrorPresentationActive = false;
        _mirrorPlantingActive = false;
        _mirrorPlanting = false;
        _mirrorCarrierHere = false;
        _mirrorLocalCarrier = false;
        if (wasPlanting && _cameraCtrl)
        {
            _cameraCtrl.EndForcedPitchImmediate();
            _cameraCtrl.EndForcedHeightDropImmediate();
        }
        DestroyMirrorBombVisuals();
        DestroyThirdPersonCarryAnchor();
        if (_mirrorBomb)
        {
            _mirrorBomb.SetLocalHidden(false);
        }
        _mirrorBomb = null;
        _animationCtrl?.SetBombCarryState(false, false);
        _weaponViewCtrl?.SetWeaponModelsVisible(true);
        if (!_lockApplied && _weaponViewCtrl && HasFirstPersonPresentation())
        {
            _weaponViewCtrl.SetFirstPersonArmsVisible(true);
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.RefreshCharacterVisibility();
        }
    }

    private void SubscribeRules()
    {
        if (!_rules)
        {
            return;
        }

        _rules.BombSpawned -= HandleBombSpawned;
        _rules.BombCarrierChanged -= HandleBombCarrierChanged;
        _rules.BombSpawned += HandleBombSpawned;
        _rules.BombCarrierChanged += HandleBombCarrierChanged;
    }

    private void UnsubscribeRules()
    {
        if (!_rules)
        {
            return;
        }

        _rules.BombSpawned -= HandleBombSpawned;
        _rules.BombCarrierChanged -= HandleBombCarrierChanged;
    }

    private void HandleBombSpawned(BombEntity bomb)
    {
        SyncBombOwnership();
    }

    private void HandleBombCarrierChanged(PlayerInfo carrier)
    {
        SyncBombOwnership();
    }

    private void SyncBombOwnership()
    {
        bool ownsBomb = _rules && _rules.BombCarrier == _player;
        if (ownsBomb)
        {
            _weaponInventoryCtrl?.AddBombSlot();
        }
        else if (_weaponInventoryCtrl && _weaponInventoryCtrl.HasBombSlot)
        {
            _ = _weaponInventoryCtrl.RemoveBombSlotAsync();
        }

        if (ownsBomb && _weaponInventoryCtrl &&
            (_weaponInventoryCtrl.IsBombSelected || IsRemotePresentationCarrier()))
        {
            RefreshCarryPresentation();
            return;
        }

        ClearCarryPresentation();
    }

    private void HandleBombSelectionChanged(bool selected)
    {
        if (_mirrorBomb != null && !_rules)
        {
            if (!_mirrorLocalCarrier)
            {
                return;
            }
            if (selected && _mirrorCarrierHere)
            {
                ActivateMirrorCarryPresentation();
            }
            else
            {
                DeactivateMirrorCarryPresentation();
            }
            return;
        }
        if (IsRemotePresentationCarrier())
        {
            SyncBombOwnership();
            return;
        }
        if (selected && _rules && _rules.BombCarrier == _player)
        {
            RefreshCarryPresentation();
            if (_pendingPlantAfterSelection && _plantInputHeld)
            {
                _pendingPlantAfterSelection = false;
                TryBeginInteraction();
            }
            return;
        }

        _pendingPlantAfterSelection = false;
        ClearCarryPresentation();
    }

    private void HandleViewChanged(bool isThirdPerson)
    {
        if (_mirrorPresentationActive)
        {
            RebuildMirrorCarryVisual();
            return;
        }
        if (_weaponInventoryCtrl && (_weaponInventoryCtrl.IsBombSelected ||
            IsRemotePresentationCarrier()))
        {
            RefreshCarryPresentation();
        }
    }

    private void RefreshCarryPresentation()
    {
        BombEntity bomb = _rules ? _rules.Bomb : null;
        if (!bomb || bomb.Carrier != _player || !_weaponInventoryCtrl ||
            !(_weaponInventoryCtrl.IsBombSelected || IsRemotePresentationCarrier()))
        {
            ClearCarryPresentation();
            return;
        }

        _weaponViewCtrl?.SetWeaponModelsVisible(false);
        _animationCtrl?.SetBombCarryState(true, IsInteracting &&
            _interaction == BombInteractionType.Plant);
        Transform thirdPersonAnchor = GetThirdPersonCarryAnchor();
        bool isLocalFirstPerson = HasFirstPersonPresentation();
        if (isLocalFirstPerson)
        {
            _weaponViewCtrl?.SetFirstPersonArmsVisible(false);
            Transform cameraTransform = _cameraCtrl.ViewCamera
                ? _cameraCtrl.ViewCamera.transform
                : _cameraCtrl.transform;
            bomb.BeginFirstPersonCarryPresentation(
                cameraTransform,
                _firstPersonBombPosition,
                _firstPersonBombEuler);
            CreateThirdPersonBombVisual(bomb, thirdPersonAnchor);
            _cameraCtrl.RefreshCharacterVisibility();
            bomb.RefreshPresentationVisibility();
            return;
        }

        DestroyThirdPersonBombVisual();
        bomb.BeginThirdPersonCarryPresentation(
            thirdPersonAnchor,
            _thirdPersonBombLocalPosition,
            _thirdPersonBombEuler,
            _thirdPersonBombScale);
    }

    private void ClearCarryPresentation()
    {
        ReleaseThrowHiddenBomb();
        BombEntity bomb = _rules ? _rules.Bomb : null;
        if (bomb && bomb.Carrier == _player)
        {
            bomb.CancelCarryPresentation();
        }

        DestroyThirdPersonBombVisual();
        _animationCtrl?.SetBombCarryState(false, false);
        bool bombSlotSelected = _weaponInventoryCtrl &&
            _weaponInventoryCtrl.IsBombSelected;
        _weaponViewCtrl?.SetWeaponModelsVisible(!bombSlotSelected);
        if (!_lockApplied && !bombSlotSelected && _weaponViewCtrl &&
            HasFirstPersonPresentation())
        {
            _weaponViewCtrl.SetFirstPersonArmsVisible(true);
        }
    }

    private Transform GetThirdPersonCarryAnchor()
    {
        Animator animator = _animationCtrl && _animationCtrl.ThirdPersonView
            ? _animationCtrl.ThirdPersonView.CharacterAnimator
            : null;
        if (_thirdPersonCarryAnchor && _thirdPersonCarryAnimator == animator)
        {
            UpdateThirdPersonCarryAnchor();
            return _thirdPersonCarryAnchor;
        }

        DestroyThirdPersonCarryAnchor();
        GameObject anchorObject = new GameObject("C4第三人称双手挂点");
        _thirdPersonCarryAnchor = anchorObject.transform;
        _thirdPersonCarryAnchor.SetParent(transform, false);
        _thirdPersonCarryAnimator = animator;
        if (animator && animator.isHuman)
        {
            _thirdPersonLeftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            _thirdPersonRightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }
        SetLayerRecursively(anchorObject, 8);
        UpdateThirdPersonCarryAnchor();
        return _thirdPersonCarryAnchor;
    }

    private void UpdateThirdPersonCarryAnchor()
    {
        if (!_thirdPersonCarryAnchor)
        {
            return;
        }

        Vector3 position = transform.position + transform.up * 1.35f;
        if (_thirdPersonLeftHand && _thirdPersonRightHand)
        {
            position = (_thirdPersonLeftHand.position + _thirdPersonRightHand.position) * 0.5f;
        }
        else if (_thirdPersonCarryAnimator && _thirdPersonCarryAnimator.isHuman)
        {
            Transform chest = _thirdPersonCarryAnimator.GetBoneTransform(HumanBodyBones.Chest);
            if (chest)
            {
                position = chest.position;
            }
        }

        position += transform.rotation * _thirdPersonBombPosition;
        _thirdPersonCarryAnchor.SetPositionAndRotation(position, transform.rotation);
    }

    private void DestroyThirdPersonCarryAnchor()
    {
        if (_thirdPersonCarryAnchor)
        {
            Destroy(_thirdPersonCarryAnchor.gameObject);
        }
        _thirdPersonCarryAnchor = null;
        _thirdPersonCarryAnimator = null;
        _thirdPersonLeftHand = null;
        _thirdPersonRightHand = null;
    }

    private void CreateThirdPersonBombVisual(BombEntity bomb, Transform anchor)
    {
        DestroyThirdPersonBombVisual();
        if (!bomb || !anchor || bomb.transform.childCount == 0)
        {
            return;
        }

        _thirdPersonBombVisual = CreateBombVisualClone(
            bomb,
            anchor,
            "C4第三人称携带表现",
            _thirdPersonBombLocalPosition,
            _thirdPersonBombEuler,
            _thirdPersonBombScale,
            8);
        if (_thirdPersonBombVisual)
        {
            Renderer[] renderers = _thirdPersonBombVisual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].forceRenderingOff = true;
            }
        }
    }

    private void BuildMirrorCarryVisual()
    {
        DestroyMirrorBombVisuals();
        if (!_mirrorBomb || _mirrorBomb.transform.childCount == 0)
        {
            return;
        }
        if (_mirrorLocalCarrier && HasFirstPersonPresentation())
        {
            _weaponViewCtrl?.SetFirstPersonArmsVisible(false);
            Transform cameraTransform = _cameraCtrl.ViewCamera
                ? _cameraCtrl.ViewCamera.transform
                : _cameraCtrl.transform;
            _mirrorFirstPersonBombVisual = CreateBombVisualClone(
                _mirrorBomb,
                cameraTransform,
                "C4第一人称携代表现",
                _firstPersonBombPosition,
                _firstPersonBombEuler,
                1f,
                0);
            if (_mirrorPlantingActive)
            {
                StartMirrorPlantVisualPose();
            }
            return;
        }

        Transform anchor = GetThirdPersonCarryAnchor();
        _mirrorThirdPersonBombVisual = CreateBombVisualClone(
            _mirrorBomb,
            anchor,
            "C4第三人称携带表现",
            _thirdPersonBombLocalPosition,
            _thirdPersonBombEuler,
            _thirdPersonBombScale,
            8);
        if (_mirrorThirdPersonBombVisual)
        {
            UpdateThirdPersonCarryAnchor();
        }
    }

    private void RebuildMirrorCarryVisual()
    {
        if (!_mirrorPresentationActive)
        {
            return;
        }
        BuildMirrorCarryVisual();
        if (_mirrorPlantingActive && _mirrorLocalCarrier && HasFirstPersonPresentation() && _cameraCtrl)
        {
            _cameraCtrl.BeginForcedPitch(_plantLookDownAngle, _plantCameraLerpSpeed);
            _cameraCtrl.BeginForcedHeightDrop(_plantCameraDrop, _plantCameraLerpSpeed);
            StartMirrorPlantVisualPose();
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.RefreshCharacterVisibility();
        }
    }

    private void BeginMirrorPlantPose()
    {
        _animationCtrl?.SetBombCarryState(true, true);
        if (!_mirrorLocalCarrier || !HasFirstPersonPresentation() || !_cameraCtrl)
        {
            return;
        }
        _cameraCtrl.BeginForcedPitch(_plantLookDownAngle, _plantCameraLerpSpeed);
        _cameraCtrl.BeginForcedHeightDrop(_plantCameraDrop, _plantCameraLerpSpeed);
        StartMirrorPlantVisualPose();
    }

    private void EndMirrorPlantPose()
    {
        if (_mirrorLocalCarrier && _cameraCtrl)
        {
            _cameraCtrl.EndForcedPitchImmediate();
            _cameraCtrl.EndForcedHeightDropImmediate();
        }
        if (_mirrorFirstPersonBombVisual)
        {
            _mirrorFirstPersonBombVisual.transform.SetLocalPositionAndRotation(
                _firstPersonBombPosition,
                Quaternion.Euler(_firstPersonBombEuler));
        }
    }

    private void StartMirrorPlantVisualPose()
    {
        if (!_mirrorFirstPersonBombVisual)
        {
            return;
        }
        Quaternion targetRotation = Quaternion.Euler(_firstPersonBombEuler);
        _mirrorFirstPersonBombVisual.transform.localPosition = _firstPersonBombPosition;
        _mirrorFirstPersonBombVisual.transform.localRotation =
            targetRotation * Quaternion.Euler(12f, 0f, 0f);
    }

    private void UpdateMirrorPresentationPose()
    {
        if (_mirrorFirstPersonBombVisual && _mirrorPlantingActive)
        {
            float weight = 1f - Mathf.Exp(-_firstPersonBombLerpSpeed * Time.deltaTime);
            Transform visual = _mirrorFirstPersonBombVisual.transform;
            visual.localPosition = Vector3.Lerp(
                visual.localPosition,
                _firstPersonBombPosition,
                weight);
            visual.localRotation = Quaternion.Slerp(
                visual.localRotation,
                Quaternion.Euler(_firstPersonBombEuler),
                weight);
        }
        if (_mirrorThirdPersonBombVisual)
        {
            UpdateThirdPersonCarryAnchor();
        }
    }

    private void DestroyMirrorBombVisuals()
    {
        if (_mirrorFirstPersonBombVisual)
        {
            Destroy(_mirrorFirstPersonBombVisual);
            _mirrorFirstPersonBombVisual = null;
        }
        if (_mirrorThirdPersonBombVisual)
        {
            Destroy(_mirrorThirdPersonBombVisual);
            _mirrorThirdPersonBombVisual = null;
        }
    }

    private GameObject CreateBombVisualClone(
        BombEntity bomb,
        Transform parent,
        string objectName,
        Vector3 localPosition,
        Vector3 localEuler,
        float scaleMultiplier,
        int layer)
    {
        if (!bomb || !parent || bomb.transform.childCount == 0)
        {
            return null;
        }
        Transform source = bomb.transform.GetChild(0);
        GameObject root = new GameObject(objectName);
        Transform rootTransform = root.transform;
        rootTransform.SetParent(parent, false);
        rootTransform.SetLocalPositionAndRotation(
            localPosition,
            Quaternion.Euler(localEuler));
        ApplyCloneWorldScale(
            rootTransform,
            bomb.DefaultWorldScale * scaleMultiplier);
        GameObject visual = Instantiate(source.gameObject, rootTransform, false);
        visual.name = source.name;
        SetLayerRecursively(root, layer);
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = true;
            renderers[i].forceRenderingOff = false;
        }
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = false;
        }
        Light[] lights = root.GetComponentsInChildren<Light>(true);
        for (int i = 0; i < lights.Length; i++)
        {
            lights[i].enabled = false;
        }
        return root;
    }

    private void DestroyThirdPersonBombVisual()
    {
        if (_thirdPersonBombVisual)
        {
            Destroy(_thirdPersonBombVisual);
            _thirdPersonBombVisual = null;
        }
    }

    private static void ApplyCloneWorldScale(Transform target, Vector3 worldScale)
    {
        Transform parent = target.parent;
        if (!parent)
        {
            target.localScale = worldScale;
            return;
        }

        Vector3 parentScale = parent.lossyScale;
        target.localScale = new Vector3(
            DivideScale(worldScale.x, parentScale.x),
            DivideScale(worldScale.y, parentScale.y),
            DivideScale(worldScale.z, parentScale.z));
    }

    private static float DivideScale(float target, float parentScale)
    {
        return Mathf.Abs(parentScale) > 0.00001f
            ? target / parentScale
            : target;
    }

    private static void SetLayerRecursively(GameObject root, int layer)
    {
        root.layer = layer;
        Transform rootTransform = root.transform;
        for (int i = 0; i < rootTransform.childCount; i++)
        {
            SetLayerRecursively(rootTransform.GetChild(i).gameObject, layer);
        }
    }

    private void BeginPlantPresentation()
    {
        _animationCtrl?.SetBombCarryState(true, true);
        if (!HasFirstPersonPresentation() || !_rules)
        {
            return;
        }

        _cameraCtrl.BeginForcedPitch(_plantLookDownAngle, _plantCameraLerpSpeed);
        _cameraCtrl.BeginForcedHeightDrop(_plantCameraDrop, _plantCameraLerpSpeed);
        _presentedBomb = _rules.Bomb;
        if (_presentedBomb)
        {
            _presentedBomb.BeginFirstPersonPlantPresentation(
                _cameraCtrl.ViewCamera ? _cameraCtrl.ViewCamera.transform : _cameraCtrl.transform,
                _firstPersonBombPosition,
                _firstPersonBombEuler,
                Vector3.zero,
                _firstPersonBombLerpSpeed);
        }
    }

    private void EndPlantPresentation(bool planted)
    {
        if (_cameraCtrl)
        {
            _cameraCtrl.EndForcedPitchImmediate();
            _cameraCtrl.EndForcedHeightDropImmediate();
        }

        if (!planted && _presentedBomb)
        {
            if (_throwHiddenBomb == _presentedBomb)
            {
                ReleaseThrowHiddenBomb();
            }
            _presentedBomb.CancelFirstPersonPlantPresentation();
        }

        _presentedBomb = null;
        bool stillCarrying = !planted && _rules && _rules.BombCarrier == _player &&
            _weaponInventoryCtrl && _weaponInventoryCtrl.IsBombSelected;
        _animationCtrl?.SetBombCarryState(stillCarrying, false);
        if (stillCarrying)
        {
            RefreshCarryPresentation();
        }
    }

    private void ApplyInteractionLock(bool locked)
    {
        if (_lockApplied == locked)
        {
            return;
        }

        if (locked && _actionCtrl)
        {
            _suppressFireCancel = true;
            _actionCtrl.Receive(new PlayerInputCommand(
                GJInputAction.Fire,
                PlayerInputPhase.Canceled));
            _suppressFireCancel = false;
            _actionCtrl.Receive(new PlayerInputCommand(
                GJInputAction.Aim,
                PlayerInputPhase.Canceled));
            _actionCtrl.Receive(new PlayerInputCommand(
                GJInputAction.Sprint,
                PlayerInputPhase.Canceled));
        }

        if (_moveCtrl)
        {
            _moveCtrl.SetExternalLock(this, locked);
        }

        if (_weaponViewCtrl && HasFirstPersonPresentation())
        {
            bool showWeaponPresentation = !locked &&
                (!_weaponInventoryCtrl || !_weaponInventoryCtrl.IsBombSelected);
            _weaponViewCtrl.SetFirstPersonArmsVisible(showWeaponPresentation);
        }

        _lockApplied = locked;
    }

    private bool IsRemotePresentationCarrier()
    {
        return _rules && _rules.BombCarrier == _player && _controlAuthority &&
            !_controlAuthority.IsLocallyControlled &&
            !GameplaySimulation.IsReplay(this);
    }

    private bool HasFirstPersonPresentation()
    {
        return _cameraCtrl && !_cameraCtrl.IsThirdPerson &&
            (!_health || !_health.IsDead) &&
            (!_controlAuthority || _controlAuthority.IsLocallyControlled ||
                GameplaySimulation.IsReplay(this));
    }
}
