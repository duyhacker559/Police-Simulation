using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// HUD riêng cho vụ án lớn (Major Case). Gồm hai phần, chỉ hiện những gì người chơi ĐÃ BIẾT (không chỉ đường):
///   • Khung gọn (luôn hiện): tên vụ (màu riêng), tình trạng trùm, số địa điểm / nhân vật / bằng chứng.
///     Nếu scene có MinorCaseHUD (Include Major Case bật) và Merge Into Case List bật → khung gọn TỰ ẨN, thay bằng MỘT dòng tóm tắt
///     nằm đầu danh sách vụ án của MinorCaseHUD (một khung chung, đỡ rối UI). Bảng vụ án vẫn mở bằng phím J.
///   • Bảng vụ án (bấm phím <see cref="toggleKey"/> hoặc nút): 3 trang
///       Locations — địa điểm đã biết + những ai đã biết ở đó;
///       People    — đầu mối (trạng thái + câu đã khai) và nghi phạm;
///       Evidence  — bằng chứng đã có, lấy từ ai / vật thể nào.
///
/// Dữ liệu do host đẩy xuống qua GameManager (MajorCaseSystem.PushHud → Rpc_MajorHud → ApplyChunk), nên client cũng thấy.
/// Không cần dựng prefab: nếu chưa có MajorCaseHUD trong scene, HUD TỰ TẠO Canvas riêng khi có dữ liệu đầu tiên.
///
/// ═══ TỰ TẠO UI ĐỂ CHỈNH STYLE ═══
/// Cách 1 (nhanh): đặt component này lên một GameObject rỗng trong scene Game, chuột phải vào tên component ▸ "Build Default UI".
///        Khung gọn + bảng vụ án được dựng thành object thật (và gán sẵn các ô) — sửa sprite / font / màu / vị trí tuỳ ý.
///        Bảng vụ án (Board Root) đang tắt: bật lên để chỉnh, game tự tắt lại khi chạy.
/// Cách 2 (tự làm hoàn toàn): dựng UI của bạn rồi kéo vào các ô bên dưới. Hai phần độc lập, làm phần nào cũng được:
///   • Khung gọn: Body Text (TMP, Rich Text) [+ Root = object bật/tắt cả khung; trống = chỉ bật/tắt Body Text].
///   • Bảng vụ án: Board Root (bật/tắt khi mở bảng, KHÔNG phải object chứa script này) + Board Text (TMP, Rich Text — nên nằm trong ScrollRect)
///     [+ Board Scroll, 3 Tab Buttons theo thứ tự Locations / People / Evidence, Close Board Button, Open Board Button].
/// Phần nào để trống thì HUD tự dựng phần đó khi chạy. Nội dung chữ (màu, đậm, xuống dòng) do script soạn bằng Rich Text;
/// font / cỡ chữ / màu nền do bạn chọn trên Body Text / Board Text.
/// </summary>
public class MajorCaseHUD : MonoBehaviour
{
    [Header("References (tuỳ chọn — trống = tự dựng UI)")]
    [Tooltip("Object bật/tắt cả khung gọn. Trống = dùng chính object này")]
    [SerializeField] GameObject root = null;
    [Tooltip("Một TMP_Text (Rich Text bật) hiển thị khung gọn")]
    [SerializeField] TMP_Text bodyText = null;
    [Tooltip("Bảng vụ án (tự làm UI): object bật/tắt khi mở bảng. KHÔNG được là object chứa script này. Cần cả Board Text")]
    [SerializeField] GameObject boardRoot = null;
    [Tooltip("Bảng vụ án: TMP_Text (Rich Text) hiển thị nội dung trang hiện tại")]
    [SerializeField] TMP_Text boardText = null;
    [Tooltip("Tuỳ chọn. ScrollRect chứa Board Text — được kéo về đầu khi đổi trang")]
    [SerializeField] ScrollRect boardScroll = null;
    [Tooltip("Tuỳ chọn. 3 nút trang theo thứ tự: Locations, People, Evidence (có thể để trống từng ô)")]
    [SerializeField] Button[] tabButtons = new Button[3];
    [Tooltip("Tuỳ chọn. Nút đóng bảng")]
    [SerializeField] Button closeBoardButton = null;
    [Tooltip("Tuỳ chọn. Nút mở / đóng bảng đặt ở khung gọn hoặc nơi khác")]
    [SerializeField] Button openBoardButton = null;

