using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hiển thị danh sách prompt lên màn hình bằng cách clone `entryPrefab` vào `container`.
/// Đặt trên một Canvas riêng (Screen Space); container nên có VerticalLayoutGroup để các dòng tự xếp.
/// Dữ liệu lấy từ PromptSystem.Entries (đã nhóm theo phím và xếp theo khoảng cách).
/// </summary>
public class PromptHUD : MonoBehaviour
{
    public static PromptHUD Instance { get; private set; }

    [Tooltip("Nơi chứa các dòng (nên có VerticalLayoutGroup). Trống = chính object này")]
    [SerializeField] private RectTransform container;
    [SerializeField] private PromptEntryUI entryPrefab;
    [Tooltip("Tuỳ chọn: bảng icon phím để ghi đè thủ công. Trống = tự dùng icon trong Resources/KeyIcons theo tên file")]
    [SerializeField] private KeyIconSet keyIcons;
    [SerializeField] private int maxEntries = 8;
    [Tooltip("Tối đa bao nhiêu dòng CÙNG MỘT PHÍM được hiện. 1 = chỉ hiện đối tượng gần nhất (gọn nhất, khuyên dùng); " +
             "2+ = hiện thêm các đối tượng xếp hàng (mờ); 0 = hiện hết")]
    [SerializeField] private int maxPerKey = 1;
    [Range(0f, 1f)]
    [SerializeField] private float inactiveAlpha = 0.45f;

    private readonly List<PromptEntryUI> _pool = new List<PromptEntryUI>();
    private readonly List<PromptEntry> _shown = new List<PromptEntry>();

    private void Awake()
    {
        Instance = this;
        if (container == null) container = transform as RectTransform;
        // Mẫu nằm sẵn trong scene thì ẩn đi. KHÔNG đụng vào prefab asset (SetActive trên asset sẽ sửa luôn file prefab).
        if (entryPrefab != null && entryPrefab.gameObject.scene.IsValid()) entryPrefab.gameObject.SetActive(false);
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }

    // LateUpdate: PromptSystem.Tick chạy trong Update của người chơi → dữ liệu đã mới
    private void LateUpdate()
    {
        if (entryPrefab == null || container == null) return;

        // Lọc: mỗi phím chỉ giữ tối đa maxPerKey dòng (danh sách đã xếp theo nhóm phím, gần → xa)
        _shown.Clear();
        KeyCode lastKey = KeyCode.None;
        int perKey = 0;
        foreach (PromptEntry e in PromptSystem.Entries)
        {
            if (e.info.key == KeyCode.None) { _shown.Add(e); continue; }   // dòng thông tin: luôn hiện
            if (_shown.Count == 0 || e.info.key != lastKey) { lastKey = e.info.key; perKey = 0; }
            perKey++;
            if (maxPerKey > 0 && perKey > maxPerKey) continue;
            _shown.Add(e);
        }

        IReadOnlyList<PromptEntry> entries = _shown;
        int n = Mathf.Min(entries.Count, maxEntries);

        while (_pool.Count < n)
        {
            PromptEntryUI clone = Instantiate(entryPrefab, container);
            clone.name = "PromptEntry";
            _pool.Add(clone);
        }

        for (int i = 0; i < _pool.Count; i++)
        {
            bool on = i < n;
            if (_pool[i].gameObject.activeSelf != on) _pool[i].gameObject.SetActive(on);
            if (on) _pool[i].Set(entries[i], keyIcons, inactiveAlpha, maxPerKey);
        }
    }
}
