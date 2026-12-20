using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Màn THUA: lý do + vote "Restart" (nạp lại scene Game) / "Main menu" (về menu).
/// Tự dựng UI lúc cần, không cần prefab. GameManager (RPC) gọi Show / UpdateVotes / Hide trên mọi máy;
/// phiếu của máy này gửi lên host qua GameManager.CastLoseVote. Host chốt kết quả (đa số / đủ phiếu / hết giờ).
/// Cần có EventSystem trong scene (game đã có sẵn cho menu / inventory) để bấm được nút.
/// </summary>
public static class GameOverUI
{
    private static GameObject _root;
    private static TMP_Text _tally, _timer;
    private static Button _restartBtn, _menuBtn;
    private static TMP_Text _restartLabel, _menuLabel;
    private static int _myVote;   // 0 chưa vote, 1 chơi lại, 2 về menu

    private static readonly Color Dim = new Color(0f, 0f, 0f, 0.65f);
    private static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.96f);
    private static readonly Color BtnColor = new Color(0.22f, 0.24f, 0.30f, 1f);
    private static readonly Color BtnPicked = new Color(0.20f, 0.52f, 0.30f, 1f);

    /// <summary>Màn thua đang hiện trên máy này (PlayerUI dùng để tắt FallenScreen).</summary>
    public static bool IsShown => _root != null;

    public static void Show(string reason, int seconds)
    {
        Hide();
        _myVote = 0;

        if (EventSystem.current == null)
            Debug.LogWarning("[GameOverUI] Scene không có EventSystem — không bấm được nút vote. Thêm một EventSystem vào scene.");

        _root = new GameObject("GameOverUI");
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        _root.AddComponent<GraphicRaycaster>();

        // Nền mờ chặn click xuống game
        var dim = NewImage("Dim", _root.transform, Dim);
        Stretch((RectTransform)dim.transform);

        var panel = NewImage("Panel", _root.transform, PanelColor);
        var prt = (RectTransform)panel.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(620f, 0f);
        var vlg = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(32, 32, 28, 28);
        vlg.spacing = 14f;
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true; vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
        panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        NewText("Title", panel.transform, "GAME OVER", 54, FontStyles.Bold, new Color(0.90f, 0.25f, 0.25f));
        if (!string.IsNullOrEmpty(reason)) NewText("Reason", panel.transform, Esc(reason), 26, FontStyles.Normal, Color.white);
        NewText("Ask", panel.transform, "Restart the game or return to the main menu?", 24, FontStyles.Normal, new Color(0.82f, 0.82f, 0.85f));

        var row = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(panel.transform, false);
        var hlg = row.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 20f;
        hlg.childControlWidth = true; hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;
        row.GetComponent<LayoutElement>().preferredHeight = 64f;

        _restartBtn = NewButton("Restart", row.transform, "Restart", out _restartLabel);
        _menuBtn = NewButton("Menu", row.transform, "Main menu", out _menuLabel);
        _restartBtn.onClick.AddListener(() => Vote(true));
        _menuBtn.onClick.AddListener(() => Vote(false));

        _tally = NewText("Tally", panel.transform, "", 22, FontStyles.Normal, new Color(0.85f, 0.85f, 0.88f));
        _timer = NewText("Timer", panel.transform, "", 20, FontStyles.Normal, new Color(0.65f, 0.65f, 0.7f));
        UpdateVotes(0, 0, 0, seconds);
    }

    public static void UpdateVotes(int restart, int menu, int total, int secondsLeft)
    {
        if (_root == null) return;
        if (_tally != null) _tally.text = total > 0 ? $"Restart {restart}   |   Main menu {menu}   (of {total})" : "";
        if (_timer != null) _timer.text = $"Deciding in {secondsLeft}s — no vote or a tie means main menu";
    }

    public static void Hide()
    {
        if (_root != null) Object.Destroy(_root);
        _root = null;
        _tally = _timer = _restartLabel = _menuLabel = null;
        _restartBtn = _menuBtn = null;
    }

    private static void Vote(bool restart)
    {
        _myVote = restart ? 1 : 2;
        if (GameManager.Instance != null) GameManager.Instance.CastLoseVote(restart);

        if (_restartLabel != null) _restartLabel.text = _myVote == 1 ? "Restart  (your vote)" : "Restart";
        if (_menuLabel != null) _menuLabel.text = _myVote == 2 ? "Main menu  (your vote)" : "Main menu";
        if (_restartBtn != null) _restartBtn.image.color = _myVote == 1 ? BtnPicked : BtnColor;
        if (_menuBtn != null) _menuBtn.image.color = _myVote == 2 ? BtnPicked : BtnColor;
    }

    // ── Dựng UI ─────────────────────────────────────────────────────────

    private static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private static TMP_Text NewText(string name, Transform parent, string text, float size, FontStyles style, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = true;
        t.raycastTarget = false;
        return t;
    }

    private static Button NewButton(string name, Transform parent, string label, out TMP_Text labelText)
    {
        var img = NewImage(name, parent, BtnColor);
        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var colors = btn.colors;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        btn.colors = colors;

        labelText = NewText("Label", img.transform, label, 24, FontStyles.Bold, Color.white);
        Stretch((RectTransform)labelText.transform);
        return btn;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
