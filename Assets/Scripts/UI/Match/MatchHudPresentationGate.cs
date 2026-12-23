using UnityEngine;

[DisallowMultipleComponent]
public sealed class MatchHudPresentationGate : MonoBehaviour
{
    [SerializeField, InspectorName("比赛玩法 UI 根节点")] private GameObject[] _gameplayRoots;
    [SerializeField, InspectorName("战绩与比分根节点")] private GameObject _scoreboardRoot;
    [SerializeField, InspectorName("动态战斗状态 HUD")] private PlayerCombatHudUI _combatHud;

    private bool[] _activeSnapshot;
    private bool _postMatchMode;

    public void SetPostMatchMode(bool enabledMode)
    {
        if (_postMatchMode == enabledMode)
        {
            return;
        }
        _postMatchMode = enabledMode;
        if (enabledMode)
        {
            _activeSnapshot = new bool[_gameplayRoots == null ? 0 : _gameplayRoots.Length];
            for (int i = 0; i < _activeSnapshot.Length; i++)
            {
                GameObject root = _gameplayRoots[i];
                _activeSnapshot[i] = root && root.activeSelf;
                if (root) root.SetActive(false);
            }
            if (_scoreboardRoot) _scoreboardRoot.SetActive(true);
            if (_combatHud) _combatHud.SetPostMatchHidden(true);
            return;
        }

        for (int i = 0; i < (_gameplayRoots == null ? 0 : _gameplayRoots.Length); i++)
        {
            if (_gameplayRoots[i])
            {
                bool active = _activeSnapshot != null && i < _activeSnapshot.Length &&
                    _activeSnapshot[i];
                _gameplayRoots[i].SetActive(active);
            }
        }
        _activeSnapshot = null;
        if (_combatHud) _combatHud.SetPostMatchHidden(false);
    }

    private void OnDisable()
    {
        if (_postMatchMode)
        {
            _postMatchMode = false;
            for (int i = 0; i < (_gameplayRoots == null ? 0 : _gameplayRoots.Length); i++)
            {
                if (_gameplayRoots[i] && _activeSnapshot != null && i < _activeSnapshot.Length)
                {
                    _gameplayRoots[i].SetActive(_activeSnapshot[i]);
                }
            }
            _activeSnapshot = null;
            if (_combatHud) _combatHud.SetPostMatchHidden(false);
        }
    }
}
