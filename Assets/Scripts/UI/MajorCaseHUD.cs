using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// HUD riêng cho vụ án lớn (Major Case). Gồm hai phần, chỉ hiện những gì người chơi ĐÃ BIẾT (không chỉ đường):
///   • Khung gọn (luôn hiện): tên vụ (màu riêng), tình trạng trùm, số địa điểm / nhân vật / bằng chứng.
///   • Bảng vụ án (bấm phím <see cref="toggleKey"/> hoặc nút): 3 trang
///       Locations — địa điểm đã biết + những ai đã biết ở đó;
///       People    — đầu mối (trạng thái + câu đã khai) và nghi phạm;
///       Evidence  — bằng chứng đã có, lấy từ ai / vật thể nào.
///
/// Dữ liệu do host đẩy xuống qua GameManager (MajorCaseSystem.PushHud → Rpc_MajorHud → ApplyChunk), nên client cũng thấy.
/// Không cần dựng prefab: nếu chưa có MajorCaseHUD trong scene, HUD TỰ TẠO Canvas riêng khi có dữ liệu đầu tiên.
/// Muốn tự đặt vị trí khung gọn: thêm component này vào một object UI và kéo Body Text (và Root nếu cần) trong Inspector.
/// Bảng vụ án luôn tự dựng (Canvas riêng, không chặn di chuyển của người chơi).
/// </summary>
public class MajorCaseHUD : MonoBehaviour
{
    [Header("References (tuỳ chọn — trống = tự dựng UI)")]
    [Tooltip("Object bật/tắt cả khung gọn. Trống = dùng chính object này")]
    [SerializeField] GameObject root = null;
    [Tooltip("Một TMP_Text (Rich Text bật) hiển thị khung gọn")]
    [SerializeField] TMP_Text bodyText = null;

    [Header("Khung gọn (tự dựng khi không gán tham chiếu)")]
    [SerializeField] Vector2 anchoredPosition = new Vector2(16f, -140f);
    [SerializeField] float width = 300f;
    [SerializeField] float fontSize = 17f;
    [SerializeField] Color background = new Color(0f, 0f, 0f, 0.55f);
    [SerializeField] int sortingOrder = 40;

    [Header("Bảng vụ án")]
    [Tooltip("Phím mở / đóng bảng vụ án")]
    [SerializeField] KeyCode toggleKey = KeyCode.J;
    [SerializeField] Vector2 boardSize = new Vector2(780f, 520f);
    [SerializeField] float boardFontSize = 20f;
    [SerializeField] Color boardBackground = new Color(0.06f, 0.07f, 0.10f, 0.96f);
    [SerializeField] Color tabActive = new Color(0.22f, 0.44f, 0.68f, 1f);
    [SerializeField] Color tabInactive = new Color(0.20f, 0.23f, 0.29f, 1f);

    [Header("Text")]
    [SerializeField] string locationsLabel = "Locations";
    [SerializeField] string peopleLabel = "People";
    [SerializeField] string evidenceLabel = "Evidence";
    [SerializeField] string contactsLabel = "Contacts";
    [SerializeField] string suspectsLabel = "Suspects";
    [Tooltip("Số phút trong game còn lại để tiêu đề thời gian chuyển đỏ")]
    [SerializeField, Min(0)] int urgentMinutes = 60;

    private enum Page { Locations, People, Evidence }

    private struct Row { public string a, b, quote; public int state; public bool boss; }
    private struct Ev { public string label, from; public int kind; }

    private class CaseView
    {
        public string title = "", hex = "FFFFFF";
        public int mode, minutes = -1, phase, evidenceCount, arrested;
        public readonly List<Row> locations = new List<Row>();
        public readonly List<Row> contacts = new List<Row>();
        public readonly List<Row> suspects = new List<Row>();
        public readonly List<Ev> evidence = new List<Ev>();
    }

    private static string _latest = "";
    private static MajorCaseHUD _instance;
    private static string[] _chunks;
    private static int _received;

    private CaseView _view;
    private GameObject _autoRoot;

    // Bảng vụ án
    private GameObject _boardCanvas;
    private GameObject _boardPanel;
    private TMP_Text _boardText;
    private ScrollRect _boardScroll;
    private readonly Image[] _tabImages = new Image[3];
    private Page _page = Page.Locations;
    private bool _boardOpen;