    [Header("Gộp vào danh sách vụ án")]
    [Tooltip("Có MinorCaseHUD trong scene → ẩn khung gọn riêng, đưa một dòng tóm tắt vào danh sách của nó. Không có MinorCaseHUD thì vẫn dùng khung gọn")]
    [SerializeField] bool mergeIntoCaseList = true;
    [Tooltip("Dòng tóm tắt (Rich Text). Token: {title} (đã tô màu vụ án), {status}, {time} (đã gồm khoảng trắng + ngoặc, trống nếu không có giờ), {key} (phím mở bảng), {people}, {evidence}, {locations}")]
    [SerializeField] string summaryFormat = "{title}  {status}{time}  <color=#7FB0E0>[{key}]</color>";

    [Header("Khung gọn (tự dựng khi không gán tham chiếu)")]
    [SerializeField] Vector2 anchoredPosition = new Vector2(16f, -140f);
    [Tooltip("Kích thước khung gọn mặc định (đơn vị canvas 1920x1080)")]
    [SerializeField] Vector2 compactSize = new Vector2(600f, 400f);
    [SerializeField] float compactTitleSize = 32f;
    [SerializeField] float compactFontSize = 24f;
    [SerializeField] int sortingOrder = 40;

    [Header("Style (giống UI Storage)")]
    [Tooltip("Tuỳ chọn. Font TMP của game (ví dụ font chữ vàng ở tiêu đề STORAGE). Trống = font mặc định")]
    [SerializeField] TMP_FontAsset uiFont = null;
    [SerializeField] Color frameColor = new Color(0.12f, 0.61f, 1f, 1f);        // viền xanh dương
    [SerializeField] Color panelColor = Color.white;                             // nền khung
    [SerializeField] Color slotColor = new Color(0.04f, 0.08f, 0.19f, 1f);       // ô navy đậm (thanh tiêu đề, ô thống kê, tab)
    [SerializeField] Color areaColor = new Color(0.85f, 0.93f, 1f, 1f);          // nền vùng nội dung bảng vụ án
    [SerializeField] Color buttonColor = new Color(1f, 0.58f, 0f, 1f);           // nút cam
    [Header("Màu chữ (trên nền sáng)")]
    [SerializeField] Color textMain = new Color(0.04f, 0.08f, 0.19f, 1f);
    [SerializeField] Color textHeading = new Color(0.05f, 0.10f, 0.62f, 1f);
    [SerializeField] Color textDim = new Color(0.38f, 0.43f, 0.52f, 1f);
    [SerializeField] Color textGood = new Color(0.10f, 0.58f, 0.27f, 1f);
    [SerializeField] Color textWarn = new Color(0.75f, 0.48f, 0f, 1f);
    [SerializeField] Color textBad = new Color(0.84f, 0.22f, 0.17f, 1f);
    [SerializeField] Color textLink = new Color(0.12f, 0.45f, 0.85f, 1f);

    [Header("Bảng vụ án")]
    [Tooltip("Phím mở / đóng bảng vụ án")]
    [SerializeField] KeyCode toggleKey = KeyCode.J;
    [SerializeField] Vector2 boardSize = new Vector2(820f, 560f);
    [SerializeField] float boardTextSize = 22f;
    [Tooltip("Tắt: không đụng vào màu nút trang (tự style bằng Button Transition / sprite của bạn)")]
    [SerializeField] bool useTabColors = true;
    [SerializeField] Color tabActiveColor = new Color(0.12f, 0.61f, 1f, 1f);
    [SerializeField] Color tabInactiveColor = new Color(0.04f, 0.08f, 0.19f, 1f);
    [Tooltip("Hiện dòng gợi ý phím ở cuối khung gọn")]
    [SerializeField] bool showKeyHint = true;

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

    /// <summary>Một dòng tóm tắt vụ án lớn cho MinorCaseHUD (null = không có vụ án lớn).</summary>
    public static string SummaryLine { get; private set; }

    /// <summary>MinorCaseHUD bật / tắt → tính lại việc gộp (hiện / ẩn khung gọn riêng).</summary>
    public static void Recheck() { if (_instance != null) _instance.Refresh(); }
    private static string[] _chunks;
    private static int _received;

