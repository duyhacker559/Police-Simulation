using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

/// <summary>
/// HUD riêng cho các vụ án nhỏ (Minor Case) đang chạy: mỗi vụ một dòng, ví dụ "Wanted (Mall)  0/1 captured  [2h30m]".
/// Gắn script này lên một object UI trong Canvas, rồi kéo các tham chiếu bên dưới trong Inspector.
/// Dữ liệu do host đẩy xuống qua GameManager (MinorCaseSystem.PushHud) nên client cũng thấy.
/// </summary>
public class MinorCaseHUD : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Object bật/tắt cả HUD. Trống = dùng chính object này. Tự ẩn khi không có vụ án nào")]
    [SerializeField] GameObject root = null;
    [Tooltip("Tiêu đề (tuỳ chọn), ví dụ: Active Cases")]
    [SerializeField] TMP_Text headerText = null;
    [Tooltip("Nơi chứa các dòng vụ án (nên có Vertical Layout Group)")]
    [SerializeField] RectTransform container = null;
    [Tooltip("Prefab một dòng: một TMP_Text. Mỗi vụ án nhân bản một dòng")]
    [SerializeField] TMP_Text entryPrefab = null;

    [Header("Text")]
    [SerializeField] string headerLabel = "Cases";
    [Tooltip("Token: {title} {done} {total} {remaining}")]
    [SerializeField] string pursuitFormat = "{title}  {done}/{total} captured";
    [SerializeField] string contrabandFormat = "{title}  {done}/{total} confiscated";
    [SerializeField] string brawlFormat = "{title}  {done}/{total} subdued";
    [SerializeField] string obtainFormat = "{title}  {done}/{total} delivered";
    [SerializeField] string vandalismFormat = "{title}  {done}/{total} stopped";
    [SerializeField] string atmRobberyFormat = "{title}  {done}/{total} caught";
    [Tooltip("Investigation, giai đoạn tìm đầu mối (không lộ nghi phạm). Token {done}/{total} = đầu mối đã có / cần, mặc định không hiện. Khi đủ đầu mối dòng chuyển sang Pursuit Format")]
    [SerializeField] string investigationFormat = "{title}  Search for clues";
    [Tooltip("Sự cố: dân thường đã gục, cần đưa tới trạm y tế")]
    [SerializeField] string injuredFormat = "{title}  {total} to rescue";
    [Tooltip("Sự cố: dân thường bị tấn công khi đội ở xa, cần tới xem")]
    [SerializeField] string attackedFormat = "{title}  {total} to check on";
    [Tooltip("Nối thêm vào cuối dòng khi vụ án có giới hạn thời gian. Token: {time}")]
    [SerializeField] string timeFormat = "  [{time}]";
    [Tooltip("Tối đa số vụ án hiển thị cùng lúc")]
    [SerializeField, Min(1)] int maxEntries = 5;

    [Header("Color")]
    [SerializeField] Color normalColor = Color.white;
    [Tooltip("Màu khi sắp hết giờ")]
    [SerializeField] Color urgentColor = new Color(1f, 0.35f, 0.3f);
    [Tooltip("Số phút trong game còn lại để chuyển sang màu urgent")]
    [SerializeField, Min(0)] int urgentMinutes = 60;

    private struct Entry { public int type, done, total, minutes; public string title; }

    private static string _latest = "";
    private static MinorCaseHUD _instance;
    private readonly List<TMP_Text> _lines = new List<TMP_Text>();

    /// <summary>GameManager gọi khi host gửi dữ liệu mới (payload rỗng = không còn vụ án).</summary>
    public static void Apply(string payload)
    {
        _latest = payload ?? "";
        if (_instance != null) _instance.Refresh();
    }

    private void OnEnable() { _instance = this; Refresh(); }
    private void OnDisable() { if (_instance == this) _instance = null; }

    private void Refresh()
    {
        List<Entry> entries = Parse(_latest);

        // Nếu root là object khác thì ẩn/hiện nó; nếu là chính object này thì chỉ ẩn nội dung để script còn nhận dữ liệu
        bool show = entries.Count > 0;
        if (root != null && root != gameObject) root.SetActive(show);
        if (headerText != null) { headerText.text = headerLabel; headerText.gameObject.SetActive(show); }

        int n = Mathf.Min(entries.Count, maxEntries);
        while (_lines.Count < n)
        {
            if (entryPrefab == null || container == null) break;
            _lines.Add(Instantiate(entryPrefab, container));
        }

        for (int i = 0; i < _lines.Count; i++)
        {
            bool active = i < n && show;
            _lines[i].gameObject.SetActive(active);
            if (!active) continue;

            Entry e = entries[i];
            string fmt;
            switch (e.type)
            {
                case 1:  fmt = contrabandFormat; break;
                case 2:  fmt = brawlFormat; break;
                case 3:  fmt = obtainFormat; break;
                case 4:  fmt = vandalismFormat; break;
                case 5:  fmt = atmRobberyFormat; break;
                case 6:  fmt = injuredFormat; break;
                case 7:  fmt = attackedFormat; break;
                case 8:  fmt = investigationFormat; break;
                default: fmt = pursuitFormat; break;
            }
            string text = fmt.Replace("{title}", e.title)
                             .Replace("{done}", e.done.ToString())
                             .Replace("{total}", e.total.ToString())
                             .Replace("{remaining}", Mathf.Max(0, e.total - e.done).ToString());

            bool timed = e.minutes >= 0;
            if (timed) text += timeFormat.Replace("{time}", FormatTime(e.minutes));
            _lines[i].text = text;
            _lines[i].color = timed && e.minutes <= urgentMinutes ? urgentColor : normalColor;
        }
    }

    private static string FormatTime(int minutes)
    {
        int h = minutes / 60, m = minutes % 60;
        return h > 0 ? $"{h}h{m:00}m" : $"{m}m";
    }

    /// <summary>Mỗi dòng: type \t done \t total \t minutes \t title (xem MinorCaseSystem.BuildHudPayload).</summary>
    private static List<Entry> Parse(string payload)
    {
        var list = new List<Entry>();
        if (string.IsNullOrEmpty(payload)) return list;

        foreach (string line in payload.Split('\n'))
        {
            string[] p = line.Split('\t');
            if (p.Length < 5) continue;
            if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int type)) continue;
            int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int done);
            int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int total);
            int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes);
            list.Add(new Entry { type = type, done = done, total = total, minutes = minutes, title = p[4] });
        }
        return list;
    }
}