    /// <summary>GameManager gọi khi nhận một mảnh payload từ host (part 0..parts-1, theo thứ tự). Đủ mảnh mới áp dụng.</summary>
    public static void ApplyChunk(int part, int parts, string chunk)
    {
        if (parts <= 0) return;
        if (part == 0 || _chunks == null || _chunks.Length != parts) { _chunks = new string[parts]; _received = 0; }
        if (part < 0 || part >= parts) return;
        if (_chunks[part] == null) _received++;
        _chunks[part] = chunk ?? "";
        if (_received < parts) return;

        string payload = string.Join("\n", _chunks).Trim('\n');
        _chunks = null; _received = 0;
        Apply(payload);
    }

    /// <summary>Áp dụng payload đầy đủ (rỗng = ẩn HUD).</summary>
    public static void Apply(string payload)
    {
        _latest = payload ?? "";

        // Chưa có HUD nào trong scene mà có dữ liệu → tự tạo
        if (_instance == null && _latest.Length > 0)
        {
            var go = new GameObject("MajorCaseHUD");
            go.AddComponent<MajorCaseHUD>();   // OnEnable tự đăng ký + dựng UI
        }
        if (_instance != null) _instance.Refresh();
    }

    private void OnEnable() { _instance = this; EnsureUI(); Refresh(); }
    private void OnDisable() { if (_instance == this) _instance = null; }

    private void OnDestroy()
    {
        if (_autoRoot != null) Destroy(_autoRoot);
        if (_boardCanvas != null) Destroy(_boardCanvas);
    }

    private void Update()
    {
        if (string.IsNullOrEmpty(_latest)) return;
        if (Input.GetKeyDown(toggleKey) && !IsTyping()) SetBoardOpen(!_boardOpen);
    }

    /// <summary>
    /// Zone (tên GameObject BoxCollider2D trong NpcSpawner.zones) có đang nằm trong "Locations" của vụ án lớn không.
    /// cleared = địa điểm đã hết việc. Bản đồ (CityMapUI) dùng để tô nổi các địa điểm vụ án mà người chơi ĐÃ BIẾT.
    /// </summary>
    public static bool TryGetKnownLocation(string zoneName, out bool cleared)
    {
        cleared = false;
        if (_instance == null || _instance._view == null || string.IsNullOrEmpty(zoneName)) return false;
        string key = zoneName.Trim();
        if (key.Length > 22) key = key.Substring(0, 22);   // payload cắt tên zone ở 22 ký tự (MajorCaseSystem.Clean)
        foreach (Row l in _instance._view.locations)
            if (string.Equals(l.a, key, System.StringComparison.OrdinalIgnoreCase)) { cleared = l.state == 1; return true; }
        return false;
    }

    private static bool IsTyping()
    {
        EventSystem es = EventSystem.current;
        GameObject sel = es != null ? es.currentSelectedGameObject : null;
        return sel != null && (sel.GetComponent<TMP_InputField>() != null || sel.GetComponent<InputField>() != null);
    }

    // ── Khung gọn ───────────────────────────────────────────────────────

