using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Chế độ vụ án: có biết ai là trùm không.</summary>
public enum MajorBossMode
{
    Known,     // Biết rõ trùm (tên hiện trên HUD). Tìm đủ đầu mối/bằng chứng thì trùm lộ tội, rồi bắt
    Unknown    // Không biết trùm. Trùm lẫn trong nhóm nghi phạm; người chơi lần theo đầu mối rồi thử bắt: trúng trùm là xong, không thì bắt nốt những người còn lại
}

/// <summary>Loại node trong kịch bản vụ án lớn.</summary>
public enum MajorNodeKind
{
    Informant,    // NPC đầu mối: phải làm cho họ khai (hỏi khéo / nhờ vả / đe doạ) để lấy bằng chứng
    WorldObject,  // Vật thể ngoài thế giới: Inspect một Building hoặc nhặt một Item trên đất
    Boss,         // NPC trùm (đúng 1). Known: dân thường tới khi đủ bằng chứng. Unknown: là tội phạm ngay từ đầu, lẫn với nhóm nghi phạm
    Suspect       // Nghi phạm / đàn em: tội phạm ngay từ đầu, bắt được thì tính. Chủ yếu dùng cho chế độ Unknown
}

/// <summary>Cách làm cho một Informant chịu khai (chọn nhiều được).</summary>
[Flags]
public enum MajorUnlockMethod
{
    None       = 0,
    Ask        = 1,    // Hỏi khéo: có tỉ lệ thành công (giảm theo độ gan của NPC)
    Favor      = 2,    // Làm việc giúp: đưa item NPC đòi (Favor Item)
    Threaten   = 4,    // Đe doạ: tốn uy tín
    JailThreat = 8     // Dọa tống vào ngục: tốn nhiều uy tín hơn, dễ khai hơn
}

public enum MajorObjectType
{
    Building,    // Inspect một Building (lọc theo BuildingSubType, nằm trong zone nếu có Zone Name)
    GroundItem   // Một Item nằm trên đất trong zone, nhặt là xong
}

/// <summary>
/// Kịch bản một vụ án lớn (Major Case). Người chơi TỰ điều tra: game chỉ cho biết vài địa điểm (zone) và vài NPC để bắt đầu,
/// mọi thứ còn lại phải tự tìm. HUD riêng (MajorCaseHUD) liệt kê địa điểm, NPC đã gặp, đầu mối đã có.
///
/// Cây: mỗi node có thể "requires" các node khác — node chỉ khai/mở được khi đủ node con đã xong. Node lá mở ngay từ đầu.
/// Thông tin hiện lên HUD theo "reveals": xong một node thì lộ ra node/địa điểm khác (NPC đầu mối chỉ điểm).
///
/// Vụ án TỒN TẠI MÃI cho tới khi được giải (không giờ giới hạn, không thất bại); càng để lâu LoopCount càng cao → càng khó.
/// Tạo: Create ▸ Items ▸ MajorCase rồi đặt asset vào Resources/Add/MajorCase. Vụ án lớn KHÔNG chạy theo DailyTask: khi game bắt đầu và NPC đã sinh xong,
/// MajorCaseSystem random một kịch bản trong thư mục đó. Chỉ MỘT vụ chạy cùng lúc. Giải xong = thắng, người chơi vote tiếp tục (vụ mới random) hay thôi.
/// Tên zone = tên GameObject của BoxCollider2D trong NpcSpawner.zones.
/// </summary>
[CreateAssetMenu(fileName = "MajorCase", menuName = "Items/MajorCase")]
public class MajorCaseData : ScriptableObject
{
    [Serializable]
    public class MinionEntry
    {
        [Tooltip("Loại NPC tay sai. Trống = random theo weight của NpcSpawner")]
        public NpcData npcData;
        [Min(1)] public int amount = 2;
    }

    [Serializable]
    public class Node
    {
        [Tooltip("ID duy nhất trong vụ án — các node khác tham chiếu tới ID này (Requires / Reveals)")]
        public string id = "";
        [Tooltip("Tên dự phòng hiển thị trên HUD khi NPC chưa có tên. NPC thật hiện tên của NPC")]
        public string title = "";
        public MajorNodeKind kind = MajorNodeKind.Informant;

        [Header("Cây điều kiện")]
        [Tooltip("ID các node con phải xong TRƯỚC khi node này khai / mở được. Trống = làm được ngay")]
        public List<string> requires = new List<string>();
        [Tooltip("Cần xong bao nhiêu node trong 'Requires' (0 = tất cả)")]
        [Min(0)] public int requiredCount = 0;

