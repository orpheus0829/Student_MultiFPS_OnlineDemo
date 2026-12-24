using UnityEngine;
using System.Collections;
using UnityEngine.SceneManagement;

public enum LobbyCombatMode
{
    Lobby = 0,
    ShootingRange = 1
}

public sealed class LobbyCombatModeInteraction : MonoBehaviour, IWorldInteraction
{
    [SerializeField] private LobbyCombatMode _targetMode = LobbyCombatMode.ShootingRange;
    [SerializeField] private GameObject _lobbyPlayerPrefab;
    [SerializeField] private GameObject _combatPlayerPrefab;
    [SerializeField] private Transform _lobbySpawn;
    [SerializeField] private Transform _combatSpawn;
    [Header("模式界面")]
    [SerializeField] private GameObject _combatEnvironmentPrefab;
    [SerializeField] private GameObject _crosshairHudPrefab;
    [SerializeField] private bool _destroyCurrentPlayer = true;

    private static LobbyCombatMode _activeMode = LobbyCombatMode.Lobby;
    private static bool _switching;
    private static GameObject _modeUiInstance;
    private static int _modeSceneHandle = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntimeState()
    {
        SceneManager.sceneUnloaded -= HandleSceneUnloaded;
        SceneManager.sceneUnloaded += HandleSceneUnloaded;
        ClearModeState();
    }

    private static void ClearModeState()
    {
        _activeMode = LobbyCombatMode.Lobby;
        _switching = false;
        _modeUiInstance = null;
        _modeSceneHandle = -1;
    }

    private static void HandleSceneUnloaded(Scene scene)
    {
        if (scene.handle == _modeSceneHandle)
        {
            ClearModeState();
        }
    }

    public LobbyCombatMode TargetMode { get { return _targetMode; } }

    public static LobbyCombatMode ActiveMode { get { return _activeMode; } }

    private void Start()
    {
        if (_modeSceneHandle != gameObject.scene.handle)
        {
            ClearModeState();
            _modeSceneHandle = gameObject.scene.handle;
        }
        if (_activeMode == LobbyCombatMode.Lobby && !_modeUiInstance && _crosshairHudPrefab)
            RebuildModeUi(LobbyCombatMode.Lobby);
    }

    public bool CanInteract(GameObject interactor)
    {
        return !_switching && interactor && _targetMode != _activeMode &&
            GetSpawn(_targetMode) && GetPrefab(_targetMode);
    }

    public async void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;
        GameObject current = FindCurrentPlayer(interactor);
        string currentModelId = ReadModelId(current);
        Transform spawn = GetSpawn(_targetMode);
        GameObject prefab = GetPrefab(_targetMode);
        if (!spawn || !prefab) return;