    private void EnsureUI()
    {
        if (bodyText != null) return;

        // Canvas riêng, nằm dưới object này
        _autoRoot = new GameObject("MajorCaseHUD_Canvas");
        _autoRoot.transform.SetParent(transform, false);
        var canvas = _autoRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = _autoRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        panel.transform.SetParent(_autoRoot.transform, false);
        var rt = (RectTransform)panel.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = anchoredPosition;
        rt.sizeDelta = new Vector2(width, 0f);
        var img = panel.GetComponent<Image>();
        img.color = background;
        img.raycastTarget = false;
        var vlg = panel.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(12, 12, 10, 10);
        vlg.childControlWidth = true; vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
        panel.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var textGo = new GameObject("Body", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(panel.transform, false);
        bodyText = textGo.GetComponent<TextMeshProUGUI>();
        bodyText.fontSize = fontSize;
        bodyText.richText = true;
        bodyText.enableWordWrapping = true;
        bodyText.raycastTarget = false;
        bodyText.color = Color.white;
        bodyText.alignment = TextAlignmentOptions.TopLeft;

        if (root == null) root = panel;
    }

    private void Refresh()
    {
        if (bodyText == null) return;

        bool show = !string.IsNullOrEmpty(_latest);
        GameObject r = root != null ? root : bodyText.gameObject;
        if (r != gameObject) r.SetActive(show);
        if (!show)
        {
            bodyText.text = "";
            _view = null;
            SetBoardOpen(false);
            return;
        }

        _view = Parse(_latest);
        bodyText.text = ComposeCompact(_view);
        if (_boardOpen) RefreshBoard();
    }

    // ── Bảng vụ án ──────────────────────────────────────────────────────

    private void SetBoardOpen(bool open)
    {
        if (open && _view == null) return;
        _boardOpen = open;
        if (open) { EnsureBoard(); RefreshBoard(); }
        if (_boardCanvas != null) _boardCanvas.SetActive(open);
        if (_view != null && bodyText != null) bodyText.text = ComposeCompact(_view);   // đổi gợi ý phím
    }

    private void SetPage(Page p)
    {
        _page = p;
        RefreshBoard();
        if (_boardScroll != null) _boardScroll.verticalNormalizedPosition = 1f;
    }

    private void RefreshBoard()
    {
        if (_boardText == null || _view == null) return;
        for (int i = 0; i < _tabImages.Length; i++)
            if (_tabImages[i] != null) _tabImages[i].color = i == (int)_page ? tabActive : tabInactive;

        var sb = new StringBuilder();
        sb.Append("<b><size=115%><color=#").Append(_view.hex).Append('>').Append(Esc(_view.title)).Append("</color></size></b>\n\n");
        switch (_page)
        {
            case Page.Locations: ComposeLocations(sb, _view); break;
            case Page.People: ComposePeople(sb, _view); break;
            default: ComposeEvidence(sb, _view); break;
        }
        _boardText.text = sb.ToString().TrimEnd('\n');
    }

    private void EnsureBoard()
    {
        if (_boardCanvas != null) return;

        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        _boardCanvas = new GameObject("MajorCaseBoard_Canvas");
        _boardCanvas.transform.SetParent(transform, false);
        var canvas = _boardCanvas.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder + 1;
        var scaler = _boardCanvas.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        _boardCanvas.AddComponent<GraphicRaycaster>();

        _boardPanel = new GameObject("Board", typeof(RectTransform), typeof(Image));
        _boardPanel.transform.SetParent(_boardCanvas.transform, false);
        var prt = (RectTransform)_boardPanel.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = boardSize;
        _boardPanel.GetComponent<Image>().color = boardBackground;

        // Hàng tab
        var header = new GameObject("Tabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        header.transform.SetParent(_boardPanel.transform, false);
        var hrt = (RectTransform)header.transform;
        hrt.anchorMin = new Vector2(0f, 1f); hrt.anchorMax = new Vector2(1f, 1f); hrt.pivot = new Vector2(0.5f, 1f);
        hrt.offsetMin = new Vector2(12f, -52f); hrt.offsetMax = new Vector2(-12f, -10f);
        var hlg = header.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childControlWidth = true; hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = true;

        string[] labels = { locationsLabel, peopleLabel, evidenceLabel };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            _tabImages[i] = MakeButton(header.transform, labels[i], 150f, () => SetPage((Page)idx));
        }
        var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
        spacer.transform.SetParent(header.transform, false);
        spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
        Image close = MakeButton(header.transform, "X", 44f, () => SetBoardOpen(false));
        close.color = new Color(0.58f, 0.22f, 0.22f, 1f);

        // Vùng cuộn
        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        scrollGo.transform.SetParent(_boardPanel.transform, false);
        var srt = (RectTransform)scrollGo.transform;
        srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
        srt.offsetMin = new Vector2(12f, 12f); srt.offsetMax = new Vector2(-12f, -60f);
        scrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);   // raycast target để nhận lăn chuột

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewport.transform.SetParent(scrollGo.transform, false);
        var vrt = (RectTransform)viewport.transform;
        vrt.anchorMin = Vector2.zero; vrt.anchorMax = Vector2.one; vrt.offsetMin = vrt.offsetMax = Vector2.zero;

        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        var crt = (RectTransform)content.transform;
        crt.anchorMin = new Vector2(0f, 1f); crt.anchorMax = new Vector2(1f, 1f); crt.pivot = new Vector2(0.5f, 1f);
        crt.offsetMin = crt.offsetMax = Vector2.zero;
        var cvlg = content.GetComponent<VerticalLayoutGroup>();
        cvlg.padding = new RectOffset(12, 12, 10, 10);
        cvlg.childControlWidth = true; cvlg.childControlHeight = true;
        cvlg.childForceExpandWidth = true; cvlg.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(content.transform, false);
        _boardText = textGo.GetComponent<TextMeshProUGUI>();
        _boardText.fontSize = boardFontSize;
        _boardText.richText = true;
        _boardText.enableWordWrapping = true;
        _boardText.raycastTarget = false;
        _boardText.color = Color.white;
        _boardText.alignment = TextAlignmentOptions.TopLeft;

        _boardScroll = scrollGo.GetComponent<ScrollRect>();
        _boardScroll.viewport = vrt;
        _boardScroll.content = crt;
        _boardScroll.horizontal = false;
        _boardScroll.vertical = true;
        _boardScroll.movementType = ScrollRect.MovementType.Clamped;
        _boardScroll.scrollSensitivity = 30f;

        _boardCanvas.SetActive(false);
    }