        [Header("Thông tin lộ ra (HUD)")]
        [Tooltip("Hiện trên HUD ngay từ đầu vụ án. (Boss ở chế độ Known luôn hiện)")]
        public bool startKnown = false;
        [Tooltip("Khi node này XONG: các node (ID) này hiện lên HUD — NPC/nghi phạm được chỉ điểm")]
        public List<string> reveals = new List<string>();
        [Tooltip("Khi node này XONG: các địa điểm (tên GameObject của zone) này hiện lên HUD + minimap")]
        public List<string> revealZones = new List<string>();

        [Header("Kết quả")]
        [Tooltip("Tên bằng chứng nhận được khi node xong (hiện ở mục Evidence trên HUD). Trống = tên node")]
        public string evidenceName = "";
        [Tooltip("Uy tín cộng khi node xong")]
        public int rewardReputation = 0;

        [Header("Vị trí")]
        [Tooltip("Tên GameObject của zone (trong NpcSpawner.zones) nơi NPC/vật thể xuất hiện. Trống = zone ngẫu nhiên")]
        public string zoneName = "";

        [Header("NPC (Informant / Boss / Suspect)")]
        [Tooltip("Loại NPC. Trống = random theo weight của NpcSpawner")]
        public NpcData npcData;
        [Tooltip("Tên cố định của NPC (để HUD / lời chỉ điểm nhắc tới). Trống = tên ngẫu nhiên do NpcSpawner gán")]
        public string npcName = "";

        [Header("Informant — cách làm NPC khai")]
        public MajorUnlockMethod methods = MajorUnlockMethod.Ask | MajorUnlockMethod.Favor | MajorUnlockMethod.Threaten | MajorUnlockMethod.JailThreat;
        [Tooltip("Ask: tỉ lệ thành công cơ bản (trước khi trừ độ gan của NPC)")]
        [Range(0f, 1f)] public float askChance = 0.35f;
        [Tooltip("Favor: item NPC đòi. Người chơi đưa đủ thì NPC khai")]
        public Item favorItem;
        [Min(1)] public int favorAmount = 1;
        [Tooltip("Câu NPC nói khi node còn KHOÁ (chưa đủ bằng chứng để ép khai)")]
        [TextArea(1, 2)] public string lockedLine = "I've got nothing to say to you. Not without proof.";
        [Tooltip("Câu NPC nói khi chịu khai (đây là chỗ nên nhắc tới người / nơi tiếp theo)")]
        [TextArea(1, 2)] public string revealLine = "Alright... I'll tell you what I know.";

        [Header("AI Chat (Informant / Boss / Suspect)")]
        [Tooltip("Bật: NPC của node này chat bằng AI (RAG + LLM) thay cho kịch bản Ask/Favor/Threaten cố định")]
        public bool aiChat = false;
        [Tooltip("NPCProfileSO của NPC này: tính cách, văn phong, kiến thức, deal. Kéo asset vào đây, ID sẽ tự điền")]
        public PoliceInterrogation.NPCProfileSO aiProfile;
        [Tooltip("ID của NPCProfileSO (vd NPC_GUARD). Tự điền khi kéo aiProfile vào; có thể sửa tay nếu không dùng aiProfile")]
        public string aiProfileId = "";
        [Tooltip("Node XONG khi người chơi đã khai thác ĐỦ các fact này (ID của CaseFactSO) qua chat AI. Trống = node không tự xong nhờ AI (vẫn dùng Methods bên trên)")]
        public List<string> completeOnFactIds = new List<string>();

        [Header("WorldObject")]
        public MajorObjectType objectType = MajorObjectType.Building;
        [Tooltip("Building: chỉ định đúng building theo Building Id (khai báo trên Building). Có ID thì bỏ qua Any Building / Sub Type / zone. Trống = chọn theo loại + zone")]
        public string buildingId = "";
        [Tooltip("Building: bật = building bất kỳ; tắt = chỉ loại bên dưới")]
        public bool anyBuilding = false;
        public BuildingSubType buildingSubType = BuildingSubType.Camera;
        [Tooltip("GroundItem: item nằm trên đất (nhặt = xong node)")]
        public Item groundItem;

