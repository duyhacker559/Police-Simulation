using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD riêng cho vụ án lớn (Major Case) — bảng điều tra: địa điểm đã biết, đầu mối (NPC đã gặp / đã khai), nghi phạm, bằng chứng.
/// Chỉ hiện những gì người chơi ĐÃ BIẾT; không chỉ đường. Tiêu đề mang màu riêng của vụ án.
///
/// Dữ liệu do host đẩy xuống qua GameManager (MajorCaseSystem.PushHud → Rpc_MajorHud → ApplyChunk), nên client cũng thấy.
/// Không cần dựng prefab: nếu chưa có MajorCaseHUD trong scene, HUD TỰ TẠO một Canvas riêng khi có dữ liệu đầu tiên.
/// Muốn tự đặt vị trí/giao diện: thêm component này vào một object UI và kéo Body Text (và Root nếu cần) trong Inspector.
/// </summary>
public class MajorCaseHUD : MonoBehaviour
{
    [Header("References (tuỳ chọn — trống = tự dựng UI)")]
    [Tooltip("Object bật/tắt cả HUD. Trống = dùng chính object này")]
    [SerializeField] GameObject root = null;
    [Tooltip("Một TMP_Text (Rich Text bật) hiển thị toàn bộ bảng điều tra")]
    [SerializeField] TMP_Text bodyText = null;

    [Header("Tự dựng UI (khi không gán tham chiếu)")]
    [SerializeField] Vector2 anchoredPosition = new Vector2(16f, -140f);
    [SerializeField] float width = 300f;
    [SerializeField] float fontSize = 17f;
    [SerializeField] Color background = new Color(0f, 0f, 0f, 0.55f);
    [SerializeField] int sortingOrder = 40;

    [Header("Text")]
    [SerializeField] string locationsLabel = "Locations";
    [SerializeField] string contactsLabel = "Contacts";
    [SerializeField] string suspectsLabel = "Suspects";
    [SerializeField] string evidenceLabel = "Evidence";
    [Tooltip("Số phút trong game còn lại để tiêu đề thời gian chuyển đỏ")]
    [SerializeField, Min(0)] int urgentMinutes = 60;

    private struct Row { public string a, b; public int state; public bool boss; }

    private static string _latest = "";
    private static MajorCaseHUD _instance;
    private static string[] _chunks;
    private static int _received;

    private GameObject _autoRoot;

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
    }

    // ── UI ──────────────────────────────────────────────────────────────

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
        if (!show) { bodyText.text = ""; return; }

        bodyText.text = Compose(_latest);
    }

    // ── Soạn nội dung ───────────────────────────────────────────────────

    private string Compose(string payload)
    {
        string title = "", hex = "FFFFFF";
        int mode = 0, minutes = -1, phase = 0, evidenceCount = 0, arrested = 0;
        var locations = new List<Row>();
        var contacts = new List<Row>();
        var suspects = new List<Row>();
        var evidence = new List<string>();

        foreach (string line in payload.Split('\n'))
        {
            string[] p = line.Split('\t');
            if (p.Length == 0) continue;
            switch (p[0])
            {
                case "H":
                    if (p.Length < 9) break;
                    title = p[1]; hex = p[2];
                    mode = I(p[3]); minutes = I(p[4]); phase = I(p[5]); evidenceCount = I(p[6]); arrested = I(p[7]);
                    break;
                case "L":
                    if (p.Length >= 3) locations.Add(new Row { a = p[1], state = I(p[2]) });
                    break;
                case "C":
                    if (p.Length >= 4) contacts.Add(new Row { a = p[1], b = p[2], state = I(p[3]) });
                    break;
                case "S":
                    if (p.Length >= 4) suspects.Add(new Row { a = p[1], b = p[2], state = I(p[3]), boss = p.Length >= 5 && p[4] == "1" });
                    break;
                case "E":
                    if (p.Length >= 2) evidence.Add(p[1]);
                    break;
            }
        }

        var sb = new StringBuilder();

        // Tiêu đề (màu riêng của vụ án) + thời gian
        sb.Append("<b><size=115%><color=#").Append(hex).Append('>').Append(Esc(title)).Append("</color></size></b>");
        if (minutes >= 0)
        {
            string col = minutes <= urgentMinutes ? "FF5A4D" : "D0D0D0";
            sb.Append("   <color=#").Append(col).Append('>').Append(FormatTime(minutes)).Append("</color>");
        }
        sb.Append('\n');

        // Tình trạng chung
        if (mode == 0)
        {
            string boss = null;
            foreach (Row s in suspects) if (s.boss) { boss = s.a; break; }
            if (boss != null) sb.Append("Ringleader: <b>").Append(Esc(boss)).Append("</b>\n");
            sb.Append(phase == 1 ? "<color=#FF8A7A>Enough evidence — make the arrest!</color>"
                    : phase == 2 ? "<color=#8AE59A>Ringleader arrested.</color>"
                    : "<color=#C8C8C8>Build the case against them.</color>").Append('\n');
        }
        else
        {
            sb.Append("Ringleader: <b>unknown</b>\n");
            sb.Append(phase == 2 ? "<color=#8AE59A>Ringleader arrested.</color>" : "<color=#C8C8C8>Arrested so far: " + arrested + "</color>").Append('\n');
        }

        if (locations.Count > 0)
        {
            Section(sb, locationsLabel);
            foreach (Row l in locations)
                sb.Append(l.state == 1 ? "<color=#8A8A8A>- " + Esc(l.a) + "  [done]</color>" : "- " + Esc(l.a)).Append('\n');
        }

        if (contacts.Count > 0)
        {
            Section(sb, contactsLabel);
            foreach (Row c in contacts)
            {
                string st = c.state == 2 ? "<color=#8AE59A>gave a lead</color>" : c.state == 1 ? "<color=#F2D16B>talked</color>" : "<color=#C8C8C8>not met</color>";
                sb.Append("- ").Append(Esc(c.a));
                if (!string.IsNullOrEmpty(c.b)) sb.Append(" <color=#9A9A9A>(").Append(Esc(c.b)).Append(")</color>");
                sb.Append("  ").Append(st).Append('\n');
            }
        }

        if (suspects.Count > 0)
        {
            Section(sb, suspectsLabel);
            foreach (Row s in suspects)
            {
                string st = s.state == 1 ? "<color=#8AE59A>arrested</color>" : "<color=#FF8A7A>at large</color>";
                sb.Append("- ").Append(Esc(s.a));
                if (!string.IsNullOrEmpty(s.b)) sb.Append(" <color=#9A9A9A>(").Append(Esc(s.b)).Append(")</color>");
                sb.Append("  ").Append(st).Append('\n');
            }
        }

        if (evidence.Count > 0 || evidenceCount > 0)
        {
            Section(sb, evidenceLabel);
            foreach (string e in evidence) sb.Append("- ").Append(Esc(e)).Append('\n');
        }

        return sb.ToString().TrimEnd('\n');
    }

    private static void Section(StringBuilder sb, string label)
    {
        sb.Append("\n<b><color=#E8E8E8>").Append(Esc(label)).Append("</color></b>\n");
    }

    private static string FormatTime(int minutes)
    {
        int h = minutes / 60, m = minutes % 60;
        return h > 0 ? $"{h}h{m:00}m" : $"{m}m";
    }

    private static int I(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

    // Tên NPC / zone có thể chứa ký tự '<' làm hỏng rich text
    private static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