    private static Image MakeButton(Transform parent, string label, float width, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().preferredWidth = width;
        var img = go.GetComponent<Image>();
        img.color = new Color(0.20f, 0.23f, 0.29f, 1f);
        go.GetComponent<Button>().onClick.AddListener(onClick);

        var t = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        t.transform.SetParent(go.transform, false);
        var trt = (RectTransform)t.transform;
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
        var tmp = t.GetComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 20f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return img;
    }

    // ── Phân tích payload ───────────────────────────────────────────────

    private static CaseView Parse(string payload)
    {
        var v = new CaseView();
        foreach (string line in payload.Split('\n'))
        {
            string[] p = line.Split('\t');
            if (p.Length == 0) continue;
            switch (p[0])
            {
                case "H":
                    if (p.Length < 9) break;
                    v.title = p[1]; v.hex = p[2];
                    v.mode = I(p[3]); v.minutes = I(p[4]); v.phase = I(p[5]); v.evidenceCount = I(p[6]); v.arrested = I(p[7]);
                    break;
                case "L":
                    if (p.Length >= 3) v.locations.Add(new Row { a = p[1], state = I(p[2]) });
                    break;
                case "C":
                    if (p.Length >= 4) v.contacts.Add(new Row { a = p[1], b = p[2], state = I(p[3]), quote = p.Length >= 5 ? p[4] : "" });
                    break;
                case "S":
                    if (p.Length >= 4) v.suspects.Add(new Row { a = p[1], b = p[2], state = I(p[3]), boss = p.Length >= 5 && p[4] == "1" });
                    break;
                case "E":
                    if (p.Length >= 2) v.evidence.Add(new Ev { label = p[1], from = p.Length >= 3 ? p[2] : "", kind = p.Length >= 4 ? I(p[3]) : 0 });
                    break;
            }
        }
        return v;
    }

    // ── Soạn nội dung ───────────────────────────────────────────────────

    private string ComposeCompact(CaseView v)
    {
        var sb = new StringBuilder();

        // Tiêu đề (màu riêng của vụ án) + thời gian
        sb.Append("<b><size=115%><color=#").Append(v.hex).Append('>').Append(Esc(v.title)).Append("</color></size></b>");
        if (v.minutes >= 0)
        {
            string col = v.minutes <= urgentMinutes ? "FF5A4D" : "D0D0D0";
            sb.Append("   <color=#").Append(col).Append('>').Append(FormatTime(v.minutes)).Append("</color>");
        }
        sb.Append('\n');

        // Tình trạng chung
        if (v.mode == 0)
        {
            string boss = null;
            foreach (Row s in v.suspects) if (s.boss) { boss = s.a; break; }
            if (boss != null) sb.Append("Ringleader: <b>").Append(Esc(boss)).Append("</b>\n");
            sb.Append(v.phase == 1 ? "<color=#FF8A7A>Enough evidence — make the arrest!</color>"
                    : v.phase == 2 ? "<color=#8AE59A>Ringleader arrested.</color>"
                    : "<color=#C8C8C8>Build the case against them.</color>").Append('\n');
        }
        else
        {
            sb.Append("Ringleader: <b>unknown</b>\n");
            sb.Append(v.phase == 2 ? "<color=#8AE59A>Ringleader arrested.</color>" : "<color=#C8C8C8>Arrested so far: " + v.arrested + "</color>").Append('\n');
        }

        int people = v.contacts.Count + v.suspects.Count;
        int ev = Mathf.Max(v.evidence.Count, v.evidenceCount);
        sb.Append("<color=#9A9A9A>").Append(locationsLabel).Append(' ').Append(v.locations.Count)
          .Append("  ·  ").Append(peopleLabel).Append(' ').Append(people)
          .Append("  ·  ").Append(evidenceLabel).Append(' ').Append(ev).Append("</color>\n");
        sb.Append("<color=#7FB0E0>[").Append(toggleKey).Append("] ").Append(_boardOpen ? "Close case board" : "Case board").Append("</color>");
        return sb.ToString();
    }