        [Header("Boss (chế độ Known) — tay sai spawn khi trùm lộ tội")]
        public List<MinionEntry> minions = new List<MinionEntry>();
        [Tooltip("Bật: số tay sai = Amount × số người chơi")]
        public bool scaleMinionsWithPlayers = false;
        [Tooltip("Thông báo khi trùm lộ tội. Trống = câu mặc định. Dùng {name} cho tên trùm")]
        [TextArea(1, 3)] public string revealAnnouncement = "";
        [Tooltip("Uy tín cộng khi bắt được trùm (nộp ở đồn)")]
        public int arrestReputation = 30;

        public string Title => string.IsNullOrWhiteSpace(title) ? id : title;
        public string EvidenceLabel => string.IsNullOrWhiteSpace(evidenceName) ? Title : evidenceName;
        public bool IsNpc => kind != MajorNodeKind.WorldObject;
        public bool IsCriminalFromStart => kind == MajorNodeKind.Suspect;

        /// <summary>Node là NPC, bật AI chat và đã có ID profile → NPC này chat được bằng AI.</summary>
        public bool UsesAi => IsNpc && aiChat && !string.IsNullOrWhiteSpace(aiProfileId);
        public string AiProfileId => string.IsNullOrWhiteSpace(aiProfileId) ? "" : aiProfileId.Trim();
        /// <summary>Node tự xong khi đủ fact được khai thác qua chat AI.</summary>
        public bool CompletesByAiFacts => UsesAi && completeOnFactIds != null && completeOnFactIds.Count > 0;

        /// <summary>Số node con cần xong để node này mở.</summary>
        public int NeededChildren
        {
            get
            {
                int n = requires != null ? requires.Count : 0;
                return requiredCount > 0 ? Mathf.Min(requiredCount, n) : n;
            }
        }
    }

    [Header("Vụ án")]
    [Tooltip("Tên vụ án (hiện trên HUD). Trống = tên asset")]
    public string caseName = "";
    [Tooltip("Màu riêng của vụ án (tiêu đề HUD)")]
    public Color caseColor = new Color(0.70f, 0.45f, 0.95f);
    [Tooltip("Known: biết rõ trùm (tên hiện trên HUD), tìm đầu mối rồi bắt. Unknown: không biết trùm, tự điều tra và thử bắt")]
    public MajorBossMode bossMode = MajorBossMode.Known;
    [Tooltip("Thông báo khi vụ án bắt đầu (KHÔNG chỉ chỗ cụ thể — người chơi tự điều tra)")]
    [TextArea(1, 3)] public string announcement = "A major case has been opened.";

    [Header("AI Chat")]
    [Tooltip("CaseDefinitionSO chứa fact / bằng chứng / deal / NPC profile cho các node bật AI Chat. Bắt buộc khi có node bật AI Chat")]
    public PoliceInterrogation.CaseDefinitionSO aiCase;

    [Header("Điểm xuất phát")]
    [Tooltip("Các địa điểm (tên GameObject của zone trong NpcSpawner.zones) hiện sẵn trên HUD + minimap lúc bắt đầu")]
    public List<string> startLocations = new List<string>();

    [Header("Unknown mode")]
    [Tooltip("Bật: phải bắt HẾT nghi phạm (kể cả trùm) mới xong vụ án. Tắt: bắt được trùm là xong (nhưng chưa biết ai là trùm nên thường phải bắt gần hết)")]
    public bool mustArrestAllSuspects = false;

    [Header("Độ khó theo thời gian (LoopCount)")]
    [Tooltip("Vụ này chỉ được random khi LoopCount >= giá trị này. Vụ khó nên đặt cao hơn")]
    [Min(1)] public int minLoop = 1;
    [Tooltip("Known: mỗi loop sau loop 1 thêm bấy nhiêu tay sai khi trùm lộ tội (làm tròn xuống)")]
    [Min(0f)] public float extraMinionsPerLoop = 1f;
    [Tooltip("Mỗi loop sau loop 1 trừ bấy nhiêu vào tỉ lệ hỏi khéo thành công của đầu mối")]
    [Range(0f, 0.2f)] public float askChancePenaltyPerLoop = 0.04f;

    [Tooltip("Trùm / nghi phạm: mỗi loop sau loop 1 thêm bấy nhiêu % máu (0.15 = +15%/loop). Cộng thêm vào scale của NpcData")]
    [Min(0f)] public float bossHealthPercentPerLoop = 0.15f;
    [Tooltip("Tay sai: mỗi loop sau loop 1 thêm bấy nhiêu % máu")]
    [Min(0f)] public float minionHealthPercentPerLoop = 0.1f;

