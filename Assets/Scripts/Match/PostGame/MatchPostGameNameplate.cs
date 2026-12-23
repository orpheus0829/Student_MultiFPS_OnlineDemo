using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class MatchPostGameNameplate : MonoBehaviour
{
    [SerializeField, InspectorName("玩家名")] private TMP_Text _nameText;
    private Camera _camera;

    public void Bind(string playerName, bool friendly, Camera targetCamera)
    {
        _camera = targetCamera;
        if (!_nameText)
        {
            return;
        }
        _nameText.text = playerName ?? string.Empty;
        _nameText.color = friendly
            ? new Color(0.25f, 0.62f, 1f, 1f)
            : new Color(1f, 0.25f, 0.25f, 1f);
        _nameText.outlineColor = Color.black;
        _nameText.outlineWidth = 0.28f;
    }

    private void LateUpdate()
    {
        if (_camera)
        {
            transform.rotation = _camera.transform.rotation;
        }
    }
}