    private void ComposeLocations(StringBuilder sb, CaseView v)
    {
        if (v.locations.Count == 0) { sb.Append("<color=#9A9A9A>No known locations yet.</color>"); return; }

        foreach (Row l in v.locations)
        {
            bool done = l.state == 1;
            sb.Append("<b>").Append(done ? "<color=#8A8A8A>" : "<color=#E8E8E8>").Append(Esc(l.a)).Append("</color></b>");
            if (done) sb.Append("  <color=#8A8A8A>[done]</color>");
            sb.Append('\n');

            bool any = false;
            foreach (Row c in v.contacts)
                if (c.b == l.a) { sb.Append("   - ").Append(Esc(c.a)).Append("  ").Append(ContactState(c.state)).Append('\n'); any = true; }
            foreach (Row s in v.suspects)
                if (s.b == l.a) { sb.Append("   - ").Append(Esc(s.a)).Append("  ").Append(SuspectState(s.state)).Append('\n'); any = true; }
            if (!any) sb.Append("   <color=#9A9A9A>Nobody known here yet.</color>\n");
            sb.Append('\n');
        }
    }

    private void ComposePeople(StringBuilder sb, CaseView v)
    {
        if (v.contacts.Count == 0 && v.suspects.Count == 0) { sb.Append("<color=#9A9A9A>You have not identified anyone yet.</color>"); return; }

        if (v.contacts.Count > 0)
        {
            sb.Append("<b><color=#E8E8E8>").Append(Esc(contactsLabel)).Append("</color></b>\n");
            foreach (Row c in v.contacts)
            {
                sb.Append("- <b>").Append(Esc(c.a)).Append("</b>");
                if (!string.IsNullOrEmpty(c.b)) sb.Append(" <color=#9A9A9A>(").Append(Esc(c.b)).Append(")</color>");
                sb.Append("  ").Append(ContactState(c.state)).Append('\n');
                if (!string.IsNullOrEmpty(c.quote)) sb.Append("    <i><color=#C8C8C8>“").Append(Esc(c.quote)).Append("”</color></i>\n");
            }
            sb.Append('\n');
        }

        if (v.suspects.Count > 0)
        {
            sb.Append("<b><color=#E8E8E8>").Append(Esc(suspectsLabel)).Append("</color></b>\n");
            foreach (Row s in v.suspects)
            {
                sb.Append("- <b>").Append(Esc(s.a)).Append("</b>");
                if (s.boss) sb.Append(" <color=#F2D16B>[ringleader]</color>");
                if (!string.IsNullOrEmpty(s.b)) sb.Append(" <color=#9A9A9A>(").Append(Esc(s.b)).Append(")</color>");
                sb.Append("  ").Append(SuspectState(s.state)).Append('\n');
            }
        }
    }

    private void ComposeEvidence(StringBuilder sb, CaseView v)
    {
        if (v.evidence.Count == 0) { sb.Append("<color=#9A9A9A>No evidence collected yet.</color>"); return; }

        for (int i = 0; i < v.evidence.Count; i++)
        {
            Ev e = v.evidence[i];
            sb.Append(i + 1).Append(". <b>").Append(Esc(e.label)).Append("</b>\n");
            if (!string.IsNullOrEmpty(e.from))
                sb.Append("    <color=#9A9A9A>").Append(e.kind == 1 ? "Found: " : "Testimony: ").Append(Esc(e.from)).Append("</color>\n");
        }
    }

    private static string ContactState(int state) =>
        state == 2 ? "<color=#8AE59A>gave a lead</color>" : state == 1 ? "<color=#F2D16B>talked</color>" : "<color=#C8C8C8>not met</color>";

    private static string SuspectState(int state) =>
        state == 1 ? "<color=#8AE59A>arrested</color>" : "<color=#FF8A7A>at large</color>";

    private static string FormatTime(int minutes)
    {
        int h = minutes / 60, m = minutes % 60;
        return h > 0 ? $"{h}h{m:00}m" : $"{m}m";
    }

    private static int I(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

    // Tên NPC / zone có thể chứa ký tự '<' làm hỏng rich text
    private static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
