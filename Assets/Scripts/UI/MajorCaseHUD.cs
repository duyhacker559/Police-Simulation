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
    [Tooltip("Tắt: không đụng vào màu nút trang (tự style bằng Button Transition / sprite của bạn)")]
    [SerializeField] bool useTabColors = true;
    [SerializeField] Color tabActive = new Color(0.22f, 0.44f, 0.68f, 1f);
    [SerializeField] Color tabInactive = new Color(0.20f, 0.23f, 0.29f, 1f);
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

    /// <summary>Dựng khung gọn mặc định dưới <paramref name="parent"/> và gán bodyText / root.</summary>
    private void BuildCompactUI(Transform parent)
    {
        var canvasGo = new GameObject("MajorCaseHUD_Canvas");
        canvasGo.transform.SetParent(parent, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        panel.transform.SetParent(canvasGo.transform, false);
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
        var tmp = textGo.GetComponent<TextMeshProUGUI>();
        tmp.fontSize = fontSize;
        tmp.richText = true;
        tmp.enableWordWrapping = true;
        tmp.raycastTarget = false;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.TopLeft;
        bodyText = tmp;
        root = panel;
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
            bodyText.text = showCompact ? ComposeCompact(_view) : "";
        }

        if (!has) SetBoardOpen(false);
        else if (_boardOpen) RefreshBoard();

        MinorCaseHUD.NotifyMajorChanged();
    }

    // ── Bảng vụ án ──────────────────────────────────────────────────────

    private void SetBoardOpen(bool open)
    {
        if (open && _view == null) return;
        _boardOpen = open;
        if (open) { EnsureBoard(); RefreshBoard(); }
        if (boardRoot != null) boardRoot.SetActive(open);
        if (_view != null && bodyText != null) bodyText.text = ComposeCompact(_view);   // đổi gợi ý phím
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
                if (_tabImages[i] != null) _tabImages[i].color = i == (int)_page ? tabActive : tabInactive;

        var sb = new StringBuilder();
        sb.Append("<b><size=115%><color=#").Append(_view.hex).Append('>').Append(Esc(_view.title)).Append("</color></size></b>\n\n");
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

        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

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
        _boardWired = true;
    }

    /// <summary>Dựng bảng vụ án mặc định dưới <paramref name="parent"/> và gán boardRoot / boardText / boardScroll / nút.</summary>
    private void BuildBoardUI(Transform parent)
    {
        var canvasGo = new GameObject("MajorCaseBoard_Canvas");
        canvasGo.transform.SetParent(parent, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder + 1;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        var panelGo = new GameObject("Board", typeof(RectTransform), typeof(Image));
        panelGo.transform.SetParent(canvasGo.transform, false);
        var prt = (RectTransform)panelGo.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = boardSize;
        panelGo.GetComponent<Image>().color = boardBackground;

        // Hàng tab
        var header = new GameObject("Tabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        header.transform.SetParent(panelGo.transform, false);
        var hrt = (RectTransform)header.transform;
        hrt.anchorMin = new Vector2(0f, 1f); hrt.anchorMax = new Vector2(1f, 1f); hrt.pivot = new Vector2(0.5f, 1f);
        hrt.offsetMin = new Vector2(12f, -52f); hrt.offsetMax = new Vector2(-12f, -10f);
        var hlg = header.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childControlWidth = true; hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = true;

        string[] labels = { locationsLabel, peopleLabel, evidenceLabel };
        tabButtons = new Button[3];
        for (int i = 0; i < 3; i++) tabButtons[i] = MakeButton(header.transform, labels[i], 150f);
        var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
        spacer.transform.SetParent(header.transform, false);
        spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
        closeBoardButton = MakeButton(header.transform, "X", 44f);
        closeBoardButton.GetComponent<Image>().color = new Color(0.58f, 0.22f, 0.22f, 1f);

        // Vùng cuộn
        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        scrollGo.transform.SetParent(panelGo.transform, false);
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
        var tmp = textGo.GetComponent<TextMeshProUGUI>();
        tmp.fontSize = boardFontSize;
        tmp.richText = true;
        tmp.enableWordWrapping = true;
        tmp.raycastTarget = false;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.TopLeft;
        boardText = tmp;

        boardScroll = scrollGo.GetComponent<ScrollRect>();
        boardScroll.viewport = vrt;
        boardScroll.content = crt;
        boardScroll.horizontal = false;
        boardScroll.vertical = true;
        boardScroll.movementType = ScrollRect.MovementType.Clamped;
        boardScroll.scrollSensitivity = 30f;

        boardRoot = canvasGo;
        canvasGo.SetActive(false);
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

    private static Button MakeButton(Transform parent, string label, float width)
    {
        var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().preferredWidth = width;
        go.GetComponent<Image>().color = new Color(0.20f, 0.23f, 0.29f, 1f);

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
        return go.GetComponent<Button>();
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
        if (showKeyHint) sb.Append("<color=#7FB0E0>[").Append(toggleKey).Append("] ").Append(_boardOpen ? "Close case board" : "Case board").Append("</color>");
        return sb.ToString().TrimEnd('\n');
    }

    /// <summary>Một dòng cho danh sách vụ án chung (MinorCaseHUD).</summary>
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
