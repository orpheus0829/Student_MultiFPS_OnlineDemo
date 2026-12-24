using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class ScoreboardPlayerRowUI : MonoBehaviour
{
    [SerializeField] private Image _background;
    [SerializeField] private Image _teamStripe;
    [SerializeField] private TMP_Text _rankText;
    [SerializeField] private TMP_Text _nameText;
    [SerializeField] private Image _portrait;
    [SerializeField] private Image _primaryWeaponSilhouette;
    [SerializeField] private LayoutElement _nameLayout;
    [SerializeField] private Image _deadIcon;
    [SerializeField] private Image _deadOverlay;
    [SerializeField] private TMP_Text _killsText;
    [SerializeField] private TMP_Text _deathsText;
    [SerializeField] private TMP_Text _assistsText;
    [SerializeField] private TMP_Text _scoreText;

    private int _ping = -1;

    public void SetPing(int ping)
    {
        _ping = ping;
    }

    public void Bind(int rank, string playerName, int kills, int deaths, int assists,
        int score, bool friendly, bool local, bool alive, bool roomOnly, bool showLifeState = true)
    {
        gameObject.SetActive(true);
        Color side = friendly
            ? new Color32(82, 164, 255, 255)
            : new Color32(255, 103, 91, 255);
        if (_teamStripe) _teamStripe.color = side;
        if (_background)
            _background.color = local
                ? new Color(side.r, side.g, side.b, 0.2f)
                : new Color(1f, 1f, 1f, rank % 2 == 0 ? 0.055f : 0.025f);
        if (_rankText) _rankText.text = rank.ToString("00");
        if (_nameText)
        {
            string suffix = local ? "  <color=#FFE174>你</color>" : string.Empty;
            if (_ping >= 0)
            {
                suffix += "  <color=#8AA0B8>" + _ping + "ms</color>";
            }
            _nameText.text = playerName + suffix;
            _nameText.color = local ? Color.white : new Color32(224, 226, 231, 255);
            if (_nameLayout)
            {
                _nameLayout.preferredWidth = Mathf.Clamp(_nameText.preferredWidth, 40f, 500f);
            }
        }
        bool showDeath = showLifeState && !roomOnly && !alive;
        if (_deadIcon)
        {
            _deadIcon.gameObject.SetActive(showDeath);
        }
        if (_deadOverlay)
        {
            _deadOverlay.gameObject.SetActive(showDeath);
        }
        SetStatVisible(_killsText, !roomOnly, kills.ToString());
        SetStatVisible(_deathsText, !roomOnly, deaths.ToString());
        SetStatVisible(_assistsText, !roomOnly, assists.ToString());
        SetStat(_scoreText, roomOnly ? "在线" : score.ToString());
        if (_scoreText) _scoreText.color = roomOnly
            ? new Color32(120, 208, 151, 255)
            : new Color32(255, 225, 116, 255);
    }

    public void Clear()
    {
        _ping = -1;
        SetIdentityVisuals(null, null, false);
        gameObject.SetActive(false);
    }

    public void SetIdentityVisuals(Sprite portrait, Sprite primaryWeapon, bool showWeapon)
    {
        if (_portrait)
        {
            _portrait.sprite = portrait;
            _portrait.gameObject.SetActive(portrait);
        }
        if (_primaryWeaponSilhouette)
        {
            _primaryWeaponSilhouette.sprite = primaryWeapon;
            _primaryWeaponSilhouette.gameObject.SetActive(showWeapon && primaryWeapon);
        }
    }

    private static void SetStat(TMP_Text text, string value)
    {
        if (text)
        {
            text.text = value;
        }
    }

    private static void SetStatVisible(TMP_Text text, bool visible, string value)
    {
        if (!text)
        {
            return;
        }

        text.gameObject.SetActive(visible);
        if (visible)
        {
            text.text = value;
        }
    }
}
