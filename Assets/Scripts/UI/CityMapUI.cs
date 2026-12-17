using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// Bản đồ toàn thành phố, mở bằng phím M. Hiện mọi công trình (NpcSpawner.zones — mỗi zone là địa chỉ một công trình)
/// và cho người chơi đặt MỘT điểm đến (waypoint) để đi tới đó.
///
/// Người chơi:
///   • M: mở / đóng (Esc, nút X cũng đóng).      • Lăn chuột: zoom.      • Kéo chuột: di chuyển bản đồ.
///   • Nhấn trái vào công trình: đặt điểm đến (nhấn lại đúng công trình đó = bỏ).  • Nhấn trái chỗ trống: điểm tự do.
///   • Nhấn phải: bỏ điểm đến.   Tối đa 1 điểm đến; tới nơi thì tự bỏ. Hiện cả trên bản đồ lẫn minimap.
///   • Công trình vụ án lớn mà người chơi ĐÃ BIẾT được tô nổi (MajorCaseHUD); bản đồ không tiết lộ NPC / bằng chứng ở đâu.
///
/// ═══ TỰ TẠO UI ĐỂ CHỈNH STYLE ═══
/// Cách 1 (nhanh): tạo một GameObject rỗng trong scene Game, thêm component CityMapUI, bấm chuột phải vào tên component ▸
///        "Build Default UI" → toàn bộ UI mặc định được dựng thành object thật trong scene (và gán sẵn mọi ô). Sau đó đổi
///        sprite, font, màu, kích thước... tuỳ ý. Mẫu công trình / icon nằm ở "Templates" (đang tắt) — sửa trực tiếp hoặc kéo ra thành prefab.
/// Cách 2 (tự làm hoàn toàn): dựng UI của bạn rồi kéo vào các ô bên dưới. BẮT BUỘC: Root, Viewport, Map Image. Các ô còn lại tuỳ chọn.
///        Root là object UI được bật/tắt khi mở/đóng bản đồ — KHÔNG phải object đang chứa script này.
///        Map Image (RawImage) nằm trong Viewport: script tự đặt kích thước / neo / zoom cho nó; Viewport nên cắt phần thừa (Rect Mask 2D).
/// Không đặt component vào scene = UI mặc định tự dựng khi chơi (như trước, không chỉnh style được).
/// </summary>
public class CityMapUI : MonoBehaviour
{
    [Header("Điều khiển")]
    [SerializeField] KeyCode toggleKey = KeyCode.M;
    [SerializeField, Min(1f)] float maxZoom = 5f;
    [Tooltip("Tốc độ zoom mỗi nấc lăn chuột. Nhỏ = zoom chậm, mượt hơn (bản cũ ≈ 0.14)")]
    [SerializeField, Range(0.01f, 0.5f)] float zoomSpeed = 0.06f;
    [Tooltip("Tới gần điểm đến (điểm tự do) trong bán kính này thì tự bỏ điểm đến")]
    [SerializeField, Min(0.5f)] float arrivalRadius = 3f;

    [Header("Vùng bản đồ")]
    [Tooltip("Tự tính từ mọi công trình (zone) + vị trí người chơi")]
    [SerializeField] bool useManualBounds = false;
    [Tooltip("Dùng khi Use Manual Bounds bật: vùng thế giới (x, y, width, height) hiện trên bản đồ")]
    [SerializeField] Rect manualBounds = new Rect(-100f, -100f, 200f, 200f);
    [Tooltip("Lề thêm quanh các công trình (tỉ lệ theo cạnh dài nhất)")]
    [SerializeField, Range(0f, 0.5f)] float boundsPadding = 0.12f;
    [SerializeField, Range(256, 4096)] int maxTextureSize = 2048;

    [Header("Ẩn UI khi mở bản đồ")]
    [Tooltip("Các CanvasGroup bị ẩn (alpha = 0, không bấm được) trong lúc bản đồ đang mở, tự hiện lại đúng trạng thái cũ khi đóng. Đừng đưa Root của bản đồ vào đây")]
    [SerializeField] List<CanvasGroup> hideWhileMapOpen = new List<CanvasGroup>();

    [Header("Layer được vẽ lên bản đồ")]
    [Tooltip("Tắt: camera bản đồ vẽ các layer giống camera chính. Bật: chỉ vẽ các layer chọn ở Render Layers (tự chọn hoàn toàn)")]
    [SerializeField] bool useCustomLayers = false;
    [Tooltip("Chỉ dùng khi Use Custom Layers bật: tick các layer muốn hiện trên bản đồ")]
    [SerializeField] LayerMask renderLayers = ~0;
    [Tooltip("Chỉ dùng khi Use Custom Layers tắt: loại layer Minimap và UI khỏi bản đồ (marker minimap đã có icon riêng)")]
    [SerializeField] bool hideMinimapAndUiLayers = true;
    [Tooltip("Chỉ dùng khi Use Custom Layers tắt: các layer bị loại thêm khỏi bản đồ so với camera chính")]
    [SerializeField] LayerMask extraHiddenLayers = 0;

    [Header("Ô công trình & nhãn tên")]
    [Tooltip("Cộng thêm vào kích thước mỗi ô (đơn vị UI ở zoom 1, chia đều hai phía) để ô nhỏ không quá bé / khó bấm")]
    [SerializeField, Min(0f)] float cellExtraSize = 4f;
    [Tooltip("Kích thước tối thiểu của ô (đơn vị UI ở zoom 1). Ô nhỏ hơn sẽ được nới ra tới mức này")]
    [SerializeField, Min(0f)] float cellMinSize = 14f;
    [Tooltip("Nhãn tên chỉ hiện khi chuột cách ô trong bán kính này (đơn vị UI ở zoom 1, đo từ mép ô; chuột ở trong ô = 0). 0 = luôn hiện")]
    [SerializeField, Min(0f)] float labelShowRadius = 120f;
    [Tooltip("Bật: bán kính nhân theo mức zoom (zoom 3x → bán kính 3x, luôn bao cùng một vùng bản đồ). Tắt: bán kính cố định trên màn hình")]
    [SerializeField] bool scaleRadiusWithZoom = true;
    [Tooltip("Cỡ chữ nhãn trên màn hình, GIỮ NGUYÊN khi zoom. 0 = dùng cỡ chữ của mẫu. Nhãn luôn tắt Auto Size")]
    [SerializeField, Min(0f)] float labelFontSize = 18f;
    [Tooltip("Chiều rộng tối đa của nhãn (đơn vị UI trên màn hình) trước khi xuống dòng")]
    [SerializeField, Min(20f)] float labelMaxWidth = 220f;
    [Tooltip("Tuỳ chọn. Lớp chứa nhãn (con của Map Image, nằm trên các ô). Trống = tự tạo. Nhãn phải là CON của mẫu ô để được tách ra lớp này")]
    [SerializeField] RectTransform labelsParent = null;

