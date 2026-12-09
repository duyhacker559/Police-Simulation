using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Màn THẮNG khi giải xong vụ án lớn: tên vụ án (màu riêng) + vote "Continue" (random vụ án lớn mới) / "Leave" (về menu).
/// Tự dựng UI lúc cần, không cần prefab. GameManager (RPC) gọi Show / UpdateVotes / Hide trên mọi máy;
/// phiếu của máy này gửi lên host qua GameManager.CastWinVote. Host chốt kết quả (đa số / đủ phiếu / hết giờ).
/// Cần có EventSystem trong scene (game đã có sẵn cho menu / inventory) để bấm được nút.
/// </summary>
public static class MajorCaseWinUI
{
    private static GameObject _root;
    private static TMP_Text _tally, _timer;
    private static Button _continueBtn, _leaveBtn;
    private static TMP_Text _continueLabel, _leaveLabel;
    private static int _myVote;   // 0 chưa vote, 1 tiếp tục, 2 thôi

    private static readonly Color Dim = new Color(0f, 0f, 0f, 0.65f);
    private static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.96f);
    private static readonly Color BtnColor = new Color(0.22f, 0.24f, 0.30f, 1f);
    private static readonly Color BtnPicked = new Color(0.20f, 0.52f, 0.30f, 1f);

    public static void Show(string caseTitle, string colorHex, int seconds)
    {
        Hide();
        _myVote = 0;

        if (EventSystem.current == null)
            Debug.LogWarning("[MajorCaseWinUI] Scene không có EventSystem — không bấm được nút vote. Thêm một EventSystem vào scene.");

        _root = new GameObject("MajorCaseWinUI");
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

        NewText("Title", panel.transform, "CASE SOLVED", 54, FontStyles.Bold, ParseColor(colorHex));
        NewText("Case", panel.transform, Esc(caseTitle), 30, FontStyles.Normal, Color.white);
        NewText("Ask", panel.transform, "Continue with a new major case?", 24, FontStyles.Normal, new Color(0.82f, 0.82f, 0.85f));

        var row = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(panel.transform, false);
        var hlg = row.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 20f;
        hlg.childControlWidth = true; hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;
        row.GetComponent<LayoutElement>().preferredHeight = 64f;

        _continueBtn = NewButton("Continue", row.transform, "Continue", out _continueLabel);
        _leaveBtn = NewButton("Leave", row.transform, "Leave game", out _leaveLabel);
        _continueBtn.onClick.AddListener(() => Vote(true));
        _leaveBtn.onClick.AddListener(() => Vote(false));

        _tally = NewText("Tally", panel.transform, "", 22, FontStyles.Normal, new Color(0.85f, 0.85f, 0.88f));
        _timer = NewText("Timer", panel.transform, "", 20, FontStyles.Normal, new Color(0.65f, 0.65f, 0.7f));
        UpdateVotes(0, 0, 0, seconds);
    }

    public static void UpdateVotes(int cont, int leave, int total, int secondsLeft)
    {
        if (_root == null) return;
        if (_tally != null) _tally.text = total > 0 ? $"Continue {cont}   |   Leave {leave}   (of {total})" : "";
        if (_timer != null) _timer.text = $"Deciding in {secondsLeft}s — no vote or a tie means continue";
    }

    public static void Hide()
    {
        if (_root != null) Object.Destroy(_root);
        _root = null;
        _tally = _timer = _continueLabel = _leaveLabel = null;
        _continueBtn = _leaveBtn = null;
    }

    private static void Vote(bool cont)
    {
        _myVote = cont ? 1 : 2;
        if (GameManager.Instance != null) GameManager.Instance.CastWinVote(cont);

        if (_continueLabel != null) _continueLabel.text = _myVote == 1 ? "Continue  (your vote)" : "Continue";
        if (_leaveLabel != null) _leaveLabel.text = _myVote == 2 ? "Leave game  (your vote)" : "Leave game";
        if (_continueBtn != null) _continueBtn.image.color = _myVote == 1 ? BtnPicked : BtnColor;
        if (_leaveBtn != null) _leaveBtn.image.color = _myVote == 2 ? BtnPicked : BtnColor;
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

    private static Color ParseColor(string hex)
    {
        return ColorUtility.TryParseHtmlString("#" + hex, out Color c) ? c : new Color(0.7f, 0.45f, 0.95f);
    }

    private static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