    [Header("Phần thưởng")]
    [Tooltip("Uy tín cộng khi hoàn thành vụ án (ngoài thưởng từng node)")]
    public int rewardReputation = 50;

    [Header("Cây node")]
    public List<Node> nodes = new List<Node>();

    public string CaseTitle => string.IsNullOrWhiteSpace(caseName) ? name : caseName;

    public Node Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (Node n in nodes) if (n != null && n.id == id) return n;
        return null;
    }

    /// <summary>Có ít nhất một node bật AI Chat.</summary>
    public bool HasAiNodes
    {
        get
        {
            foreach (Node n in nodes) if (n != null && n.UsesAi) return true;
            return false;
        }
    }

    /// <summary>Tìm node theo ID NPCProfileSO (dùng khi NPC bắt đầu chat để biết thuộc node nào). Null nếu không có.</summary>
    public Node FindByAiProfile(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return null;
        string key = profileId.Trim();
        foreach (Node n in nodes) if (n != null && n.UsesAi && n.AiProfileId == key) return n;
        return null;
    }

    public Node Boss
    {
        get
        {
            foreach (Node n in nodes) if (n != null && n.kind == MajorNodeKind.Boss) return n;
            return null;
        }
    }

    /// <summary>Kiểm tra kịch bản: trả về danh sách lỗi (rỗng = hợp lệ). Dùng ở OnValidate, Editor và khi bắt đầu vụ án.</summary>
    public List<string> Validate()
    {
        var errors = new List<string>();
        var ids = new HashSet<string>();
        int bossCount = 0, suspectCount = 0;

        foreach (Node n in nodes)
        {
            if (n == null) continue;
            if (string.IsNullOrWhiteSpace(n.id)) { errors.Add("Có node chưa đặt ID."); continue; }
            if (!ids.Add(n.id)) errors.Add($"ID trùng: '{n.id}'.");
            if (n.kind == MajorNodeKind.Boss) bossCount++;
            if (n.kind == MajorNodeKind.Suspect) suspectCount++;
        }
        if (bossCount != 1) errors.Add($"Cần đúng 1 node Boss (đang có {bossCount}).");
        if (bossMode == MajorBossMode.Unknown && suspectCount == 0)
            errors.Add("Chế độ Unknown cần ít nhất 1 node Suspect (nghi phạm khác) để trùm lẫn vào.");

        foreach (Node n in nodes)
        {
            if (n == null || string.IsNullOrWhiteSpace(n.id)) continue;

            foreach (string r in n.requires)
            {
                if (r == n.id) errors.Add($"'{n.id}' requires chính nó.");
                else if (!ids.Contains(r)) errors.Add($"'{n.id}' requires ID không tồn tại: '{r}'.");
            }
            foreach (string r in n.reveals)
                if (!ids.Contains(r)) errors.Add($"'{n.id}' reveals ID không tồn tại: '{r}'.");
            if (n.requiredCount > n.requires.Count)
                errors.Add($"'{n.id}': Required Count ({n.requiredCount}) lớn hơn số node trong Requires ({n.requires.Count}).");

            switch (n.kind)
            {
                case MajorNodeKind.Informant:
                    if (n.methods == MajorUnlockMethod.None && !n.CompletesByAiFacts) errors.Add($"'{n.id}' (Informant): chưa chọn cách làm NPC khai (Methods) — không bao giờ khai được.");
                    if (n.methods == MajorUnlockMethod.Favor && n.favorItem == null)
                        errors.Add($"'{n.id}' (Informant): chỉ cho phép Favor nhưng chưa gán Favor Item.");
                    break;
                case MajorNodeKind.WorldObject:
                    if (n.objectType == MajorObjectType.GroundItem && n.groundItem == null)
                        errors.Add($"'{n.id}' (WorldObject): GroundItem nhưng chưa gán Ground Item.");
                    break;
                case MajorNodeKind.Boss:
                    if (bossMode == MajorBossMode.Known && n.requires.Count == 0)
                        errors.Add($"'{n.id}' (Boss, Known): chưa requires node nào — trùm sẽ lộ tội ngay từ đầu.");
                    break;
            }
        }

        ValidateAi(errors);

        // Chu trình trong requires
        var state = new Dictionary<string, int>();   // 1 = đang duyệt, 2 = xong
        foreach (Node n in nodes)
            if (n != null && !string.IsNullOrWhiteSpace(n.id)) FindCycle(n.id, state, errors);

        // Chế độ Known: node Informant / WorldObject nào không ai requires thì không ảnh hưởng gì tới trùm
        if (bossMode == MajorBossMode.Known && Boss != null)
        {
            var reach = new HashSet<string>();
            Collect(Boss.id, reach);
            foreach (Node n in nodes)
                if (n != null && !string.IsNullOrWhiteSpace(n.id) && n.kind != MajorNodeKind.Suspect && !reach.Contains(n.id))
                    errors.Add($"'{n.id}' không nằm trong cây của Boss (không node nào requires nó) — node thừa.");
        }
        return errors;
    }

    /// <summary>Kiểm tra dữ liệu AI Chat (tham chiếu SO trực tiếp, không cần reflection).</summary>
    private void ValidateAi(List<string> errors)
    {
        var profileIds = new HashSet<string>();
        bool anyAi = false;

        foreach (Node n in nodes)
        {
            if (n == null || string.IsNullOrWhiteSpace(n.id)) continue;

            if (n.aiChat && !n.IsNpc)
            {
                errors.Add($"'{n.id}' (WorldObject): không có NPC nên không bật được AI Chat.");
                continue;
            }
            if (!n.aiChat)
            {
                if (n.completeOnFactIds != null && n.completeOnFactIds.Count > 0)
                    errors.Add($"'{n.id}': có Complete On Fact Ids nhưng chưa bật AI Chat.");
                continue;
            }

            anyAi = true;
            if (string.IsNullOrWhiteSpace(n.aiProfileId))
            {
                errors.Add($"'{n.id}': bật AI Chat nhưng chưa có AI Profile / AI Profile Id.");
                continue;
            }
            if (!profileIds.Add(n.AiProfileId))
                errors.Add($"'{n.id}': AI Profile Id '{n.AiProfileId}' đã được node khác dùng (mỗi NPC một profile).");

            if (n.completeOnFactIds != null)
                foreach (string f in n.completeOnFactIds)
                    if (string.IsNullOrWhiteSpace(f)) { errors.Add($"'{n.id}': Complete On Fact Ids có phần tử trống."); break; }
        }

        if (!anyAi) return;
        if (aiCase == null) { errors.Add("Có node bật AI Chat nhưng chưa gán AI Case (CaseDefinitionSO)."); return; }

        var caseNpcIds = new HashSet<string>();
        if (aiCase.npcs != null)
            foreach (var p in aiCase.npcs) if (p != null && !string.IsNullOrWhiteSpace(p.Id)) caseNpcIds.Add(p.Id.Trim());
        var caseFactIds = new HashSet<string>();
        if (aiCase.facts != null)
            foreach (var f in aiCase.facts) if (f != null && !string.IsNullOrWhiteSpace(f.Id)) caseFactIds.Add(f.Id.Trim());

        foreach (Node n in nodes)
        {
            if (n == null || !n.UsesAi) continue;
            if (!caseNpcIds.Contains(n.AiProfileId))
                errors.Add($"'{n.id}': NPC profile '{n.AiProfileId}' không có trong danh sách NPC của AI Case '{aiCase.name}'.");
            if (n.completeOnFactIds != null)
                foreach (string f in n.completeOnFactIds)
                    if (!string.IsNullOrWhiteSpace(f) && !caseFactIds.Contains(f.Trim()))
                        errors.Add($"'{n.id}': fact '{f}' không có trong AI Case '{aiCase.name}'.");
        }
    }

    private void FindCycle(string id, Dictionary<string, int> state, List<string> errors)
    {
        if (state.TryGetValue(id, out int s)) { if (s == 1) errors.Add($"Chu trình requires tại '{id}'."); return; }
        state[id] = 1;
        Node n = Find(id);
        if (n != null) foreach (string r in n.requires) FindCycle(r, state, errors);
        state[id] = 2;
    }

    private void Collect(string id, HashSet<string> reach)
    {
        if (!reach.Add(id)) return;
        Node n = Find(id);
        if (n != null) foreach (string r in n.requires) Collect(r, reach);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Kéo NPCProfileSO vào node → tự điền aiProfileId (không ghi đè khi asset chưa có ID)
        foreach (Node n in nodes)
        {
            if (n == null || n.aiProfile == null) continue;
            string id = n.aiProfile.Id;
            if (!string.IsNullOrWhiteSpace(id) && n.aiProfileId != id) n.aiProfileId = id;
        }

        foreach (string e in Validate()) Debug.LogWarning($"[MajorCase] '{name}': {e}", this);
    }
#endif
}