        _switching = true;
        try
        {
            GameObject replacement = Instantiate(prefab, spawn.position, spawn.rotation);
            if (_targetMode == LobbyCombatMode.ShootingRange &&
                replacement.TryGetComponent(out CharacterHealth rangePlayerHealth))
            {
                rangePlayerHealth.PreventLethalThrowableDamage = true;
            }
            CopyRoomPlayerIdentity(current, replacement);
            bool replaceCurrent = _destroyCurrentPlayer && current && current != replacement;
            if (replaceCurrent)
            {
                current.SetActive(false);
            }
            bool modelApplied = await ApplyModelAsync(replacement, currentModelId);
            if (!modelApplied)
            {
                Debug.LogError($"{name} 切换到 {_targetMode} 失败：无法在新玩家上应用模型 {currentModelId}，保留原玩家。", this);
                Destroy(replacement);
                if (replaceCurrent)
                {
                    current.SetActive(true);
                }
                return;
            }
            if (replaceCurrent)
            {
                Destroy(current);
            }
            RebuildModeUi(_targetMode);
            _activeMode = _targetMode;
            StartCoroutine(RestoreCursorAfterSwitch());
        }
        finally
        {
            _switching = false;
        }
    }

    private static void CopyRoomPlayerIdentity(GameObject current, GameObject replacement)
    {
        if (!replacement || !current ||
            !current.TryGetComponent(out RoomPlayerIdentity sourceIdentity))
        {
            return;
        }

        RoomPlayerIdentity destinationIdentity = RoomPlayerIdentity.Ensure(replacement);
        destinationIdentity.CopyParticipantId(sourceIdentity);
        PlayerInfo source = current.GetComponent<PlayerInfo>();
        PlayerInfo destination = replacement.GetComponent<PlayerInfo>();
        if (source && destination) destination.SetPlayerName(source.PlayerName);

        PlayerControlAuthorityCtrl sourceAuthority = current.GetComponent<PlayerControlAuthorityCtrl>();
        PlayerControlAuthorityCtrl destinationAuthority = replacement.GetComponent<PlayerControlAuthorityCtrl>();
        if (sourceAuthority && destinationAuthority)
        {
            destinationAuthority.SetAuthority(sourceAuthority.Authority);
        }
    }

    private Transform GetSpawn(LobbyCombatMode mode) { return mode == LobbyCombatMode.ShootingRange ? _combatSpawn : _lobbySpawn; }
    private GameObject GetPrefab(LobbyCombatMode mode) { return mode == LobbyCombatMode.ShootingRange ? _combatPlayerPrefab : _lobbyPlayerPrefab; }

    private void RebuildModeUi(LobbyCombatMode mode)
    {
        if (_modeUiInstance)
        {
            _modeUiInstance.SetActive(false);
            Destroy(_modeUiInstance);
            _modeUiInstance = null;
        }
        WordNoteUI[] outgoingNotes = Object.FindObjectsByType<WordNoteUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < outgoingNotes.Length; i++)
        {
            if (!outgoingNotes[i]) continue;
            GameObject outgoingNote = outgoingNotes[i].gameObject;
            outgoingNote.SetActive(false);
            Destroy(outgoingNote);
        }
        GameObject uiPrefab = mode == LobbyCombatMode.ShootingRange ? _combatEnvironmentPrefab : _crosshairHudPrefab;
        if (!uiPrefab)
        {
            Debug.LogWarning(name + " 未配置 " + mode + " 的界面预制体。", this);
            return;
        }
        _modeUiInstance = Instantiate(uiPrefab);
        if (mode == LobbyCombatMode.Lobby)
        {
            PlayerCombatHudUI combatHud = _modeUiInstance.GetComponentInChildren<PlayerCombatHudUI>(true);
            CombatFeedbackCtrl combatFeedback = _modeUiInstance.GetComponentInChildren<CombatFeedbackCtrl>(true);
            if (combatHud) combatHud.enabled = false;
            if (combatFeedback) combatFeedback.enabled = false;
        }
    }

    private static GameObject FindCurrentPlayer(GameObject interactor)
    {
        if (interactor && (interactor.GetComponent<PlayerControlAuthorityCtrl>() || interactor.GetComponent<LobbyPlayerMoveCtrl>())) return interactor;
        if (LocalPlayerLocator.TryGet(out GameObject player)) return player;
        LobbyPlayerMoveCtrl lobby = Object.FindFirstObjectByType<LobbyPlayerMoveCtrl>();
        return lobby ? lobby.gameObject : interactor;
    }

    private static string ReadModelId(GameObject player)
    {
        if (!player) return string.Empty;
        LobbyCharacterModelCtrl lobby = player.GetComponent<LobbyCharacterModelCtrl>();
        if (lobby)
        {
            if (!string.IsNullOrWhiteSpace(lobby.CurrentModelId)) return lobby.CurrentModelId;
        }
        PlayerCharacterModelCtrl combat = player.GetComponent<PlayerCharacterModelCtrl>();
        if (combat && !string.IsNullOrWhiteSpace(combat.CurrentModelId)) return combat.CurrentModelId;
        return "character.anbi";
    }

    private static string ResolveVisibleLobbyModel(GameObject player)
    {
        string[] names = { "Belle", "Ellen", "Zhuyuan", "Anbi" };
        for (int i = 0; i < names.Length; i++)
        {
            Transform model = FindChildNamed(player.transform, names[i]);
            if (model) return "character." + names[i].ToLowerInvariant();
        }
        return string.Empty;
    }

    private static Transform FindChildNamed(Transform root, string name)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
            if (children[i] != root && string.Equals(children[i].name, name, System.StringComparison.OrdinalIgnoreCase)) return children[i];
        return null;
    }

    private static async System.Threading.Tasks.Task<bool> ApplyModelAsync(GameObject player, string modelId)
    {
        if (!player || string.IsNullOrWhiteSpace(modelId)) return false;
        ResourceMgr resources = ResourceMgr.instance;
        try
        {
            await resources.InitializeAsync();
        }
        catch (System.Exception exception)
        {
            Debug.LogError($"首次切换初始化 Addressables 失败：{exception}", player);
            return false;
        }
        LobbyCharacterModelCtrl lobby = player.GetComponent<LobbyCharacterModelCtrl>();
        if (lobby && lobby.CurrentModelId != modelId)
        {
            for (int i = 0; i < 3 && lobby && lobby.CurrentModelId != modelId; i++)
            {
                await lobby.SwitchModelAsync(modelId);
                if (lobby.CurrentModelId != modelId) await System.Threading.Tasks.Task.Delay(100);
            }
            if (lobby && lobby.CurrentModelId != modelId) Debug.LogWarning("大厅模型切换未完成：" + modelId, lobby);
            return lobby && lobby.CurrentModelId == modelId;
        }
        PlayerCharacterModelCtrl combat = player.GetComponent<PlayerCharacterModelCtrl>();
        if (combat && combat.CurrentModelId != modelId)
        {
            for (int i = 0; i < 40 && combat && !combat.IsBodyReady; i++)
                await System.Threading.Tasks.Task.Delay(50);
            for (int i = 0; i < 3 && combat && combat.CurrentModelId != modelId; i++)
            {
                await combat.SwitchModelAsync(modelId);
                if (combat.CurrentModelId != modelId) await System.Threading.Tasks.Task.Delay(100);
            }
            if (combat && combat.CurrentModelId != modelId) Debug.LogWarning("战斗模型切换未完成：" + modelId, combat);
            return combat && combat.CurrentModelId == modelId;
        }
        return (lobby && lobby.CurrentModelId == modelId) ||
            (combat && combat.CurrentModelId == modelId);
    }

    private IEnumerator RestoreCursorAfterSwitch()
    {
        yield return null;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}