    private CaseView _view;

    // Phần tử do UI dựng sẵn tạo ra (serialize để còn dùng được sau khi "Build Default UI" lưu vào scene)
    [SerializeField, HideInInspector] TMP_Text compactTitle = null;
    [SerializeField, HideInInspector] TMP_Text compactTime = null;
    [SerializeField, HideInInspector] TMP_Text[] statTexts = new TMP_Text[3];
    [SerializeField, HideInInspector] TMP_Text openBtnLabel = null;
    [SerializeField, HideInInspector] TMP_Text boardTitle = null;

    // Bảng vụ án
    private bool _boardWired, _compactWired;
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

        string payload = string.Concat(_chunks).Trim('\n');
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

    private void Awake()
    {
        if (boardRoot == gameObject)
        {
            Debug.LogError("[MajorCaseHUD] Board Root không được là object chứa script này. Hãy gán một object UI con.", this);
            boardRoot = null;
        }
        if (boardRoot != null && boardText != null) boardRoot.SetActive(false);   // bảng chỉ hiện khi mở
    }

    private void OnEnable() { _instance = this; EnsureUI(); Refresh(); }
    private void OnDisable() { if (_instance == this) { _instance = null; SummaryLine = null; MinorCaseHUD.NotifyMajorChanged(); } }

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
        if (_compactWired) return;
        if (openBoardButton != null) { openBoardButton.onClick.RemoveListener(ToggleBoard); openBoardButton.onClick.AddListener(ToggleBoard); }
        _compactWired = true;
    }

    /// <summary>Khung gọn chỉ được dựng khi cần (không dựng nếu đã gộp vào danh sách vụ án).</summary>
    private void EnsureCompact()
    {
        if (bodyText == null) BuildCompactUI(transform);
    }

    private void ToggleBoard() => SetBoardOpen(!_boardOpen);

    private const float FrameThickness = 4f;

    private static void EnsureEventSystem()
    {
        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    private static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
    }

    /// <summary>Khung viền xanh + nền sáng (giống panel Storage). Trả về khung ngoài; <paramref name="inner"/> là vùng nội dung.</summary>
    private RectTransform MakeFrame(Transform parent, string name, out RectTransform inner)
    {
        var outer = new GameObject(name, typeof(RectTransform), typeof(Image));
        outer.transform.SetParent(parent, false);
        outer.GetComponent<Image>().color = frameColor;

        var inn = new GameObject("Inner", typeof(RectTransform), typeof(Image));
        inn.transform.SetParent(outer.transform, false);
        inner = (RectTransform)inn.transform;
        Stretch(inner, FrameThickness, FrameThickness, FrameThickness, FrameThickness);
        inn.GetComponent<Image>().color = panelColor;
        return (RectTransform)outer.transform;
    }

    private TextMeshProUGUI MakeText(Transform parent, string name, float size, TextAlignmentOptions align, Color color, bool bold)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = align;
        t.color = color;
        t.richText = true;
        t.enableWordWrapping = true;
        t.raycastTarget = false;
        if (bold) t.fontStyle = FontStyles.Bold;
        if (uiFont != null) t.font = uiFont;
        return t;
    }

    private Button MakeButton(Transform parent, string label, Color bg, float fontSize, out TextMeshProUGUI labelText)
    {
        var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = bg;

        labelText = MakeText(go.transform, "Label", fontSize, TextAlignmentOptions.Center, Color.white, true);
        labelText.text = label;
        labelText.enableWordWrapping = false;
        Stretch((RectTransform)labelText.transform, 0f, 0f, 0f, 0f);
        return go.GetComponent<Button>();
    }

    private static Canvas MakeCanvas(Transform parent, string name, int order)
    {
        var canvasGo = new GameObject(name);
        canvasGo.transform.SetParent(parent, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    private static readonly Color StatNumberColor = new Color(1f, 0.82f, 0.12f, 1f);   // vàng như chữ "X20" / "STORAGE"

    /// <summary>Dựng khung gọn mặc định (600x400) dưới <paramref name="parent"/> và gán bodyText / root / nút mở bảng.</summary>
    private void BuildCompactUI(Transform parent)
    {
        Canvas canvas = MakeCanvas(parent, "MajorCaseHUD_Canvas", sortingOrder);

        RectTransform inner;
        RectTransform frame = MakeFrame(canvas.transform, "Panel", out inner);
        frame.anchorMin = frame.anchorMax = new Vector2(0f, 1f);
        frame.pivot = new Vector2(0f, 1f);
        frame.anchoredPosition = anchoredPosition;
        frame.sizeDelta = compactSize;
        frame.GetComponent<Image>().raycastTarget = false;     // khung không chặn chuột; chỉ nút mới bấm được
        inner.GetComponent<Image>().raycastTarget = false;

        var vlg = inner.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(10, 10, 10, 10);
        vlg.spacing = 8f;
        vlg.childControlWidth = true; vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

        // Thanh tiêu đề navy: tên vụ (màu vụ án) + thời gian còn lại
        var header = new GameObject("Header", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        header.transform.SetParent(inner, false);
        header.GetComponent<Image>().color = slotColor;
        header.GetComponent<Image>().raycastTarget = false;
        header.GetComponent<LayoutElement>().preferredHeight = 64f;

        var title = MakeText(header.transform, "Title", compactTitleSize, TextAlignmentOptions.MidlineLeft, Color.white, true);
        title.enableWordWrapping = false;
        title.overflowMode = TextOverflowModes.Ellipsis;
        Stretch((RectTransform)title.transform, 16f, 0f, 170f, 0f);
        compactTitle = title;

        var time = MakeText(header.transform, "Time", 28f, TextAlignmentOptions.MidlineRight, Color.white, true);
        time.enableWordWrapping = false;
        var trt = (RectTransform)time.transform;
        trt.anchorMin = new Vector2(1f, 0f); trt.anchorMax = new Vector2(1f, 1f); trt.pivot = new Vector2(1f, 0.5f);
        trt.sizeDelta = new Vector2(150f, 0f); trt.anchoredPosition = new Vector2(-16f, 0f);
        compactTime = time;

        // Tình trạng vụ án
        var body = MakeText(inner, "Body", compactFontSize, TextAlignmentOptions.TopLeft, textMain, false);
        body.overflowMode = TextOverflowModes.Ellipsis;
        var bodyLe = body.gameObject.AddComponent<LayoutElement>();
        bodyLe.flexibleHeight = 1f;
        bodyLe.minHeight = 60f;
        bodyText = body;

        // Ba ô thống kê (giống ô item navy của kho đồ)
        var stats = new GameObject("Stats", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        stats.transform.SetParent(inner, false);
        stats.GetComponent<LayoutElement>().preferredHeight = 96f;
        var hlg = stats.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childControlWidth = true; hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

        statTexts = new TMP_Text[3];
        for (int i = 0; i < 3; i++)
        {
            var tile = new GameObject("Stat_" + i, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            tile.transform.SetParent(stats.transform, false);
            tile.GetComponent<Image>().color = slotColor;
            tile.GetComponent<Image>().raycastTarget = false;
            tile.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var t = MakeText(tile.transform, "Value", 22f, TextAlignmentOptions.Center, Color.white, true);
            Stretch((RectTransform)t.transform, 4f, 4f, 4f, 4f);
            statTexts[i] = t;
        }

        // Nút mở bảng vụ án (cam)
        if (openBoardButton == null)
        {
            TextMeshProUGUI lbl;
            Button btn = MakeButton(inner, "CASE BOARD", buttonColor, 28f, out lbl);
            btn.GetComponent<LayoutElement>().preferredHeight = 56f;
            btn.onClick.AddListener(ToggleBoard);
            openBoardButton = btn;
            openBtnLabel = lbl;
            EnsureEventSystem();
        }

        bodyText = body;
        root = frame.gameObject;
    }

    private void Refresh()
    {
        bool has = !string.IsNullOrEmpty(_latest);
        bool merged = mergeIntoCaseList && MinorCaseHUD.HasMajorSlot;

        _view = has ? Parse(_latest) : null;
        SummaryLine = has ? ComposeSummary(_view) : null;

        if (has && !merged) EnsureCompact();
        if (bodyText != null)
        {
            bool showCompact = has && !merged;
            GameObject r = root != null ? root : bodyText.gameObject;
            if (r != gameObject) r.SetActive(showCompact);
            if (showCompact) RefreshCompact(); else bodyText.text = "";
        }

        if (!has) SetBoardOpen(false);
        else if (_boardOpen) RefreshBoard();

        MinorCaseHUD.NotifyMajorChanged();
    }

    // ── Bảng vụ án ──────────────────────────────────────────────────────

    private static Color HexColor(string hex)
    {
        return ColorUtility.TryParseHtmlString("#" + hex, out Color c) ? c : Color.white;
    }

    /// <summary>Ghi chữ cho khung gọn: phần tử dựng sẵn (tiêu đề, giờ, 3 ô thống kê, nút) + bodyText.</summary>
    private void RefreshCompact()
    {
        if (_view == null) return;
        CaseView v = _view;
        if (bodyText != null) bodyText.text = ComposeCompact(v);

        if (compactTitle != null) { compactTitle.text = Esc(v.title); compactTitle.color = HexColor(v.hex); }
        if (compactTime != null)
        {
            bool show = v.minutes >= 0;
            compactTime.gameObject.SetActive(show);
            if (show)
            {
                compactTime.text = FormatTime(v.minutes);
                compactTime.color = v.minutes <= urgentMinutes ? new Color(1f, 0.42f, 0.36f, 1f) : Color.white;
            }
        }

        if (statTexts != null && statTexts.Length >= 3 && statTexts[0] != null)
        {
            SetStat(statTexts[0], v.locations.Count, locationsLabel);
            SetStat(statTexts[1], v.contacts.Count + v.suspects.Count, peopleLabel);
            SetStat(statTexts[2], Mathf.Max(v.evidence.Count, v.evidenceCount), evidenceLabel);
        }

        if (openBtnLabel != null)
            openBtnLabel.text = (_boardOpen ? "CLOSE BOARD" : "CASE BOARD") + "  [" + toggleKey + "]";
    }

    private static void SetStat(TMP_Text t, int n, string label)
    {
        t.text = "<size=170%><color=#" + ColorUtility.ToHtmlStringRGB(StatNumberColor) + ">" + n + "</color></size>\n<size=75%>" + Esc(label).ToUpperInvariant() + "</size>";
    }

    private void SetBoardOpen(bool open)
    {
        if (open && _view == null) return;
        _boardOpen = open;
        if (open) { EnsureBoard(); RefreshBoard(); }
        if (boardRoot != null) boardRoot.SetActive(open);
        if (_view != null && bodyText != null) RefreshCompact();   // đổi gợi ý phím
    }

    private void SetPage(Page p)
    {
        _page = p;
        RefreshBoard();
        if (boardScroll != null) boardScroll.verticalNormalizedPosition = 1f;
    }

    private void RefreshBoard()
    {
        if (boardText == null || _view == null) return;
        if (useTabColors)
            for (int i = 0; i < _tabImages.Length; i++)
                if (_tabImages[i] != null) _tabImages[i].color = i == (int)_page ? tabActiveColor : tabInactiveColor;

        var sb = new StringBuilder();
        if (boardTitle != null)
        {
            boardTitle.text = Esc(_view.title);
            boardTitle.color = HexColor(_view.hex);
        }
        else
        {
            sb.Append("<b><size=115%><color=#").Append(_view.hex).Append('>').Append(Esc(_view.title)).Append("</color></size></b>\n\n");
        }
        switch (_page)
        {
            case Page.Locations: ComposeLocations(sb, _view); break;
            case Page.People: ComposePeople(sb, _view); break;
            default: ComposeEvidence(sb, _view); break;
        }
        boardText.text = sb.ToString().TrimEnd('\n');
    }

    private void EnsureBoard()
    {
        if (_boardWired) return;

        if (boardRoot == null || boardText == null) BuildBoardUI(transform);   // không tự làm → dùng bảng mặc định

        EnsureEventSystem();

        if (tabButtons == null || tabButtons.Length < 3) System.Array.Resize(ref tabButtons, 3);
        for (int i = 0; i < 3; i++)
        {
            Button b = tabButtons[i];
            if (b == null) continue;
            int idx = i;
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => SetPage((Page)idx));
            _tabImages[i] = b.targetGraphic as Image ?? b.GetComponent<Image>();
        }
        if (closeBoardButton != null) { closeBoardButton.onClick.RemoveAllListeners(); closeBoardButton.onClick.AddListener(() => SetBoardOpen(false)); }

        boardRoot.SetActive(false);
        // Chặn đánh suốt lúc bảng vụ án đang mở (cả UI tự dựng lẫn UI dựng sẵn / tự làm)
        AttackBlocker blocker = boardRoot.GetComponent<AttackBlocker>();
        if (blocker == null) blocker = boardRoot.AddComponent<AttackBlocker>();
        blocker.blockWhileActive = true;

        _boardWired = true;
    }

    /// <summary>Dựng bảng vụ án mặc định dưới <paramref name="parent"/> và gán boardRoot / boardText / boardScroll / nút.</summary>
    private void BuildBoardUI(Transform parent)
    {
        Canvas canvas = MakeCanvas(parent, "MajorCaseBoard_Canvas", sortingOrder + 1);

        RectTransform inner;
        RectTransform frame = MakeFrame(canvas.transform, "Board", out inner);
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
        frame.sizeDelta = boardSize;

        // Thanh tiêu đề navy: tên vụ + nút đóng cam
        var bar = new GameObject("TitleBar", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(inner, false);
        bar.GetComponent<Image>().color = slotColor;
        var brt = (RectTransform)bar.transform;
        brt.anchorMin = new Vector2(0f, 1f); brt.anchorMax = new Vector2(1f, 1f); brt.pivot = new Vector2(0.5f, 1f);
        brt.offsetMin = new Vector2(8f, -72f); brt.offsetMax = new Vector2(-8f, -8f);

        var title = MakeText(bar.transform, "Title", 34f, TextAlignmentOptions.MidlineLeft, Color.white, true);
        title.enableWordWrapping = false;
        title.overflowMode = TextOverflowModes.Ellipsis;
        Stretch((RectTransform)title.transform, 18f, 0f, 76f, 0f);
        boardTitle = title;

        TextMeshProUGUI closeLbl;
        closeBoardButton = MakeButton(bar.transform, "X", buttonColor, 28f, out closeLbl);
        var crt0 = (RectTransform)closeBoardButton.transform;
        crt0.anchorMin = new Vector2(1f, 0.5f); crt0.anchorMax = new Vector2(1f, 0.5f); crt0.pivot = new Vector2(1f, 0.5f);
        crt0.sizeDelta = new Vector2(56f, 48f); crt0.anchoredPosition = new Vector2(-8f, 0f);

        // Hàng tab (chia đều)
        var tabs = new GameObject("Tabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        tabs.transform.SetParent(inner, false);
        var hrt = (RectTransform)tabs.transform;
        hrt.anchorMin = new Vector2(0f, 1f); hrt.anchorMax = new Vector2(1f, 1f); hrt.pivot = new Vector2(0.5f, 1f);
        hrt.offsetMin = new Vector2(8f, -128f); hrt.offsetMax = new Vector2(-8f, -80f);
        var hlg = tabs.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childControlWidth = true; hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

        string[] labels = { locationsLabel, peopleLabel, evidenceLabel };
        tabButtons = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            TextMeshProUGUI lbl;
            tabButtons[i] = MakeButton(tabs.transform, labels[i].ToUpperInvariant(), tabInactiveColor, 24f, out lbl);
        }

        // Vùng cuộn
        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        scrollGo.transform.SetParent(inner, false);
        var srt = (RectTransform)scrollGo.transform;
        Stretch(srt, 8f, 8f, 8f, 136f);
        scrollGo.GetComponent<Image>().color = areaColor;   // raycast target để nhận lăn chuột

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
        cvlg.padding = new RectOffset(16, 16, 12, 12);
        cvlg.childControlWidth = true; cvlg.childControlHeight = true;
        cvlg.childForceExpandWidth = true; cvlg.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        boardText = MakeText(content.transform, "Text", boardTextSize, TextAlignmentOptions.TopLeft, textMain, false);

        boardScroll = scrollGo.GetComponent<ScrollRect>();
        boardScroll.viewport = vrt;
        boardScroll.content = crt;
        boardScroll.horizontal = false;
        boardScroll.vertical = true;
        boardScroll.movementType = ScrollRect.MovementType.Clamped;
        boardScroll.scrollSensitivity = 30f;

        boardRoot = canvas.gameObject;
        canvas.gameObject.AddComponent<AttackBlocker>().blockWhileActive = true;   // mở bảng thì không đánh được
        canvas.gameObject.SetActive(false);
    }

    /// <summary>Chuột phải vào component ▸ Build Default UI: dựng phần UI còn thiếu (khung gọn / bảng vụ án) thành object thật để tự chỉnh style.</summary>
    [ContextMenu("Build Default UI")]
    private void BuildDefaultUIFromMenu()
    {
        if (Application.isPlaying) { Debug.LogWarning("[MajorCaseHUD] Hãy dừng Play rồi mới Build Default UI (để UI được lưu vào scene).", this); return; }
        bool compactMissing = bodyText == null, boardMissing = boardRoot == null || boardText == null;
        if (!compactMissing && !boardMissing) { Debug.LogWarning("[MajorCaseHUD] Đã có đủ UI gán sẵn. Xoá các ô tham chiếu nếu muốn dựng lại.", this); return; }
        if (compactMissing) BuildCompactUI(transform);
        if (boardMissing) BuildBoardUI(transform);
#if UNITY_EDITOR
        EditorUtility.SetDirty(this);
        if (gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
        Debug.Log("[MajorCaseHUD] Đã dựng UI mặc định dưới object này. Bảng vụ án đang tắt — bật lên để chỉnh; khi chạy game tự tắt/bật đúng lúc.", this);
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

    private string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
    private string Col(Color c, string text) => "<color=#" + Hex(c) + ">" + text + "</color>";

    private string ComposeCompact(CaseView v)
    {
        var sb = new StringBuilder();

        // Không có thanh tiêu đề dựng sẵn (UI tự làm) → ghi tiêu đề + giờ vào chữ
        if (compactTitle == null)
        {
            sb.Append("<b><size=115%><color=#").Append(v.hex).Append('>').Append(Esc(v.title)).Append("</color></size></b>");
            if (v.minutes >= 0)
                sb.Append("   ").Append(Col(v.minutes <= urgentMinutes ? textBad : textDim, FormatTime(v.minutes)));
            sb.Append('\n');
        }

        // Tình trạng chung
        if (v.mode == 0)
        {
            string boss = null;
            foreach (Row s in v.suspects) if (s.boss) { boss = s.a; break; }
            if (boss != null) sb.Append("Ringleader: <b>").Append(Esc(boss)).Append("</b>\n");
            sb.Append(v.phase == 1 ? Col(textBad, "<b>Enough evidence — make the arrest!</b>")
                    : v.phase == 2 ? Col(textGood, "<b>Ringleader arrested.</b>")
                    : Col(textDim, "Build the case against them.")).Append('\n');
        }
        else
        {
            sb.Append("Ringleader: <b>unknown</b>\n");
            sb.Append(v.phase == 2 ? Col(textGood, "<b>Ringleader arrested.</b>") : Col(textDim, "Arrested so far: " + v.arrested)).Append('\n');
        }

        // Không có ô thống kê dựng sẵn → ghi số liệu vào chữ
        if (statTexts == null || statTexts.Length < 3 || statTexts[0] == null)
        {
            int people = v.contacts.Count + v.suspects.Count;
            int ev = Mathf.Max(v.evidence.Count, v.evidenceCount);
            sb.Append(Col(textDim, locationsLabel + " " + v.locations.Count
                + "  ·  " + peopleLabel + " " + people
                + "  ·  " + evidenceLabel + " " + ev)).Append('\n');
        }
        if (showKeyHint && openBtnLabel == null)
            sb.Append(Col(textLink, "[" + toggleKey + "] " + (_boardOpen ? "Close case board" : "Case board")));
        return sb.ToString().TrimEnd('\n');
    }

    /// <summary>Một dòng cho danh sách vụ án chung (MinorCaseHUD). Màu sáng vì danh sách đó nền tối.</summary>
    private string ComposeSummary(CaseView v)
    {
        string status;
        if (v.phase == 2) status = "<color=#8AE59A>ringleader arrested</color>";
        else if (v.mode == 0) status = v.phase == 1 ? "<color=#FF8A7A>make the arrest!</color>" : "build the case";
        else status = "arrested " + v.arrested;

        string time = "";
        if (v.minutes >= 0)
            time = "  <color=#" + (v.minutes <= urgentMinutes ? "FF5A4D" : "D0D0D0") + ">[" + FormatTime(v.minutes) + "]</color>";

        return summaryFormat
            .Replace("{title}", "<color=#" + v.hex + ">" + Esc(v.title) + "</color>")
            .Replace("{status}", status)
            .Replace("{time}", time)
            .Replace("{key}", toggleKey.ToString())
            .Replace("{people}", (v.contacts.Count + v.suspects.Count).ToString())
            .Replace("{evidence}", Mathf.Max(v.evidence.Count, v.evidenceCount).ToString())
            .Replace("{locations}", v.locations.Count.ToString());
    }

    private void ComposeLocations(StringBuilder sb, CaseView v)
    {
        if (v.locations.Count == 0) { sb.Append(Col(textDim, "No known locations yet.")); return; }

        foreach (Row l in v.locations)
        {
            bool done = l.state == 1;
            sb.Append("<b>").Append(Col(done ? textDim : textHeading, Esc(l.a))).Append("</b>");
            if (done) sb.Append("  ").Append(Col(textDim, "[done]"));
            sb.Append('\n');

            bool any = false;
            foreach (Row c in v.contacts)
                if (c.b == l.a) { sb.Append("   - ").Append(Esc(c.a)).Append("  ").Append(ContactState(c.state)).Append('\n'); any = true; }
            foreach (Row s in v.suspects)
                if (s.b == l.a) { sb.Append("   - ").Append(Esc(s.a)).Append("  ").Append(SuspectState(s.state)).Append('\n'); any = true; }
            if (!any) sb.Append("   ").Append(Col(textDim, "Nobody known here yet.")).Append('\n');
            sb.Append('\n');
        }
    }

    private void ComposePeople(StringBuilder sb, CaseView v)
    {
        if (v.contacts.Count == 0 && v.suspects.Count == 0) { sb.Append(Col(textDim, "You have not identified anyone yet.")); return; }

        if (v.contacts.Count > 0)
        {
            sb.Append("<b>").Append(Col(textHeading, Esc(contactsLabel))).Append("</b>\n");
            foreach (Row c in v.contacts)
            {
                sb.Append("- <b>").Append(Esc(c.a)).Append("</b>");
                if (!string.IsNullOrEmpty(c.b)) sb.Append(' ').Append(Col(textDim, "(" + Esc(c.b) + ")"));
                sb.Append("  ").Append(ContactState(c.state)).Append('\n');
                if (!string.IsNullOrEmpty(c.quote)) sb.Append("    <i>").Append(Col(textDim, "“" + Esc(c.quote) + "”")).Append("</i>\n");
            }
            sb.Append('\n');
        }

        if (v.suspects.Count > 0)
        {
            sb.Append("<b>").Append(Col(textHeading, Esc(suspectsLabel))).Append("</b>\n");
            foreach (Row s in v.suspects)
            {
                sb.Append("- <b>").Append(Esc(s.a)).Append("</b>");
                if (s.boss) sb.Append(' ').Append(Col(textWarn, "<b>[ringleader]</b>"));
                if (!string.IsNullOrEmpty(s.b)) sb.Append(' ').Append(Col(textDim, "(" + Esc(s.b) + ")"));
                sb.Append("  ").Append(SuspectState(s.state)).Append('\n');
            }
        }
    }

    private void ComposeEvidence(StringBuilder sb, CaseView v)
    {
        if (v.evidence.Count == 0) { sb.Append(Col(textDim, "No evidence collected yet.")); return; }

        for (int i = 0; i < v.evidence.Count; i++)
        {
            Ev e = v.evidence[i];
            sb.Append(i + 1).Append(". <b>").Append(Esc(e.label)).Append("</b>\n");
            if (!string.IsNullOrEmpty(e.from))
                sb.Append("    ").Append(Col(textDim, (e.kind == 1 ? "Found: " : "Testimony: ") + Esc(e.from))).Append('\n');
        }
    }

    private string ContactState(int state) =>
        state == 2 ? Col(textGood, "gave a lead") : state == 1 ? Col(textWarn, "talked") : Col(textDim, "not met");

    private string SuspectState(int state) =>
        state == 1 ? Col(textGood, "arrested") : Col(textBad, "at large");

    private static string FormatTime(int minutes)
    {
        int h = minutes / 60, m = minutes % 60;
        return h > 0 ? $"{h}h{m:00}m" : $"{m}m";
    }

    private static int I(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

    // Tên NPC / zone có thể chứa ký tự '<' làm hỏng rich text
    private static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
