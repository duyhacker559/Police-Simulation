using System;
using UnityEngine;

/// <summary>
/// Loại vụ án nhỏ (Minor Case). Mỗi subType dùng một tập field riêng trong <see cref="MinorCaseData"/>;
/// Editor (MinorCaseEditor) chỉ hiện field của subType đang chọn.
/// Thêm subType mới: (1) thêm giá trị vào enum này (thêm CUỐI để không lệch asset cũ),
/// (2) thêm field dữ liệu vào MinorCaseData, (3) thêm case trong MinorCaseEditor,
/// (4) thêm case trong DayNightCycle2D.RunMinorCase + hàm Start/kiểm tra hoàn thành trong MinorCaseSystem.
/// </summary>
public enum MinorCaseSubType
{
    Pursuit,      // Truy bắt: một hoặc nhiều NPC bị truy nã bỏ chạy, đội phải bắt và nộp ở đồn
    Contraband,   // Tịch thu hàng cấm: hàng cấm rải ngoài thế giới, đội nhặt (tịch thu) cho đủ số lượng
    Brawl         // Ẩu đả: nhóm NPC lao vào đánh nhau, đội phải khống chế (bắt / hạ gục) hết
}

/// <summary>Cách vụ án hiện mục tiêu trên minimap (xem MapMarkers).</summary>
public enum MapMarkerMode
{
    None,       // không hiện
    Entity,     // marker bám theo từng mục tiêu (NPC / món hàng cấm) — biết vị trí chính xác
    Location    // MỘT điểm cố định tại trung tâm các mục tiêu lúc bắt đầu — chỉ là khu vực gợi ý
}

/// <summary>
/// Dữ liệu của một Minor Case nằm trong DailyTask.Task (type = MinorCase).
/// Phần chung: tên, thông báo, giới hạn thời gian, thưởng / phạt uy tín. Phần riêng theo subType: xem comment từng nhóm.
/// Hoàn thành / thất bại do MinorCaseSystem (host) theo dõi.
/// </summary>
[Serializable]
public class MinorCaseData
{
    public MinorCaseSubType subType = MinorCaseSubType.Pursuit;

    // ── Chung ────────────────────────────────────────────────────
    [Tooltip("Tên vụ án nhỏ (hiện trong thông báo). Trống = tên subType")]
    public string caseName = "";

    [Tooltip("Thông báo gửi cho cả đội khi vụ án bắt đầu. Trống = dùng câu mặc định theo subType")]
    [TextArea(1, 3)] public string announcement = "";

    [Tooltip("Hiện mục tiêu trên minimap: None = không hiện, Entity = bám theo từng mục tiêu, Location = một điểm cố định (khu vực gợi ý). Cần component MapMarkers trong scene")]
    public MapMarkerMode mapMarker = MapMarkerMode.Entity;

    [Tooltip("Số GIỜ TRONG GAME để giải quyết vụ án (24 giờ = 1 ngày). 0 = không giới hạn")]
    [Min(0f)] public float timeLimitHours = 0f;

    [Tooltip("Uy tín cộng khi giải quyết xong vụ án")]
    public int rewardReputation = 10;

    [Tooltip("Uy tín bị trừ khi hết giờ mà chưa giải quyết xong")]
    [Min(0)] public int failReputationPenalty = 5;

    [Tooltip("Khu diễn ra vụ án (component District trong scene). Chọn khu thì zone lấy từ khu đó và bỏ qua Zone Group / NPC Zone bên dưới. Any = nhập tay như cũ")]
    public DistrictType district = DistrictType.Any;

    // ── Dùng chung theo subType ──────────────────────────────────
    [Tooltip("Pursuit: số nghi phạm. Contraband: số món hàng cấm. Brawl: số NPC ẩu đả (tối thiểu 2)")]
    [Min(1)] public int amount = 1;

    [Tooltip("Pursuit / Brawl (khi District = Any): chỉ số zone trong NpcSpawner.zones nơi NPC xuất hiện (-1 = ngẫu nhiên)")]
    public int npcZone = -1;

    [Tooltip("Pursuit / Brawl: loại NPC. Trống = random theo weight của NpcSpawner. Brawl cần NPC có vũ khí (NpcData.weapon) mới gây sát thương")]
    public NpcData npcData;

    // ── Pursuit ──────────────────────────────────────────────────
    [Tooltip("Bật: nghi phạm liên tục bỏ chạy khỏi người chơi gần nhất cho tới khi bị khống chế. Tắt: chỉ chạy một lần rồi đi dạo")]
    public bool keepRunning = true;

    // ── Contraband ───────────────────────────────────────────────
    [Tooltip("Item hàng cấm (nên đặt Item Type = Evidence, Have Life Time = false)")]
    public Item contrabandItem;

    [Tooltip("Contraband (khi District = Any): chỉ số trong DayNightCycle2D.zoneGroups — hàng cấm rải trong ItemZone của zone group này")]
    public int zoneGroup = 0;

    /// <summary>Tên hiển thị của vụ án: caseName, trống thì tên subType.</summary>
    public string CaseTitle => string.IsNullOrWhiteSpace(caseName) ? subType.ToString() : caseName;
}