    [Header("UI của bạn (trống = dùng UI mặc định)")]
    [Tooltip("BẮT BUỘC (tự làm UI). Object UI bật/tắt khi mở/đóng bản đồ. Không được là object chứa script này")]
    [SerializeField] GameObject root = null;
    [Tooltip("BẮT BUỘC (tự làm UI). Khung nhìn chứa bản đồ — nên có Rect Mask 2D để cắt phần thừa khi zoom")]
    [SerializeField] RectTransform viewport = null;
    [Tooltip("BẮT BUỘC (tự làm UI). RawImage hiện hình bản đồ, là con của Viewport. Script tự đặt kích thước / neo / zoom")]
    [SerializeField] RawImage mapImage = null;
    [Tooltip("Tuỳ chọn. Nơi đặt các ô công trình (con của Map Image). Trống = tự tạo")]
    [SerializeField] RectTransform cellsParent = null;
    [Tooltip("Tuỳ chọn. Nơi đặt icon người chơi / điểm đến (con của Map Image, nằm trên ô công trình). Trống = tự tạo")]
    [SerializeField] RectTransform iconsParent = null;
    [Tooltip("Tuỳ chọn. Chữ gợi ý / tên công trình đang trỏ chuột")]
    [SerializeField] TMP_Text hintText = null;
    [Tooltip("Tuỳ chọn. Chữ hiện điểm đến hiện tại và khoảng cách")]
    [SerializeField] TMP_Text waypointText = null;
    [Tooltip("Tuỳ chọn. Nút đóng bản đồ")]
    [SerializeField] Button closeButton = null;
    [Tooltip("Tuỳ chọn. Nút bỏ điểm đến")]
    [SerializeField] Button clearButton = null;

    [Header("Mẫu (trống = mẫu mặc định)")]
    [Tooltip("Mẫu một ô công trình: RectTransform có Image ở gốc (nhận chuột), tuỳ chọn Outline và một TMP_Text làm nhãn (ở gốc hoặc con). Script đặt neo theo vị trí công trình")]
    [SerializeField] RectTransform zoneCellPrefab = null;
    [Tooltip("Icon người chơi của máy này (script đặt vị trí, giữ kích thước cố định khi zoom)")]
    [SerializeField] RectTransform localPlayerIconPrefab = null;
    [Tooltip("Icon người chơi khác")]
    [SerializeField] RectTransform otherPlayerIconPrefab = null;
    [Tooltip("Icon điểm đến")]
    [SerializeField] RectTransform waypointIconPrefab = null;

    [Header("Màu ô công trình")]
    [Tooltip("Tắt: không đụng vào màu Image / Outline của mẫu (tự style hoàn toàn); chỉ còn xử lý click / hover")]
    [SerializeField] bool useStateColors = true;
    [SerializeField] Color normalFill = new Color(0.40f, 0.55f, 0.75f, 0.16f);
    [SerializeField] Color normalEdge = new Color(0.60f, 0.75f, 0.95f, 0.70f);
    [Tooltip("Địa điểm vụ án lớn mà người chơi đã biết")]
    [SerializeField] Color knownFill = new Color(1f, 0.82f, 0.25f, 0.32f);
    [SerializeField] Color knownEdge = new Color(1f, 0.88f, 0.40f, 1f);
    [Tooltip("Địa điểm vụ án lớn đã hết việc")]
    [SerializeField] Color clearedFill = new Color(0.35f, 0.80f, 0.45f, 0.20f);
    [SerializeField] Color clearedEdge = new Color(0.45f, 0.90f, 0.55f, 0.80f);
    [Tooltip("Công trình đang là điểm đến")]
    [SerializeField] Color selectedFill = new Color(1f, 0.35f, 0.90f, 0.40f);
    [SerializeField] Color selectedEdge = new Color(1f, 0.55f, 0.95f, 1f);
    [Tooltip("Cộng thêm vào độ đục khi trỏ chuột")]
    [SerializeField, Range(0f, 1f)] float hoverAlphaBoost = 0.22f;

    [Header("Chữ (hỗ trợ Rich Text)")]
    [SerializeField] string hintDefault = "<color=#9AA7B8>Click: set destination  ·  Right click: remove  ·  Scroll: zoom  ·  Drag: pan  ·  [{0}] close</color>";
    [Tooltip("{0} = tên công trình đang trỏ chuột")]
    [SerializeField] string hintHover = "<b>{0}</b>   <color=#9AA7B8>Click: set destination</color>";
    [Tooltip("{0} = tên điểm đến, {1} = khoảng cách (m)")]
    [SerializeField] string waypointFormat = "<color=#FF8AEA>Destination:</color> <b>{0}</b>  ·  {1} m";
    [SerializeField] string noWaypointText = "<color=#9AA7B8>No destination set</color>";
    [SerializeField] string customPointName = "Custom point";

    [Header("UI mặc định (chỉ dùng khi tự dựng)")]
    [SerializeField] string title = "City Map";
    [SerializeField] Vector2 windowSize = new Vector2(1500f, 900f);
    [SerializeField] int sortingOrder = 70;

    // Bố cục UI mặc định (đơn vị canvas 1920×1080)
    private const float HeaderH = 60f, FooterH = 56f, Margin = 12f;

    public static bool IsOpen { get; private set; }

    private static int _closedFrame = -1;
    /// <summary>PauseMenu hỏi: Esc frame này đã dành cho bản đồ (đang mở, hoặc vừa đóng) → đừng mở menu tạm dừng.</summary>
    public static bool BlocksPause => IsOpen || _closedFrame == Time.frameCount;

    private static CityMapUI _instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { IsOpen = false; _closedFrame = -1; _instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (_instance != null) return;
        var go = new GameObject("CityMapUI");
        DontDestroyOnLoad(go);
        go.AddComponent<CityMapUI>()._autoBoot = true;
    }

