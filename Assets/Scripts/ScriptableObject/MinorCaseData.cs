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
    Brawl,        // Ẩu đả: nhóm NPC lao vào đánh nhau, đội phải khống chế (bắt / hạ gục) hết
    Obtain,       // Xin item: NPC nhờ đưa một item (tạo tự động khi chat "Need any help?", KHÔNG dùng trong DailyTask)
    Vandalism,    // Phá hoại: NPC lao vào đập một Building (mỗi sát thương làm mất uy tín); đội khống chế hết kẻ phá hoại. Inspect building để lấy item liên quan
    AtmRobbery,   // Cướp ATM: băng cướp phá ATM, hết thời gian thì cuỗm tiền bỏ chạy; đội phải bắt và nộp ở đồn. Inspect ATM để lấy item liên quan
    Investigation // Điều tra: tìm đủ đầu mối tại một khu vực (hỏi NPC gần đó / Inspect building / nhặt item trên đất) để lộ ra nghi phạm, rồi bắt họ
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

    [Tooltip("Bật: số lượng thực tế = Amount × số người chơi đang trong phiên lúc vụ án bắt đầu")]
    public bool scaleWithPlayers = false;

    [Tooltip("Pursuit / Brawl (khi District = Any): chỉ số zone trong NpcSpawner.zones nơi NPC xuất hiện (-1 = ngẫu nhiên)")]
    public int npcZone = -1;

    [Tooltip("Pursuit / Brawl: loại NPC. Trống = random theo weight của NpcSpawner. Brawl cần NPC có vũ khí (NpcData.weapon) mới gây sát thương")]
    public NpcData npcData;

    // ── Pursuit ──────────────────────────────────────────────────
    [Tooltip("Bật: nghi phạm liên tục bỏ chạy khỏi người chơi gần nhất cho tới khi bị khống chế. Tắt: chỉ chạy một lần rồi đi dạo")]
    public bool keepRunning = true;

    // ── Contraband ───────────────────────────────────────────────
    [Tooltip("Danh sách hàng cấm + weight (giống Item Group): mỗi món được bốc ngẫu nhiên theo weight. Bất kỳ loại Item nào cũng được")]
    public ItemGroup contrabandGroup;

    [Tooltip("Có NPC đứng canh quanh hàng cấm. Bị khống chế / bắt như tội phạm bình thường; không bắt buộc để hoàn thành vụ án")]
    public bool spawnGuards = false;

    [Tooltip("Số NPC canh (nhân theo số người chơi nếu bật Scale with player amount). Mỗi NPC đứng gần một món hàng cấm ngẫu nhiên")]
    [Min(1)] public int guardAmount = 1;

    [Tooltip("Loại NPC canh. Trống = random theo weight của NpcSpawner")]
    public NpcData guardNpcData;

    [Tooltip("(Cũ) một item cố định — chỉ dùng khi Contraband Group trống")]
    public Item contrabandItem;

    [Tooltip("Contraband (khi District = Any): chỉ số trong DayNightCycle2D.zoneGroups — hàng cấm rải trong ItemZone của zone group này")]
    public int zoneGroup = 0;

    // ── Building (Vandalism / AtmRobbery) ────────────────────────
    [Tooltip("Vandalism: bật = phá building bất kỳ; tắt = chỉ phá loại Building Sub Type bên dưới. AtmRobbery luôn nhắm ATM, bỏ qua field này")]
    public bool anyBuilding = true;

    [Tooltip("Vandalism (khi Any Building tắt): loại building bị phá (Camera, Vendor, Storage...)")]
    public BuildingSubType buildingSubType = BuildingSubType.Camera;

    [Tooltip("Item xuất ra khi người chơi Inspect building của vụ án (bốc ngẫu nhiên theo weight). Trống = building không cho Inspect")]
    public ItemGroup buildingItems;

    [Tooltip("Số món bốc từ Building Items mỗi lần Inspect")]
    [Min(1)] public int buildingItemAmount = 1;

    [Tooltip("Vandalism: bật = kẻ phá hoại liên tục quay lại đập building tới khi bị khống chế. Tắt: chỉ lao vào một lần")]
    public bool keepAttacking = true;

    [Tooltip("AtmRobbery: số GIÂY (thực) từ lúc bắt đầu phá ATM tới khi cướp xong và bỏ chạy. Đội khống chế hết băng cướp trước đó thì ATM an toàn")]
    [Min(1f)] public float robSeconds = 30f;

    [Tooltip("AtmRobbery: uy tín bị trừ ngay khi ATM bị cướp xong (ngoài uy tín mất do ATM bị đập)")]
    [Min(0)] public int robbedReputationPenalty = 5;

    // ── Investigation ────────────────────────────────────────────
    // Vị trí điều tra = một Item Zone ngẫu nhiên của District (hoặc zoneGroup khi District = Any), giống Contraband.
    // Amount = số nghi phạm bị lộ ra khi đủ đầu mối (chọn từ dân thường đang đi lại; thiếu thì spawn thêm).
    [Tooltip("Investigation: số đầu mối cần có để lộ nghi phạm (tự giới hạn theo tổng số nguồn đầu mối thực sự tạo được)")]
    [Min(1)] public int cluesNeeded = 2;

    [Tooltip("Investigation: số món đầu mối nằm trên đất trong khu vực (bốc theo weight từ Clue Items). Nhặt = có đầu mối")]
    [Min(0)] public int clueGroundAmount = 2;

    [Tooltip("Investigation: item đầu mối nằm trên đất (item + weight)")]
    public ItemGroup clueItems;

    [Tooltip("Investigation: số NPC gần khu vực là nhân chứng. Thẩm vấn họ để lấy đầu mối: hỏi khéo (ít khi thành công), nhờ vả (đưa item) hoặc ép bằng uy tín (đe doạ / doạ tống vào ngục)")]
    [Min(0)] public int clueWitnesses = 1;

    [Tooltip("Investigation: một Building gần khu vực giữ đầu mối. Inspect building để lấy")]
    public bool clueBuilding = false;

    /// <summary>Số lượng thực tế: amount (× số người chơi nếu bật scaleWithPlayers), không nhỏ hơn `min`.</summary>
    public int ScaledAmount(int min)
    {
        int n = amount;
        if (scaleWithPlayers) n *= PlayerCount();
        return Mathf.Max(min, n);
    }

    /// <summary>Số NPC canh thực tế (× số người chơi nếu bật scaleWithPlayers).</summary>
    public int ScaledGuards() { return Mathf.Max(1, scaleWithPlayers ? guardAmount * PlayerCount() : guardAmount); }

    /// <summary>Số người chơi hiện có (đếm Player dưới Game.g_players), tối thiểu 1.</summary>
    public static int PlayerCount()
    {
        int count = 0;
        if (Game.g_players != null)
            foreach (Transform t in Game.g_players.transform)
                if (t.GetComponent<Player>() != null) count++;
        return Mathf.Max(1, count);
    }

    /// <summary>Tên hiển thị của vụ án: caseName, trống thì tên subType.</summary>
    public string CaseTitle => string.IsNullOrWhiteSpace(caseName) ? subType.ToString() : caseName;
}