    // ── Dữ liệu một công trình trên bản đồ ───────────────────────────────
    private class Cell
    {
        public BoxCollider2D zone;
        public string name;
        public Bounds bounds;
        public Image img;
        public Outline outline;
        public bool hover;
        public TMP_Text label;          // nhãn nổi (null nếu nhãn nằm ngay gốc mẫu ô)
        public RectTransform labelRt;
        public Vector2 center;          // tâm ô, đơn vị local của Map (pivot giữa)
        public Vector2 halfSize;        // nửa kích thước ô (đã cộng size thêm), đơn vị local của Map
    }

    private readonly List<Cell> _cells = new List<Cell>();

    // Camera + texture
    private Camera _cam;
    private RenderTexture _rt;
    private Bounds _world;          // vùng thế giới hiện trên bản đồ (x, y)

    // UI runtime
    private bool _autoBoot;
    private bool _uiReady;
    private Canvas _canvas;
    private RectTransform _content;   // = mapImage.rectTransform
    private RectTransform _localIcon, _wpIcon;
    private readonly List<RectTransform> _otherIcons = new List<RectTransform>();

    // Trạng thái
    private float _zoom = 1f;
    private float _labelZoom = 1f;
    private Vector2 _contentSize;
    private bool _wpFromZone;
    private BoxCollider2D _wpZone;
    private string _wpLabel = "";
    private float _refreshTimer;
    private string _hoverName = "";
    private string _lastHint = "", _lastWp = "";

    private bool HasCustomUi => root != null && viewport != null && mapImage != null && root != gameObject;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            if (_instance._autoBoot) Destroy(_instance.gameObject);   // UI đặt trong scene thay bản tự tạo
            else { Destroy(gameObject); return; }
        }
        _instance = this;

        if (root == gameObject)
        {
            Debug.LogError("[CityMapUI] Root không được là object chứa script này (tắt Root sẽ tắt luôn script). Hãy gán một object UI con.", this);
            root = null;
        }
        if (HasCustomUi) root.SetActive(false);
    }

    private void OnDestroy()
    {
        RestoreHiddenGroups();
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
        if (_instance == this) { _instance = null; IsOpen = false; }
    }

    // ── Vòng lặp ────────────────────────────────────────────────────────

    private void Update()
    {
        bool inGame = NpcSpawner.Instance != null && Game.localPlayer != null;
        if (!inGame)
        {
            if (IsOpen) Close();
            if (MapMarkers.HasWaypoint) ClearWaypoint();
            return;
        }

        CheckArrival();

        bool menuBlocked = PlayerUI.inInventory || PlayerUI.inShop || InteractionHUD.InterrogationOpen;
        if (IsOpen && menuBlocked) { Close(); return; }
        // isChatting có thể bị kẹt true (ô chat mất focus mà không báo) → chỉ chặn khi thật sự đang gõ trong một ô nhập
        if (PlayerUI.isChatting && IsTypingInField()) return;

        if (Input.GetKeyDown(toggleKey))
        {
            if (IsOpen) Close();
            else if (!menuBlocked) Open();
        }
        else if (IsOpen && Input.GetKeyDown(KeyCode.Escape)) Close();

        if (!IsOpen) return;

        UpdateIcons();
        UpdateLabels();
        _refreshTimer -= Time.unscaledDeltaTime;
        if (_refreshTimer <= 0f) { _refreshTimer = 0.5f; RefreshCells(); }
        RefreshFooter();
    }

    private static bool IsTypingInField()
    {
        UnityEngine.EventSystems.EventSystem es = UnityEngine.EventSystems.EventSystem.current;
        GameObject sel = es != null ? es.currentSelectedGameObject : null;
        if (sel == null) return false;
        TMPro.TMP_InputField tmp = sel.GetComponent<TMPro.TMP_InputField>();
        if (tmp != null) return tmp.isFocused;
        UnityEngine.UI.InputField legacy = sel.GetComponent<UnityEngine.UI.InputField>();
        return legacy != null && legacy.isFocused;
    }

    private void Open()
    {
        EnsureUI();
        if (!_uiReady) return;

        var anim = root.GetComponent<CanvasGroupControl>();
        if (anim != null) anim.Open();
        else root.SetActive(true);
        Canvas.ForceUpdateCanvases();   // để viewport.rect có kích thước thật trước khi tính khung bản đồ
        if (!BuildMap()) { root.SetActive(false); return; }

        HideGroups();
        _cam.enabled = true;
        IsOpen = true;
        _refreshTimer = 0f;
        _hoverName = "";
        _lastHint = _lastWp = "";
        UpdateIcons();
        UpdateLabels();
        RefreshCells();
        RefreshFooter();
    }

    private void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _closedFrame = Time.frameCount;
        if (_cam != null) _cam.enabled = false;
        if (root != null)
        {
            var anim = root.GetComponent<CanvasGroupControl>();
            if (anim != null) anim.Close();
            else root.SetActive(false);
        }
        RestoreHiddenGroups();
    }

    // ── Ẩn / hiện CanvasGroup khác khi bản đồ mở ────────────────────────

    // Trạng thái gốc của các group đang bị ẩn để trả lại đúng khi đóng
    private readonly Dictionary<CanvasGroup, (float alpha, bool interactable, bool blocks)> _hiddenBackup
        = new Dictionary<CanvasGroup, (float, bool, bool)>();

    private void HideGroups()
    {
        foreach (CanvasGroup g in hideWhileMapOpen)
        {
            if (g == null || _hiddenBackup.ContainsKey(g)) continue;   // trùng trong list → chỉ backup 1 lần
            if (root != null && g.gameObject == root) continue;        // không tự ẩn bản đồ
            _hiddenBackup[g] = (g.alpha, g.interactable, g.blocksRaycasts);
            g.alpha = 0f;
            g.interactable = false;
            g.blocksRaycasts = false;
        }
    }

    private void RestoreHiddenGroups()
    {
        foreach (var kv in _hiddenBackup)
        {
            CanvasGroup g = kv.Key;
            if (g == null) continue;
            g.alpha = kv.Value.alpha;
            g.interactable = kv.Value.interactable;
            g.blocksRaycasts = kv.Value.blocks;
        }
        _hiddenBackup.Clear();
    }

    // ── Dựng bản đồ ─────────────────────────────────────────────────────

    private bool BuildMap()
    {
        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner == null) return false;

        // Công trình = NPC zone
        _cells.Clear();
        for (int i = cellsParent.childCount - 1; i >= 0; i--) Destroy(cellsParent.GetChild(i).gameObject);
        if (labelsParent != null)
            for (int i = labelsParent.childCount - 1; i >= 0; i--) Destroy(labelsParent.GetChild(i).gameObject);

        var zones = new List<BoxCollider2D>();
        foreach (BoxCollider2D z in spawner.zones) if (z != null) zones.Add(z);

        Vector2 playerPos = Game.localPlayer != null ? (Vector2)Game.localPlayer.transform.position : Vector2.zero;

        // Vùng thế giới
        if (useManualBounds && manualBounds.width > 0.1f && manualBounds.height > 0.1f)
        {
            _world = new Bounds(manualBounds.center, new Vector3(manualBounds.width, manualBounds.height, 1f));
        }
        else
        {
            var b = new Bounds(new Vector3(playerPos.x, playerPos.y, 0f), Vector3.zero);
            foreach (BoxCollider2D z in zones) b.Encapsulate(ZoneBounds(z));
            float pad = Mathf.Max(b.size.x, b.size.y) * boundsPadding;
            b.Expand(new Vector3(pad * 2f, pad * 2f, 0f));
            if (b.size.x < 20f || b.size.y < 20f) b.Expand(new Vector3(Mathf.Max(0f, 20f - b.size.x), Mathf.Max(0f, 20f - b.size.y), 0f));
            _world = b;
        }

        SetupCamera();

        // Khung chứa bản đồ: vừa khít viewport ở zoom 1
        Vector2 vp = ViewportSize();
        float s = Mathf.Min(vp.x / _world.size.x, vp.y / _world.size.y);
        _contentSize = new Vector2(_world.size.x * s, _world.size.y * s);
        _content.anchorMin = _content.anchorMax = _content.pivot = new Vector2(0.5f, 0.5f);
        _content.sizeDelta = _contentSize;
        _content.anchoredPosition = Vector2.zero;
        _content.localScale = Vector3.one;
        _zoom = 1f;
        _labelZoom = 1f;

        // Công trình lớn vẽ trước, nhỏ vẽ sau (nhỏ nằm trên nên bấm trúng được)
        zones.Sort((a, c) => (ZoneBounds(c).size.x * ZoneBounds(c).size.y).CompareTo(ZoneBounds(a).size.x * ZoneBounds(a).size.y));
        foreach (BoxCollider2D z in zones) AddCell(z);

        return true;
    }

    private void SetupCamera()
    {
        if (_cam == null)
        {
            var go = new GameObject("CityMapCamera");
            go.transform.SetParent(transform, false);
            _cam = go.AddComponent<Camera>();
            _cam.orthographic = true;
            _cam.enabled = false;
            _cam.depth = -50f;
            _cam.allowHDR = false;
            _cam.allowMSAA = false;
            _cam.useOcclusionCulling = false;
        }

        Camera main = Camera.main;
        int mask;
        if (useCustomLayers) mask = renderLayers.value;   // tự chọn hoàn toàn
        else
        {
            mask = main != null ? main.cullingMask : ~0;
            if (hideMinimapAndUiLayers)
            {
                int minimapLayer = LayerMask.NameToLayer("Minimap");
                int uiLayer = LayerMask.NameToLayer("UI");
                if (minimapLayer >= 0) mask &= ~(1 << minimapLayer);   // marker minimap tự có icon riêng trên bản đồ này
                if (uiLayer >= 0) mask &= ~(1 << uiLayer);
            }
            mask &= ~extraHiddenLayers.value;
        }
        _cam.cullingMask = mask;

        if (main != null)
        {
            _cam.clearFlags = main.clearFlags == CameraClearFlags.Skybox ? CameraClearFlags.SolidColor : main.clearFlags;
            _cam.backgroundColor = main.backgroundColor;
            _cam.nearClipPlane = main.nearClipPlane;
            _cam.farClipPlane = main.farClipPlane;
        }
        else
        {
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.1f, 0.12f, 0.15f, 1f);
        }

        // RenderTexture cùng tỉ lệ với vùng thế giới
        float aspect = _world.size.x / _world.size.y;
        int w, h;
        if (aspect >= 1f) { w = maxTextureSize; h = Mathf.Max(256, Mathf.RoundToInt(maxTextureSize / aspect)); }
        else { h = maxTextureSize; w = Mathf.Max(256, Mathf.RoundToInt(maxTextureSize * aspect)); }

        if (_rt == null || _rt.width != w || _rt.height != h)
        {
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear, antiAliasing = 1 };
        }

        float z = main != null ? main.transform.position.z : -10f;
        _cam.targetTexture = _rt;
        _cam.orthographicSize = _world.size.y * 0.5f;
        _cam.transform.position = new Vector3(_world.center.x, _world.center.y, z);
        _cam.transform.rotation = Quaternion.identity;
        mapImage.texture = _rt;
    }

    private void AddCell(BoxCollider2D zone)
    {
        Bounds zb = ZoneBounds(zone);
        Vector2 n0 = ToNormalized(zb.min), n1 = ToNormalized(zb.max);
        Vector2 a0 = new Vector2(Mathf.Clamp01(n0.x), Mathf.Clamp01(n0.y));
        Vector2 a1 = new Vector2(Mathf.Clamp01(n1.x), Mathf.Clamp01(n1.y));

        // Kích thước ô trong khung bản đồ (zoom 1) + size thêm; ô quá nhỏ được nới tới cellMinSize
        float w = (a1.x - a0.x) * _contentSize.x, h = (a1.y - a0.y) * _contentSize.y;
        float addX = Mathf.Max(cellExtraSize, cellMinSize - w);
        float addY = Mathf.Max(cellExtraSize, cellMinSize - h);

        RectTransform rt = Instantiate(zoneCellPrefab, cellsParent);
        rt.gameObject.name = "Cell_" + zone.name;
        rt.gameObject.SetActive(true);
        rt.anchorMin = a0;
        rt.anchorMax = a1;
        rt.offsetMin = new Vector2(-addX * 0.5f, -addY * 0.5f);
        rt.offsetMax = new Vector2(addX * 0.5f, addY * 0.5f);
        rt.localScale = Vector3.one;

        Vector2 centerN = (a0 + a1) * 0.5f;
        var cell = new Cell
        {
            zone = zone,
            name = FriendlyName(zone.name),
            bounds = zb,
            img = rt.GetComponent<Image>(),
            outline = rt.GetComponent<Outline>(),
            center = new Vector2((centerN.x - 0.5f) * _contentSize.x, (centerN.y - 0.5f) * _contentSize.y),
            halfSize = new Vector2((w + addX) * 0.5f, (h + addY) * 0.5f)
        };
        if (cell.img != null) cell.img.raycastTarget = true;

        ZoneCell handler = rt.GetComponent<ZoneCell>();
        if (handler == null) handler = rt.gameObject.AddComponent<ZoneCell>();
        handler.Init(this, cell);

        TMP_Text label = rt.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.text = cell.name;
            label.raycastTarget = false;
            if (label.gameObject != rt.gameObject) SetupFloatingLabel(cell, label, centerN);   // nhãn là con → tách ra lớp Labels
        }

        _cells.Add(cell);
    }

    /// <summary>Đưa nhãn ra lớp Labels (nằm trên mọi ô): neo ở tâm ô, cỡ chữ cố định, bị scale ngược theo zoom.</summary>
    private void SetupFloatingLabel(Cell cell, TMP_Text label, Vector2 anchorCenter)
    {
        label.enableAutoSizing = false;
        if (labelFontSize > 0f) label.fontSize = labelFontSize;
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Overflow;

        Vector2 pref = label.GetPreferredValues(label.text, labelMaxWidth, 0f);

        RectTransform lrt = label.rectTransform;
        lrt.SetParent(labelsParent, false);
        lrt.anchorMin = lrt.anchorMax = anchorCenter;
        lrt.pivot = new Vector2(0.5f, 0.5f);
        lrt.anchoredPosition = Vector2.zero;
        lrt.sizeDelta = new Vector2(Mathf.Min(pref.x, labelMaxWidth) + 8f, pref.y + 4f);
        lrt.localScale = Vector3.one / _zoom;
        label.alpha = labelShowRadius > 0f ? 0f : 1f;

        cell.label = label;
        cell.labelRt = lrt;
    }

    // ── Tô màu / cập nhật ───────────────────────────────────────────────

    private void RefreshCells()
    {
        if (!useStateColors) return;

        foreach (Cell c in _cells)
        {
            Color fill, edge;
            bool isWp = MapMarkers.HasWaypoint && _wpFromZone && _wpZone == c.zone;
            bool known = MajorCaseHUD.TryGetKnownLocation(c.zone.name, out bool cleared);

            if (isWp) { fill = selectedFill; edge = selectedEdge; }
            else if (known && cleared) { fill = clearedFill; edge = clearedEdge; }
            else if (known) { fill = knownFill; edge = knownEdge; }
            else { fill = normalFill; edge = normalEdge; }

            if (c.hover) { fill.a = Mathf.Min(1f, fill.a + hoverAlphaBoost); edge.a = 1f; }
            if (c.img != null) c.img.color = fill;
            if (c.outline != null) c.outline.effectColor = edge;
        }
    }

    /// <summary>Mỗi frame: giữ cỡ chữ nhãn cố định khi zoom (scale ngược) + chỉ hiện nhãn của ô ở gần chuột.</summary>
    private void UpdateLabels()
    {
        if (_cells.Count == 0) return;

        bool zoomChanged = !Mathf.Approximately(_labelZoom, _zoom);
        _labelZoom = _zoom;
        Vector3 inv = Vector3.one / _zoom;

        bool always = labelShowRadius <= 0f;
        bool mouseIn = false;
        Vector2 mouseOff = Vector2.zero;   // vị trí chuột so với tâm viewport (cùng hệ với _content.anchoredPosition)
        if (!always)
        {
            Vector2 m = Input.mousePosition;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, m, null, out Vector2 local) && viewport.rect.Contains(local))
            {
                mouseIn = true;
                mouseOff = local - viewport.rect.center;
            }
        }

        float radius = scaleRadiusWithZoom ? labelShowRadius * _zoom : labelShowRadius;
        float fadeRange = Mathf.Max(1f, radius * 0.35f);
        foreach (Cell c in _cells)
        {
            if (c.label == null) continue;
            if (zoomChanged) c.labelRt.localScale = inv;

            float a;
            if (always) a = 1f;
            else if (!mouseIn) a = 0f;
            else
            {
                Vector2 centerV = _content.anchoredPosition + c.center * _zoom;
                Vector2 half = c.halfSize * _zoom;
                float dx = Mathf.Max(Mathf.Abs(mouseOff.x - centerV.x) - half.x, 0f);
                float dy = Mathf.Max(Mathf.Abs(mouseOff.y - centerV.y) - half.y, 0f);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                a = Mathf.Clamp01((radius - dist) / fadeRange);
            }
            if (!Mathf.Approximately(c.label.alpha, a)) c.label.alpha = a;
        }
    }

    private void UpdateIcons()
    {
        float inv = 1f / _zoom;

        // Người chơi của máy này
        if (_localIcon == null) _localIcon = NewIcon(localPlayerIconPrefab, "LocalPlayer");
        bool hasLocal = Game.localPlayer != null;
        _localIcon.gameObject.SetActive(hasLocal);
        if (hasLocal) PlaceIcon(_localIcon, Game.localPlayer.transform.position, inv);

        // Người chơi khác
        int n = 0;
        if (Game.g_players != null)
            foreach (Transform t in Game.g_players.transform)
            {
                if (t == null || !t.gameObject.activeInHierarchy || (Game.localPlayer != null && t.gameObject == Game.localPlayer)) continue;
                if (t.GetComponent<Player>() == null) continue;
                if (n >= _otherIcons.Count) _otherIcons.Add(NewIcon(otherPlayerIconPrefab, "OtherPlayer"));
                _otherIcons[n].gameObject.SetActive(true);
                PlaceIcon(_otherIcons[n], t.position, inv);
                n++;
            }
        for (int i = n; i < _otherIcons.Count; i++) _otherIcons[i].gameObject.SetActive(false);

        // Điểm đến (luôn nằm trên cùng)
        if (_wpIcon == null) _wpIcon = NewIcon(waypointIconPrefab, "Waypoint");
        bool has = MapMarkers.HasWaypoint;
        _wpIcon.gameObject.SetActive(has);
        if (has)
        {
            PlaceIcon(_wpIcon, MapMarkers.WaypointPosition, inv * (1f + 0.1f * Mathf.Sin(Time.unscaledTime * 5f)));
            _wpIcon.SetAsLastSibling();
        }
    }

    private RectTransform NewIcon(RectTransform prefab, string name)
    {
        RectTransform rt = Instantiate(prefab, iconsParent);
        rt.gameObject.name = name;
        rt.gameObject.SetActive(true);
        foreach (Graphic g in rt.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;   // icon không được chặn click xuống bản đồ
        return rt;
    }

    private void PlaceIcon(RectTransform rt, Vector2 world, float scale)
    {
        Vector2 nrm = ToNormalized(world);
        rt.anchorMin = rt.anchorMax = nrm;
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one * scale;
    }

    private void RefreshFooter()
    {
        if (hintText != null)
        {
            string hint = !string.IsNullOrEmpty(_hoverName)
                ? string.Format(hintHover, Esc(_hoverName))
                : string.Format(hintDefault, toggleKey);
            if (hint != _lastHint) { _lastHint = hint; hintText.text = hint; }
        }

        if (waypointText != null)
        {
            string wp;
            if (MapMarkers.HasWaypoint)
            {
                float dist = Game.localPlayer != null ? Vector2.Distance(Game.localPlayer.transform.position, MapMarkers.WaypointPosition) : 0f;
                wp = string.Format(waypointFormat, Esc(_wpLabel), Mathf.RoundToInt(dist));
            }
            else wp = noWaypointText;
            if (wp != _lastWp) { _lastWp = wp; waypointText.text = wp; }
        }
    }

    // ── Điểm đến (tối đa 1) ─────────────────────────────────────────────

    private void OnZoneClicked(Cell c)
    {
        if (MapMarkers.HasWaypoint && _wpFromZone && _wpZone == c.zone) { ClearWaypoint(); return; }   // nhấn lại = bỏ
        MapMarkers.SetWaypoint(c.bounds.center);
        _wpFromZone = true; _wpZone = c.zone; _wpLabel = c.name;
        AfterWaypointChanged();
    }

    private void OnFreeClicked(Vector2 screen)
    {
        if (!TryScreenToWorld(screen, out Vector2 world)) return;
        MapMarkers.SetWaypoint(world);
        _wpFromZone = false; _wpZone = null; _wpLabel = customPointName;
        AfterWaypointChanged();
    }

    private void ClearWaypoint()
    {
        MapMarkers.ClearWaypoint();
        _wpFromZone = false; _wpZone = null; _wpLabel = "";
        AfterWaypointChanged();
    }

    private void AfterWaypointChanged()
    {
        if (!IsOpen) return;
        RefreshCells();
        UpdateIcons();
        RefreshFooter();
    }

    private void CheckArrival()
    {
        if (!MapMarkers.HasWaypoint || Game.localPlayer == null) return;
        Vector2 p = Game.localPlayer.transform.position;

        bool arrived;
        if (_wpFromZone && _wpZone != null)
        {
            Bounds zb = ZoneBounds(_wpZone);
            arrived = zb.Contains(new Vector3(p.x, p.y, zb.center.z));
        }
        else arrived = (p - MapMarkers.WaypointPosition).sqrMagnitude <= arrivalRadius * arrivalRadius;

        if (arrived) ClearWaypoint();
    }

    // ── Chuyển toạ độ ───────────────────────────────────────────────────

    /// <summary>Toạ độ thế giới → (0..1, 0..1) trong khung bản đồ.</summary>
    private Vector2 ToNormalized(Vector2 world)
    {
        return new Vector2((world.x - _world.min.x) / _world.size.x, (world.y - _world.min.y) / _world.size.y);
    }

    private bool TryScreenToWorld(Vector2 screen, out Vector2 world)
    {
        world = default;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_content, screen, null, out Vector2 local)) return false;
        Rect r = _content.rect;
        float nx = (local.x - r.xMin) / r.width, ny = (local.y - r.yMin) / r.height;
        if (nx < 0f || nx > 1f || ny < 0f || ny > 1f) return false;
        world = new Vector2(_world.min.x + nx * _world.size.x, _world.min.y + ny * _world.size.y);
        return true;
    }

    private Vector2 ViewportSize() => viewport.rect.size;

    private static Bounds ZoneBounds(BoxCollider2D z)
    {
        Bounds b = z.bounds;
        if (b.size.x > 0.0001f && b.size.y > 0.0001f) return b;   // collider tắt / object inactive → bounds = 0: tính tay từ transform
        Vector3 s = z.transform.lossyScale;
        Vector3 c = z.transform.TransformPoint(z.offset);
        return new Bounds(c, new Vector3(Mathf.Abs(z.size.x * s.x), Mathf.Abs(z.size.y * s.y), 0.1f));
    }

    /// <summary>"Zone_Warehouse" → "Warehouse".</summary>
    private static string FriendlyName(string raw)
    {
        string s = raw ?? "";
        if (s.StartsWith("Zone_", System.StringComparison.OrdinalIgnoreCase) || s.StartsWith("Zone ", System.StringComparison.OrdinalIgnoreCase)) s = s.Substring(5);
        s = s.Replace('_', ' ').Trim();
        return s.Length > 0 ? s : (raw ?? "");
    }

    private static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");

    // ── Zoom / kéo ──────────────────────────────────────────────────────

    private void ZoomAt(Vector2 screen, float delta)
    {
        float newZoom = Mathf.Clamp(_zoom * Mathf.Exp(delta * zoomSpeed), 1f, maxZoom);
        if (Mathf.Approximately(newZoom, _zoom)) return;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, screen, null, out Vector2 vp);
        Vector2 offset = vp - ViewportCenterOffset();
        Vector2 contentPoint = (offset - _content.anchoredPosition) / _zoom;
        _zoom = newZoom;
        _content.localScale = Vector3.one * _zoom;
        _content.anchoredPosition = offset - contentPoint * _zoom;
        ClampPan();
    }

    /// <summary>Điểm giữa viewport tính theo toạ độ local của viewport (phụ thuộc pivot) — để zoom đúng dù pivot không ở giữa.</summary>
    private Vector2 ViewportCenterOffset()
    {
        Rect r = viewport.rect;
        return r.center;
    }

    private void Pan(Vector2 screenDelta)
    {
        float k = _canvas != null && _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
        _content.anchoredPosition += screenDelta / k;
        ClampPan();
    }

    private void ClampPan()
    {
        Vector2 vp = ViewportSize();
        float ex = Mathf.Max(0f, (_contentSize.x * _zoom - vp.x) * 0.5f);
        float ey = Mathf.Max(0f, (_contentSize.y * _zoom - vp.y) * 0.5f);
        Vector2 p = _content.anchoredPosition;
        _content.anchoredPosition = new Vector2(Mathf.Clamp(p.x, -ex, ex), Mathf.Clamp(p.y, -ey, ey));
    }

    // ── Chuẩn bị UI (của bạn hoặc mặc định) ──────────────────────────────

    private void EnsureUI()
    {
        if (_uiReady) return;

        if (!HasCustomUi) BuildDefaultUI();
        if (!HasCustomUi) return;

        _content = mapImage.rectTransform;
        _canvas = root.GetComponentInParent<Canvas>();
        if (_canvas != null) _canvas = _canvas.rootCanvas;

        // Lớp phủ trong bản đồ: tự tạo nếu bạn không gán
        if (cellsParent == null) cellsParent = NewLayer("Cells", _content);
        if (iconsParent == null) iconsParent = NewLayer("Icons", _content);
        if (labelsParent == null) labelsParent = NewLayer("Labels", _content);
        labelsParent.SetAsLastSibling();
        iconsParent.SetAsLastSibling();   // icon người chơi / điểm đến nằm trên cùng

        // Mẫu còn thiếu → dùng mẫu mặc định
        EnsureTemplates();

        // Xử lý chuột trên bản đồ
        MapSurface surface = mapImage.GetComponent<MapSurface>();
        if (surface == null) surface = mapImage.gameObject.AddComponent<MapSurface>();
        surface.Init(this);
        mapImage.raycastTarget = true;

        // Chặn bắn khi bản đồ mở
        if (root.GetComponent<AttackBlocker>() == null) root.AddComponent<AttackBlocker>().blockWhileActive = true;

        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        if (closeButton != null) { closeButton.onClick.RemoveListener(Close); closeButton.onClick.AddListener(Close); }
        if (clearButton != null) { clearButton.onClick.RemoveListener(ClearWaypoint); clearButton.onClick.AddListener(ClearWaypoint); }

        root.SetActive(false);
        _uiReady = true;
    }

    private static RectTransform NewLayer(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        Stretch(rt);
        return rt;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // ── UI mặc định ─────────────────────────────────────────────────────

    /// <summary>Chuột phải vào component ▸ Build Default UI: dựng UI mặc định thành object thật trong scene để tự chỉnh style.</summary>
    [ContextMenu("Build Default UI")]
    private void BuildDefaultUIFromMenu()
    {
        if (Application.isPlaying) { Debug.LogWarning("[CityMapUI] Hãy dừng Play rồi mới Build Default UI (để UI được lưu vào scene).", this); return; }
        if (HasCustomUi) { Debug.LogWarning("[CityMapUI] Đã có UI gán sẵn (Root / Viewport / Map Image). Xoá các ô này nếu muốn dựng lại.", this); return; }
        BuildDefaultUI();
#if UNITY_EDITOR
        EditorUtility.SetDirty(this);
        if (gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
        Debug.Log("[CityMapUI] Đã dựng UI mặc định dưới object này. Sửa tuỳ ý; mẫu công trình / icon nằm ở Templates (đang tắt).", this);
    }

    /// <summary>Dựng toàn bộ UI mặc định dưới object này và gán các ô tham chiếu.</summary>
    private void BuildDefaultUI()
    {
        var canvasGo = new GameObject("CityMap_Canvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        // Nền mờ toàn màn hình (chặn click xuyên, chặn bắn khi bản đồ mở)
        var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dim.transform.SetParent(canvasGo.transform, false);
        Stretch((RectTransform)dim.transform);
        dim.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
        dim.AddComponent<AttackBlocker>().blockWhileActive = true;
        root = dim;

        // Cửa sổ
        var window = new GameObject("Window", typeof(RectTransform), typeof(Image));
        window.transform.SetParent(dim.transform, false);
        var wrt = (RectTransform)window.transform;
        wrt.anchorMin = wrt.anchorMax = wrt.pivot = new Vector2(0.5f, 0.5f);
        wrt.sizeDelta = windowSize;
        window.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.98f);

        // Tiêu đề + nút đóng
        MakeText(window.transform, "Title", "<b>" + Esc(title) + "</b>", 30f, TextAlignmentOptions.MidlineLeft,
            new Vector2(0f, 1f), new Vector2(0.6f, 1f), new Vector2(20f, -HeaderH), new Vector2(0f, -6f));
        closeButton = MakeButton(window.transform, "Close", "X", new Color(0.58f, 0.22f, 0.22f, 1f), 48f, 40f);
        var crt = (RectTransform)closeButton.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
        crt.anchoredPosition = new Vector2(-14f, -10f);

        // Khung nhìn (cắt phần ngoài khi zoom)
        var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        vpGo.transform.SetParent(window.transform, false);
        viewport = (RectTransform)vpGo.transform;
        viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(Margin, FooterH);
        viewport.offsetMax = new Vector2(-Margin, -HeaderH);
        vpGo.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.04f, 1f);
        vpGo.GetComponent<Image>().raycastTarget = false;

        // Bản đồ + hai lớp phủ
        var mapGo = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
        mapGo.transform.SetParent(viewport, false);
        var mrt = (RectTransform)mapGo.transform;
        mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(0.5f, 0.5f);
        mrt.sizeDelta = new Vector2(100f, 100f);
        mapImage = mapGo.GetComponent<RawImage>();
        cellsParent = NewLayer("Cells", mrt);
        iconsParent = NewLayer("Icons", mrt);

        // Chân trang
        hintText = MakeText(window.transform, "Hint", "", 20f, TextAlignmentOptions.MidlineLeft,
            new Vector2(0f, 0f), new Vector2(0.55f, 0f), new Vector2(18f, 8f), new Vector2(0f, FooterH - 8f));
        waypointText = MakeText(window.transform, "Waypoint", "", 20f, TextAlignmentOptions.MidlineRight,
            new Vector2(0.55f, 0f), new Vector2(1f, 0f), new Vector2(0f, 8f), new Vector2(-190f, FooterH - 8f));
        clearButton = MakeButton(window.transform, "ClearWaypoint", "Clear", new Color(0.22f, 0.26f, 0.33f, 1f), 160f, 38f);
        var brt = (RectTransform)clearButton.transform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1f, 0f);
        brt.anchoredPosition = new Vector2(-14f, 9f);

        // Mẫu công trình / icon (tắt) — nằm dưới Canvas để dễ tìm và chỉnh
        BuildDefaultTemplates(canvasGo.transform);

        dim.SetActive(false);
    }

    private void EnsureTemplates()
    {
        if (zoneCellPrefab != null && localPlayerIconPrefab != null && otherPlayerIconPrefab != null && waypointIconPrefab != null) return;
        BuildDefaultTemplates(root.transform.parent != null ? root.transform.parent : transform);
    }

    /// <summary>Tạo các mẫu còn thiếu (ô công trình, 3 icon) dưới một object "Templates" đang tắt.</summary>
    private void BuildDefaultTemplates(Transform parent)
    {
        var holder = new GameObject("Templates", typeof(RectTransform));
        holder.transform.SetParent(parent, false);
        holder.SetActive(false);

        if (zoneCellPrefab == null)
        {
            var go = new GameObject("ZoneCell", typeof(RectTransform), typeof(Image), typeof(Outline));
            go.transform.SetParent(holder.transform, false);
            go.GetComponent<Image>().color = normalFill;
            var o = go.GetComponent<Outline>();
            o.effectColor = normalEdge;
            o.effectDistance = new Vector2(2f, -2f);

            var t = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            t.transform.SetParent(go.transform, false);
            var trt = (RectTransform)t.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(2f, 2f); trt.offsetMax = new Vector2(-2f, -2f);
            var tmp = t.GetComponent<TextMeshProUGUI>();
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 5f; tmp.fontSizeMax = 18f;
            tmp.enableWordWrapping = true;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            zoneCellPrefab = (RectTransform)go.transform;
        }

        if (localPlayerIconPrefab == null) localPlayerIconPrefab = MakeDotTemplate(holder.transform, "LocalPlayerIcon", new Color(0.55f, 0.9f, 1f), 22f);
        if (otherPlayerIconPrefab == null) otherPlayerIconPrefab = MakeDotTemplate(holder.transform, "OtherPlayerIcon", new Color(0.45f, 0.95f, 0.5f), 16f);
        if (waypointIconPrefab == null) waypointIconPrefab = MakeDotTemplate(holder.transform, "WaypointIcon", new Color(1f, 0.35f, 0.90f), 26f);
    }

    private static TMP_Text MakeText(Transform parent, string name, string text, float size, TextAlignmentOptions align,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = align;
        tmp.richText = true;
        tmp.color = Color.white;
        tmp.enableWordWrapping = false;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button MakeButton(Transform parent, string name, string label, Color color, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        ((RectTransform)go.transform).sizeDelta = new Vector2(w, h);
        go.GetComponent<Image>().color = color;

        var t = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        t.transform.SetParent(go.transform, false);
        Stretch((RectTransform)t.transform);
        var tmp = t.GetComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 20f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return go.GetComponent<Button>();
    }

    private static RectTransform MakeDotTemplate(Transform parent, string name, Color color, float size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(size, size);
        var img = go.GetComponent<Image>();
        img.sprite = Circle();
        img.color = color;
        img.raycastTarget = false;
        var o = go.GetComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.9f);
        o.effectDistance = new Vector2(2f, -2f);
        return rt;
    }

    private static Sprite _circle;
    private static Sprite Circle()
    {
        if (_circle != null) return _circle;
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        float r = n * 0.5f - 1f;
        var c = new Vector2(n * 0.5f, n * 0.5f);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r - d + 0.5f) * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        _circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return _circle;
    }

    // ── Xử lý chuột ─────────────────────────────────────────────────────

    /// <summary>Gắn vào mỗi công trình: hover (sáng lên + hiện tên), nhấn trái = đặt điểm đến, nhấn phải = bỏ.</summary>
    private sealed class ZoneCell : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private CityMapUI _owner;
        private Cell _cell;

        public void Init(CityMapUI owner, Cell cell) { _owner = owner; _cell = cell; }

        public void OnPointerClick(PointerEventData e)
        {
            if (_owner == null) return;
            if (e.button == PointerEventData.InputButton.Left) _owner.OnZoneClicked(_cell);
            else if (e.button == PointerEventData.InputButton.Right) _owner.ClearWaypoint();
        }

        public void OnPointerEnter(PointerEventData e)
        {
            _cell.hover = true;
            if (_owner != null) { _owner._hoverName = _cell.name; _owner.RefreshCells(); }
        }

        public void OnPointerExit(PointerEventData e)
        {
            _cell.hover = false;
            if (_owner != null) { if (_owner._hoverName == _cell.name) _owner._hoverName = ""; _owner.RefreshCells(); }
        }
    }

    /// <summary>Nền bản đồ: kéo = di chuyển, lăn = zoom, nhấn trái ngoài công trình = điểm đến tự do, nhấn phải = bỏ điểm đến.</summary>
    private sealed class MapSurface : MonoBehaviour, IPointerClickHandler, IDragHandler, IScrollHandler
    {
        private CityMapUI _owner;
        public void Init(CityMapUI owner) { _owner = owner; }

        public void OnPointerClick(PointerEventData e)
        {
            if (_owner == null) return;
            if (e.button == PointerEventData.InputButton.Left) _owner.OnFreeClicked(e.position);
            else if (e.button == PointerEventData.InputButton.Right) _owner.ClearWaypoint();
        }

        public void OnDrag(PointerEventData e)
        {
            if (_owner != null && (e.button == PointerEventData.InputButton.Left || e.button == PointerEventData.InputButton.Middle)) _owner.Pan(e.delta);
        }

        public void OnScroll(PointerEventData e)
        {
            if (_owner != null) _owner.ZoomAt(e.position, e.scrollDelta.y);
        }
    }
}
