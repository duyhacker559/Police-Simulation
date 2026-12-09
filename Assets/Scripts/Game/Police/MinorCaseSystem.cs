using Fusion;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Theo dõi các vụ án nhỏ (DailyTask type = MinorCase) đang chạy. Chỉ host làm việc; các máy khác chỉ nhận thông báo / uy tín như thường.
/// DayNightCycle2D gọi Start* khi tới giờ của task và gọi Tick mỗi frame.
///
///  Pursuit    — spawn `amount` NPC tội phạm; xong khi TẤT CẢ đã được nộp ở đồn (Npc.Arrested). Hết giờ: số còn lại trốn thoát (despawn).
///  Contraband — hàng cấm do DayNightCycle2D rải; xong khi nhặt (tịch thu) đủ (PlayerInventory gọi OnItemCollected). Hết giờ: hàng bị tẩu tán (despawn).
///  Vandalism  — spawn kẻ phá hoại cạnh một Building (lọc theo BuildingSubType); chúng đập building (HealthSystem.Damaged → Building trừ uy tín).
///               Xong khi TẤT CẢ bị khống chế. Building có thể Inspect (nếu có Building Items) để lấy item liên quan. Hết giờ: chúng bỏ đi.
///  AtmRobbery — băng cướp phá một ATM; sau robSeconds mà chưa bị khống chế hết thì ATM bị cướp (trừ uy tín) và số còn lại bỏ chạy;
///               xong khi số bỏ chạy được nộp ở đồn. Inspect ATM để lấy item liên quan. Hết giờ: kẻ còn lại trốn thoát.
///  Brawl      — spawn nhóm NPC gần nhau, liên tục lao vào đánh nhau; xong khi TẤT CẢ đã bị khống chế (Surrender / Down / bị mang / đã nộp).
///               Hết giờ: nhóm giải tán (bỏ cờ tội phạm).
///  Investigation — 2 giai đoạn. (1) "Search for clues": đầu mối nằm ở MỘT khu vực: item trên đất (nhặt), NPC gần đó (chat), Building (Inspect).
///               HUD chỉ hiện "search for clues", không lộ nghi phạm. (2) Đủ đầu mối → nghi phạm lộ ra (chọn từ dân thường), như Pursuit:
///               bắt và nộp ở đồn. Hết nguồn đầu mối mà chưa đủ / hết giờ = thất bại.
///
/// Minimap: theo MinorCaseData.mapMarker, mục tiêu được đánh dấu qua MapMarkers (Entity = bám theo từng mục tiêu,
/// Location = một điểm ở trung tâm). Pursuit còn có marker "Destination" tại đồn cảnh sát khi có nghi phạm đang bị giữ.
///
/// Lưu ý: trạng thái nằm trong bộ nhớ host — host migration sẽ làm mất các vụ án đang dở.
/// </summary>
public static class MinorCaseSystem
{
    private class Case
    {
        public MinorCaseData data;
        public string title;
        public float hoursLeft = -1f;                          // < 0 = không giới hạn
        public readonly List<Npc> npcs = new List<Npc>();      // Pursuit / Brawl: những NPC còn chưa xong
        public readonly List<NetworkId> items = new List<NetworkId>();   // Contraband: hàng chưa bị nhặt
        public readonly List<Npc> guards = new List<Npc>();              // Contraband: NPC canh hàng
        public int total, done, lost;
        public Item requestItem; public int requestAmount;   // Obtain: item NPC xin

        // Minimap (id từ MapMarkers, 0 = không có)
        public readonly Dictionary<Npc, int> npcMarkers = new Dictionary<Npc, int>();
        public readonly Dictionary<NetworkId, int> itemMarkers = new Dictionary<NetworkId, int>();
        public int areaMarker;   // mapMarker = Location
        public int destMarker;   // Pursuit: nơi cần đến (đồn cảnh sát)

        // Building (Vandalism / AtmRobbery)
        public Building building;
        public bool inspectUsed;
        public bool robbed;          // AtmRobbery: ATM đã bị cướp, băng cướp đang chạy trốn
        public float robTimer;       // AtmRobbery: giây thực còn lại tới khi cướp xong
        public int buildingMarker;
        public readonly HashSet<Npc> started = new HashSet<Npc>();   // Vandalism (keepAttacking = false): NPC đã được cho lao vào building

        // Investigation
        public readonly List<Npc> witnesses = new List<Npc>();   // nhân chứng chưa được hỏi (npcs chỉ chứa nghi phạm SAU khi lộ)
        public int clues, cluesNeeded;
        public Vector2 areaCenter;
        public bool revealed;                                   // false = đang tìm đầu mối, true = đang bắt nghi phạm
    }

    private static readonly List<Case> cases = new List<Case>();
    private static bool subscribed;
    private static float checkTimer;
    private const float CheckInterval = 1f;

    /// <summary>Gói tội phạm rỗng dùng cho NPC của vụ án nhỏ: không rải đầu mối, không đồng hồ riêng (đồng hồ là của vụ án).</summary>
    private static CriminalPackage _plainPackage;
    private static CriminalPackage PlainPackage
    {
        get
        {
            if (_plainPackage == null)
            {
                _plainPackage = ScriptableObject.CreateInstance<CriminalPackage>();
                _plainPackage.hideFlags = HideFlags.HideAndDontSave;
                _plainPackage.caseName = "Minor case";
                _plainPackage.timeLimitHours = 0f;
            }
            return _plainPackage;
        }
    }

    public static int ActiveCount => cases.Count;

    private static bool IsHost
    {
        get
        {
            var gm = GameManager.Instance;
            return gm != null && gm.Runner != null && gm.Runner.IsServer && !HostMigrationManager.IsResuming;
        }
    }

    /// <summary>Xoá mọi vụ án đang chạy (gọi khi bắt đầu phiên mới).</summary>
    public static void Reset()
    {
        foreach (Case c in cases) ReleaseBuilding(c);
        cases.Clear();
        incidents.Clear();
        checkTimer = 0f;
        _lastHud = null;   // lần Tick kế tiếp gửi lại payload rỗng để xoá HUD
        MapMarkers.ClearAll();
    }

    // ── Bắt đầu vụ án ───────────────────────────────────────────────────

    public static void StartPursuit(MinorCaseData mc)
    {
        if (!IsHost || mc == null) return;
        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner == null) { Debug.LogWarning("[MinorCase] Pursuit nhưng scene thiếu NpcSpawner."); return; }

        Case c = NewCase(mc);
        for (int i = 0, n = mc.ScaledAmount(1); i < n; i++)
        {
            Npc npc = spawner.SpawnWanted(mc.npcData, ResolveNpcZone(spawner, mc), PlainPackage);   // mỗi nghi phạm một zone ngẫu nhiên trong khu
            if (npc == null) continue;
            c.npcs.Add(npc);
            FleeFromPlayers(npc);
        }

        if (c.npcs.Count == 0) { Debug.LogWarning($"[MinorCase] '{c.title}' (Pursuit): không spawn được NPC nào."); return; }
        c.total = c.npcs.Count;
        AddNpcMarkers(c, MapMarkerStyle.Suspect);
        Begin(c, $"New case: {c.title}. {c.total} suspect(s) on the run — arrest them and take them to the police station.");
    }

    public static void StartBrawl(MinorCaseData mc)
    {
        if (!IsHost || mc == null) return;
        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner == null) { Debug.LogWarning("[MinorCase] Brawl nhưng scene thiếu NpcSpawner."); return; }

        Case c = NewCase(mc);
        int zone = ResolveNpcZone(spawner, mc);   // cả nhóm ẩu đả dùng chung một zone
        Vector2? anchor = null;
        for (int i = 0, n = mc.ScaledAmount(2); i < n; i++)
        {
            Npc npc = spawner.SpawnWanted(mc.npcData, zone, PlainPackage, anchor);
            if (npc == null) continue;
            c.npcs.Add(npc);
            if (anchor == null) anchor = npc.transform.position;   // những NPC sau đứng quanh NPC đầu tiên
        }

        if (c.npcs.Count < 2)
        {
            Debug.LogWarning($"[MinorCase] '{c.title}' (Brawl): chỉ spawn được {c.npcs.Count} NPC, cần tối thiểu 2.");
            foreach (Npc n in c.npcs) if (n != null) n.ClearCriminal();
            return;
        }
        c.total = c.npcs.Count;
        AddNpcMarkers(c, MapMarkerStyle.Danger);
        Begin(c, $"New case: {c.title}. {c.total} people are brawling — break it up.");
        // Đòn đánh đầu tiên được gán ở lần Tick kế tiếp (NPC cần một nhịp để khởi tạo xong)
    }

    // ── Investigation ───────────────────────────────────────────────────

    /// <summary>`area` = khu vực điều tra (DayNightCycle2D chọn một Item Zone). Tạo các nguồn đầu mối quanh đó.</summary>
    public static void StartInvestigation(MinorCaseData mc, BoxCollider2D area)
    {
        if (!IsHost || mc == null || area == null) return;

        Case c = NewCase(mc);
        Vector2 center = area.bounds.center;
        string info = c.title.Length > 60 ? c.title.Substring(0, 60) : c.title;

        // 1) Item đầu mối trên đất, rải trong khu vực
        for (int i = 0; i < mc.clueGroundAmount; i++)
        {
            ItemInstance inst = RollItem(mc.clueItems, info);
            if (inst == null) { Debug.LogWarning($"[MinorCase] '{c.title}' (Investigation): Clue Items không có món hợp lệ."); break; }
            NetworkObject obj = GameManager.SpawnClueItem(inst, DayNightCycle2D.GetRandomPositionInBarrier(area, new Vector2(0.1f, 0.1f)));
            if (obj != null) c.items.Add(obj.Id);
        }

        // 2) Nhân chứng: những dân thường gần khu vực nhất
        if (mc.clueWitnesses > 0)
        {
            var pool = new List<Npc>();
            foreach (Npc npc in Npc.All) if (IsFreeCivilian(npc)) pool.Add(npc);
            pool.Sort((a, b) => ((Vector2)a.transform.position - center).sqrMagnitude
                        .CompareTo(((Vector2)b.transform.position - center).sqrMagnitude));
            for (int i = 0; i < mc.clueWitnesses && i < pool.Count; i++) c.witnesses.Add(pool[i]);
        }

        // 3) Building gần khu vực nhất giữ đầu mối (Inspect)
        Building bld = null;
        if (mc.clueBuilding)
        {
            float best = float.MaxValue;
            foreach (Building b in Building.All)
            {
                if (b == null || !b.IsAlive || IsBuildingBusy(b)) continue;
                float d = ((Vector2)b.transform.position - center).sqrMagnitude;
                if (d < best) { best = d; bld = b; }
            }
        }

        int sources = c.items.Count + c.witnesses.Count + (bld != null ? 1 : 0);
        if (sources == 0)
        {
            Debug.LogWarning($"[MinorCase] '{c.title}' (Investigation): không tạo được nguồn đầu mối nào (cần Clue Items, NPC gần đó hoặc Building).");
            return;
        }

        c.cluesNeeded = Mathf.Clamp(mc.cluesNeeded, 1, sources);
        c.total = c.cluesNeeded;
        c.areaCenter = center;
        if (bld != null) { c.building = bld; bld.SetInspectable(true); }

        AddInvestigationMarkers(c);
        Begin(c, $"New case: {c.title}. Something is going on — search the area for clues to find out who is responsible.");
    }

    private static void AddInvestigationMarkers(Case c)
    {
        switch (c.data.mapMarker)
        {
            case MapMarkerMode.Entity:
                AddItemMarkers(c);
                foreach (Npc w in c.witnesses)
                {
                    int id = MapMarkers.AddEntity(w.Object, MapMarkerStyle.Objective);
                    if (id != 0) c.npcMarkers[w] = id;
                }
                if (c.building != null && c.building.Object != null)
                    c.buildingMarker = MapMarkers.AddEntity(c.building.Object, MapMarkerStyle.Objective);
                break;

            case MapMarkerMode.Location:
                c.areaMarker = MapMarkers.AddLocation(c.areaCenter, MapMarkerStyle.Objective);
                break;
        }
    }

    /// <summary>Dân thường rảnh: có thể làm nhân chứng / bị lộ là nghi phạm.</summary>
    private static bool IsFreeCivilian(Npc n)
    {
        if (!IsAlive(n) || n.IsCriminal || n.State != NpcState.Idle || n.CarrierId.IsValid) return false;
        if (HasIncident(n)) return false;
        foreach (Case c in cases)
            if (c.npcs.Contains(n) || c.witnesses.Contains(n) || c.guards.Contains(n)) return false;
        return true;
    }

    /// <summary>Nhận một đầu mối; đủ thì lộ nghi phạm ngay.</summary>
    private static void GainClue(Case c, Player by, string toast)
    {
        c.clues++;
        if (by != null && !string.IsNullOrEmpty(toast)) by.Rpc_Toast(toast);
        if (c.clues >= c.cluesNeeded) Reveal(c);
    }

    /// <summary>NPC này là nhân chứng chưa khai của một vụ Investigation đang tìm đầu mối? (host)</summary>
    public static bool IsWitness(Npc npc)
    {
        if (npc == null) return false;
        foreach (Case c in cases)
            if (c.data.subType == MinorCaseSubType.Investigation && !c.revealed && c.witnesses.Contains(npc)) return true;
        return false;
    }

    /// <summary>Host (Npc gọi khi nhân chứng chịu khai — hỏi khéo / nhờ vả / ép bằng uy tín): ghi nhận đầu mối. true = đã ghi nhận.</summary>
    public static bool OnWitnessTalked(Npc npc, Player by)
    {
        if (!IsHost || npc == null) return false;
        foreach (Case c in cases)
        {
            if (c.data.subType != MinorCaseSubType.Investigation || c.revealed || !c.witnesses.Remove(npc)) continue;
            RemoveNpcMarker(c, npc);
            GainClue(c, by, $"{c.title}: {npc.DisplayName} gave you a clue.");
            return true;
        }
        return false;
    }

    /// <summary>Đủ đầu mối: dọn nguồn đầu mối, chọn nghi phạm từ dân thường (thiếu thì spawn thêm) và chuyển sang truy bắt.</summary>
    private static void Reveal(Case c)
    {
        if (c.revealed) return;
        c.revealed = true;

        NetworkRunner runner = GameManager.Instance.Runner;
        RemoveAllMarkers(c);
        ReleaseBuilding(c);
        c.building = null;
        foreach (NetworkId id in c.items)
            if (runner.TryFindObject(id, out NetworkObject no)) runner.Despawn(no);   // đầu mối còn lại không còn cần
        c.items.Clear();
        c.witnesses.Clear();

        int want = c.data.ScaledAmount(1);
        var pool = new List<Npc>();
        foreach (Npc npc in Npc.All) if (IsFreeCivilian(npc)) pool.Add(npc);

        while (c.npcs.Count < want && pool.Count > 0)
        {
            int i = UnityEngine.Random.Range(0, pool.Count);
            Npc suspect = pool[i];
            pool.RemoveAt(i);
            suspect.BecomeCriminal(PlainPackage);
            c.npcs.Add(suspect);
        }

        // Không đủ dân thường để chọn: spawn thêm nghi phạm
        NpcSpawner spawner = NpcSpawner.Instance;
        while (c.npcs.Count < want && spawner != null)
        {
            Npc extra = spawner.SpawnWanted(c.data.npcData, ResolveNpcZone(spawner, c.data), PlainPackage);
            if (extra == null) break;
            c.npcs.Add(extra);
        }

        if (c.npcs.Count == 0)
        {
            Debug.LogWarning($"[MinorCase] '{c.title}' (Investigation): đủ đầu mối nhưng không có / không spawn được nghi phạm nào — huỷ vụ án.");
            cases.Remove(c);
            Notify($"{c.title}: the trail led nowhere.");
            return;
        }

        c.total = c.npcs.Count;
        c.done = 0;
        c.lost = 0;
        AddNpcMarkers(c, MapMarkerStyle.Suspect);

        var names = new List<string>();
        foreach (Npc n in c.npcs) names.Add(n.DisplayName);
        Notify($"{c.title}: enough evidence! {string.Join(", ", names)} {(names.Count > 1 ? "are" : "is")} the culprit{(names.Count > 1 ? "s" : "")} — arrest and take them to the police station.");

        foreach (Npc n in c.npcs) FleeFromPlayers(n);
    }

    private static void UpdateInvestigation(Case c)
    {
        if (c.revealed) { UpdatePursuit(c); return; }   // giai đoạn 2 giống Pursuit

        // Nguồn đầu mối biến mất thì không còn nữa
        NetworkRunner runner = GameManager.Instance.Runner;
        for (int i = c.items.Count - 1; i >= 0; i--)
            if (!runner.TryFindObject(c.items[i], out NetworkObject _)) { RemoveItemMarker(c, c.items[i]); c.items.RemoveAt(i); }
        for (int i = c.witnesses.Count - 1; i >= 0; i--)
            if (!IsAlive(c.witnesses[i]) || c.witnesses[i].State == NpcState.Down) { RemoveNpcMarker(c, c.witnesses[i]); c.witnesses.RemoveAt(i); }

        bool buildingLeft = c.building != null && c.building.IsAlive && !c.inspectUsed;
        int remaining = c.items.Count + c.witnesses.Count + (buildingLeft ? 1 : 0);

        if (c.clues + remaining < c.cluesNeeded)
        {
            c.lost++;
            Notify($"{c.title}: the trail went cold.");
            Fail(c);
        }
    }

    // ── Building: Vandalism / AtmRobbery ────────────────────────────────

    public static void StartVandalism(MinorCaseData mc)
    {
        if (!IsHost || mc == null) return;
        Building target = PickBuilding(mc, !mc.anyBuilding, mc.buildingSubType);
        if (target == null) { Debug.LogWarning($"[MinorCase] '{mc.CaseTitle}' (Vandalism): không có Building phù hợp trong scene."); return; }

        Case c = NewCase(mc);
        if (!SpawnCrew(c, mc, target, MapMarkerStyle.Danger)) return;
        Begin(c, $"New case: {c.title}. {c.total} vandal(s) are wrecking the {target.displayName} — stop them before reputation drops.");
    }

    public static void StartAtmRobbery(MinorCaseData mc)
    {
        if (!IsHost || mc == null) return;
        Building target = PickBuilding(mc, true, BuildingSubType.ATM);
        if (target == null) { Debug.LogWarning($"[MinorCase] '{mc.CaseTitle}' (AtmRobbery): không có Building loại ATM trong scene."); return; }

        Case c = NewCase(mc);
        c.robTimer = Mathf.Max(1f, mc.robSeconds);
        if (!SpawnCrew(c, mc, target, MapMarkerStyle.Suspect)) return;
        Begin(c, $"New case: {c.title}. {c.total} robber(s) are breaking into the {target.displayName}! Stop them within {c.robTimer:0} seconds.");
    }

    /// <summary>Spawn băng nhóm quanh building, gắn building + marker + cờ Inspect vào vụ án. false nếu không spawn được ai.</summary>
    private static bool SpawnCrew(Case c, MinorCaseData mc, Building target, MapMarkerStyle style)
    {
        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner == null) { Debug.LogWarning($"[MinorCase] '{c.title}' ({mc.subType}) nhưng scene thiếu NpcSpawner."); return false; }

        c.building = target;
        Vector2 at = (Vector2)target.transform.position + Vector2.down * 2f;
        for (int i = 0, n = mc.ScaledAmount(1); i < n; i++)
        {
            Npc npc = spawner.SpawnWanted(mc.npcData, ResolveNpcZone(spawner, mc), PlainPackage, at);
            if (npc != null) c.npcs.Add(npc);
        }

        if (c.npcs.Count == 0) { Debug.LogWarning($"[MinorCase] '{c.title}' ({mc.subType}): không spawn được NPC nào."); c.building = null; return false; }
        c.total = c.npcs.Count;

        AddNpcMarkers(c, style);
        if (mc.mapMarker == MapMarkerMode.Entity && target.Object != null)
            c.buildingMarker = MapMarkers.AddEntity(target.Object, MapMarkerStyle.Objective);

        target.SetInspectable(HasValidItems(mc.buildingItems));
        // Đòn đầu tiên được gán ở lần Tick kế tiếp (NPC cần một nhịp để khởi tạo xong)
        return true;
    }

    /// <summary>Building còn đứng, đúng loại (nếu filter), trong khu (nếu chọn District), chưa thuộc vụ án khác. Không có trong khu thì lấy ở ngoài khu.</summary>
    private static Building PickBuilding(MinorCaseData mc, bool filterSubType, BuildingSubType subType)
    {
        var all = new List<Building>();
        var inDistrict = new List<Building>();
        District d = mc.district != DistrictType.Any ? District.Find(mc.district) : null;

        foreach (Building b in Building.All)
        {
            if (b == null || !b.IsAlive) continue;
            if (filterSubType && b.subType != subType) continue;
            if (IsBuildingBusy(b)) continue;
            all.Add(b);
            if (d != null && d.Contains(b.transform.position)) inDistrict.Add(b);
        }

        if (d != null && inDistrict.Count == 0 && all.Count > 0)
            Debug.LogWarning($"[MinorCase] '{mc.CaseTitle}': không có Building nào trong khu '{d.DisplayName}' — chọn building ở ngoài khu.");

        List<Building> pool = inDistrict.Count > 0 ? inDistrict : all;
        return pool.Count == 0 ? null : pool[UnityEngine.Random.Range(0, pool.Count)];
    }

    private static bool IsBuildingBusy(Building b)
    {
        foreach (Case c in cases) if (c.building == b) return true;
        return false;
    }

    public static bool HasValidItems(ItemGroup g)
    {
        if (g == null) return false;
        foreach (var w in g.Items) if (w != null && w.weight > 0 && w.item != null && w.item.itemRef != null) return true;
        return false;
    }

    public static ItemInstance RollItem(ItemGroup g, string info)
    {
        if (g == null) return null;
        float total = 0f;
        foreach (var w in g.Items) if (w != null && w.weight > 0 && w.item != null && w.item.itemRef != null) total += w.weight;
        if (total <= 0f) return null;

        float r = UnityEngine.Random.Range(0f, total), cur = 0f;
        ItemInstance pick = null;
        foreach (var w in g.Items)
        {
            if (w == null || w.weight <= 0 || w.item == null || w.item.itemRef == null) continue;
            pick = w.item;
            cur += w.weight;
            if (r < cur) break;
        }
        if (pick == null) return null;

        var inst = new ItemInstance(pick) { caseInfo = info };
        if (inst.amount <= 0) inst.amount = 1;
        return inst;
    }

    /// <summary>Building gọi (host) khi người chơi Inspect. Building thuộc vụ án và chưa Inspect → xuất item liên quan cạnh building.</summary>
    public static void OnBuildingInspected(Building b, Player by)
    {
        if (!IsHost || b == null) return;
        foreach (Case c in cases)
        {
            if (c.building != b || c.inspectUsed) continue;

            c.inspectUsed = true;
            b.SetInspectable(false);

            if (c.data.subType == MinorCaseSubType.Investigation)
            {
                if (c.revealed) return;
                if (c.buildingMarker != 0) { MapMarkers.Remove(c.buildingMarker); c.buildingMarker = 0; }
                GainClue(c, by, $"{c.title}: found a clue at the {b.displayName}.");
                return;
            }

            string info = c.title.Length > 60 ? c.title.Substring(0, 60) : c.title;
            var names = new List<string>();
            for (int i = 0, n = Mathf.Max(1, c.data.buildingItemAmount); i < n; i++)
            {
                ItemInstance inst = RollItem(c.data.buildingItems, info);
                if (inst == null) break;
                if (b.DropItem(inst) != null) names.Add(inst.itemRef.itemName);
            }

            if (by != null)
                by.Rpc_Toast(names.Count > 0 ? $"{c.title}: found {string.Join(", ", names)} near the {b.displayName}." : $"{c.title}: nothing useful found.");
            return;
        }
    }

    /// <summary>Hết vụ án: building không còn Inspect / bị cướp nữa, bỏ marker building.</summary>
    private static void ReleaseBuilding(Case c)
    {
        if (c.building == null) return;
        c.building.SetInspectable(false);
        c.building.SetRobbed(false);
        if (c.buildingMarker != 0) { MapMarkers.Remove(c.buildingMarker); c.buildingMarker = 0; }
    }

    private static void UpdateVandalism(Case c)
    {
        TickBuildingCrew(c, doneWhenGone: true);

        // Những kẻ còn đứng được lao vào đập building (keepAttacking: quay lại đập mỗi khi rảnh)
        if (c.building != null && c.building.IsAlive)
        {
            foreach (Npc npc in c.npcs)
            {
                if (npc.State != NpcState.Idle || npc.CarrierId.IsValid) continue;
                if (!c.data.keepAttacking && !c.started.Add(npc)) continue;
                npc.Vandalize(c.building);
            }
        }
        CheckFinished(c);
    }

    private static void UpdateAtmRobbery(Case c)
    {
        if (!c.robbed)
        {
            TickBuildingCrew(c, doneWhenGone: true);

            if (c.npcs.Count > 0 && c.building != null && c.building.IsAlive)
                foreach (Npc npc in c.npcs)
                    if (npc.State == NpcState.Idle && !npc.CarrierId.IsValid) npc.Vandalize(c.building);

            // Hết giờ phá ATM mà băng cướp chưa bị khống chế hết → ATM bị cướp, số còn lại bỏ chạy
            if (c.npcs.Count > 0 && c.robTimer <= 0f)
            {
                c.robbed = true;
                if (c.building != null) c.building.SetRobbed(true);
                int penalty = c.data.robbedReputationPenalty;
                if (penalty > 0) ReputationSystem.Add(-penalty, "ATM robbed: " + c.title);
                Notify($"{c.title}: the {(c.building != null ? c.building.displayName : "ATM")} was robbed! The robbers are fleeing — arrest them and take them to the police station." + (penalty > 0 ? $" -{penalty} reputation." : ""));
                foreach (Npc npc in c.npcs) if (npc.State == NpcState.Idle && !npc.CarrierId.IsValid) FleeFromPlayers(npc);
            }
        }
        else
        {
            // Giống Pursuit: mất dấu = thất bại; giữ chạy trốn tới khi bị khống chế; nộp ở đồn mới tính xong
            for (int i = c.npcs.Count - 1; i >= 0; i--)
                if (!IsAlive(c.npcs[i])) { RemoveNpcMarker(c, c.npcs[i]); c.npcs.RemoveAt(i); c.lost++; }

            UpdateDestinationMarker(c);
            foreach (Npc npc in c.npcs)
                if (npc.State == NpcState.Idle && !npc.CarrierId.IsValid) FleeFromPlayers(npc);
        }
        CheckFinished(c);
    }

    /// <summary>NPC đã bị khống chế / biến mất thì ra khỏi danh sách và tính là đã xong (giống Brawl).</summary>
    private static void TickBuildingCrew(Case c, bool doneWhenGone)
    {
        for (int i = c.npcs.Count - 1; i >= 0; i--)
        {
            Npc n = c.npcs[i];
            if (!IsAlive(n)) { RemoveNpcMarker(c, n); c.npcs.RemoveAt(i); if (doneWhenGone) c.done++; continue; }
            if (n.State == NpcState.Surrender || n.State == NpcState.Down || n.CarrierId.IsValid) { RemoveNpcMarker(c, n); c.npcs.RemoveAt(i); c.done++; }
        }
    }

    /// <summary>`items` = NetworkId của các ItemObject hàng cấm đã spawn (DayNightCycle2D rải).</summary>
    public static void StartContraband(MinorCaseData mc, List<NetworkId> items)
    {
        if (!IsHost || mc == null) return;
        if (items == null || items.Count == 0) { Debug.LogWarning($"[MinorCase] '{mc.CaseTitle}' (Contraband): không có món hàng cấm nào được spawn."); return; }

        Case c = NewCase(mc);
        c.items.AddRange(items);
        c.total = c.items.Count;
        AddItemMarkers(c);
        if (mc.spawnGuards) SpawnGuards(c);
        Begin(c, $"New case: {c.title}. Find and confiscate {c.total} piece(s) of contraband.");
    }

    /// <summary>Contraband: spawn NPC đứng canh quanh các món hàng (NpcData override hoặc random theo weight).</summary>
    private static void SpawnGuards(Case c)
    {
        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner == null) { Debug.LogWarning("[MinorCase] Contraband có NPC canh nhưng scene thiếu NpcSpawner."); return; }

        NetworkRunner runner = GameManager.Instance.Runner;
        var points = new List<Vector2>();
        foreach (NetworkId id in c.items)
            if (runner.TryFindObject(id, out NetworkObject no)) points.Add(no.transform.position);
        if (points.Count == 0) return;

        for (int i = 0, n = c.data.ScaledGuards(); i < n; i++)
        {
            Vector2 at = points[UnityEngine.Random.Range(0, points.Count)];
            Npc guard = spawner.SpawnWanted(c.data.guardNpcData, -1, PlainPackage, at);
            if (guard == null) continue;
            guard.Hold(guard.transform.position);
            c.guards.Add(guard);
        }
    }

    /// <summary>Hết vụ án: NPC canh thôi đứng canh (và trở về dân thường nếu còn đứng được).</summary>
    private static void ReleaseGuards(Case c)
    {
        foreach (Npc g in c.guards)
        {
            if (!IsAlive(g)) continue;
            g.Release();
            if (g.State == NpcState.Idle && !g.CarrierId.IsValid) g.ClearCriminal();
        }
        c.guards.Clear();
    }

    // ── Obtain (NPC xin item) ───────────────────────────────────────────

    /// <summary>Host (Npc gọi): tạo vụ "đưa item cho NPC". Marker bám theo NPC để người chơi biết đường tới. false nếu không tạo được.</summary>
    public static bool StartObtain(Npc npc, NpcItemRequest req)
    {
        if (!IsHost || npc == null || req == null || req.item == null) return false;
        if (TryGetObtain(npc, out Item _, out int _)) return false;

        var mc = new MinorCaseData
        {
            subType = MinorCaseSubType.Obtain,
            caseName = $"Help {npc.DisplayName}",
            mapMarker = MapMarkerMode.Entity,
            timeLimitHours = req.timeLimitHours,
            rewardReputation = req.rewardReputation,
            failReputationPenalty = req.failReputationPenalty
        };

        Case c = NewCase(mc);
        c.npcs.Add(npc);
        c.total = 1;
        c.requestItem = req.item;
        c.requestAmount = Mathf.Max(1, req.amount);

        int marker = MapMarkers.AddEntity(npc.Object, MapMarkerStyle.Objective);   // mũi tên / chấm chỉ về NPC trên minimap
        if (marker != 0) c.npcMarkers[npc] = marker;

        Begin(c, $"New case: {c.title}. {npc.DisplayName} needs {c.requestAmount}x {req.item.itemName} — bring it to them.");
        return true;
    }

    /// <summary>NPC này đang có vụ Obtain chưa xong? Trả về item + số lượng cần đưa.</summary>
    public static bool TryGetObtain(Npc npc, out Item item, out int amount)
    {
        foreach (Case c in cases)
            if (c.data.subType == MinorCaseSubType.Obtain && c.npcs.Contains(npc)) { item = c.requestItem; amount = c.requestAmount; return true; }
        item = null; amount = 0;
        return false;
    }

    /// <summary>Host (Npc gọi sau khi đã lấy item của người chơi): hoàn thành vụ → nhận uy tín.</summary>
    public static void CompleteObtain(Npc npc)
    {
        if (!IsHost) return;
        for (int i = cases.Count - 1; i >= 0; i--)
        {
            Case c = cases[i];
            if (c.data.subType != MinorCaseSubType.Obtain || !c.npcs.Remove(npc)) continue;
            RemoveNpcMarker(c, npc);
            c.done++;
            CheckFinished(c);
            return;
        }
    }

    private static void UpdateObtain(Case c)
    {
        // NPC biến mất (chết / bị xoá) = không còn ai để đưa
        for (int i = c.npcs.Count - 1; i >= 0; i--)
            if (!IsAlive(c.npcs[i])) { RemoveNpcMarker(c, c.npcs[i]); c.npcs.RemoveAt(i); c.lost++; }
        CheckFinished(c);
    }

    private static Case NewCase(MinorCaseData mc)
    {
        return new Case
        {
            data = mc,
            title = TitleWithDistrict(mc),
            hoursLeft = mc.timeLimitHours > 0f ? mc.timeLimitHours : -1f
        };
    }

    private static void Begin(Case c, string defaultAnnouncement)
    {
        EnsureSubscribed();
        cases.Add(c);

        string text = string.IsNullOrWhiteSpace(c.data.announcement) ? defaultAnnouncement : c.data.announcement;
        if (c.hoursLeft > 0f) text += $" Time limit: {c.hoursLeft:0.#} hours.";
        Notify(text);
    }

    // ── Sự kiện từ ngoài ────────────────────────────────────────────────

    private static void EnsureSubscribed()
    {
        if (subscribed) return;
        subscribed = true;
        Npc.Arrested += OnArrested;
    }

    private static void OnArrested(Npc npc, Player by)
    {
        if (!IsHost || npc == null) return;
        for (int i = cases.Count - 1; i >= 0; i--)
        {
            Case c = cases[i];
            bool pursuitLike = c.data.subType == MinorCaseSubType.Pursuit
                            || (c.data.subType == MinorCaseSubType.AtmRobbery && c.robbed)
                            || (c.data.subType == MinorCaseSubType.Investigation && c.revealed);
            if (!pursuitLike) continue;
            if (!c.npcs.Remove(npc)) continue;

            RemoveNpcMarker(c, npc);
            c.done++;
            if (by != null && c.npcs.Count > 0)
                by.Rpc_Toast($"{c.title}: {c.done}/{c.total} suspects arrested.");
            CheckFinished(c);
            return;
        }
    }

    /// <summary>PlayerInventory gọi (host) ngay khi một người chơi nhặt một item. Nếu là hàng cấm của vụ án thì tính là đã tịch thu.</summary>
    public static void OnItemCollected(NetworkId itemObject, Player by)
    {
        if (!IsHost) return;
        for (int i = cases.Count - 1; i >= 0; i--)
        {
            Case c = cases[i];
            if (c.data.subType == MinorCaseSubType.Investigation)
            {
                if (c.revealed || !c.items.Remove(itemObject)) continue;
                RemoveItemMarker(c, itemObject);
                GainClue(c, by, $"{c.title}: clue found.");
                return;
            }
            if (c.data.subType != MinorCaseSubType.Contraband) continue;
            if (!c.items.Remove(itemObject)) continue;

            RemoveItemMarker(c, itemObject);
            c.done++;
            if (by != null && c.items.Count > 0)
                by.Rpc_Toast($"{c.title}: contraband confiscated {c.done}/{c.total}.");
            CheckFinished(c);
            return;
        }
    }

    // ── Vòng lặp (host) ─────────────────────────────────────────────────

    /// <summary>DayNightCycle2D gọi mỗi frame. Đếm giờ trong game; mỗi giây kiểm tra tiến độ / điều khiển hành vi NPC.</summary>
    public static void Tick(float dt)
    {
        if (!IsHost) return;
        PushHud(dt);
        TickIncidents(dt);
        if (cases.Count == 0) return;

        float gameHours = dt * DayNightCycle2D.timeScale * 24f / Mathf.Max(1f, DayNightCycle2D.DayDuration);
        for (int i = cases.Count - 1; i >= 0; i--)
        {
            Case c = cases[i];
            if (c.hoursLeft >= 0f)
            {
                c.hoursLeft -= gameHours;
                if (c.hoursLeft <= 0f) { Fail(c); continue; }
            }
            if (c.data.subType == MinorCaseSubType.AtmRobbery && !c.robbed && c.robTimer > 0f) c.robTimer -= dt;
        }

        checkTimer -= dt;
        if (checkTimer > 0f) return;
        checkTimer = CheckInterval;

        for (int i = cases.Count - 1; i >= 0; i--)
        {
            Case c = cases[i];
            switch (c.data.subType)
            {
                case MinorCaseSubType.Pursuit:    UpdatePursuit(c); break;
                case MinorCaseSubType.Brawl:      UpdateBrawl(c); break;
                case MinorCaseSubType.Contraband: UpdateContraband(c); break;
                case MinorCaseSubType.Obtain:     UpdateObtain(c); break;
                case MinorCaseSubType.Vandalism:  UpdateVandalism(c); break;
                case MinorCaseSubType.AtmRobbery: UpdateAtmRobbery(c); break;
                case MinorCaseSubType.Investigation: UpdateInvestigation(c); break;
            }
        }
    }

    private static void UpdatePursuit(Case c)
    {
        // NPC biến mất mà không qua Arrested (admin xoá, trốn thoát...) = mất dấu nghi phạm
        for (int i = c.npcs.Count - 1; i >= 0; i--)
            if (!IsAlive(c.npcs[i])) { RemoveNpcMarker(c, c.npcs[i]); c.npcs.RemoveAt(i); c.lost++; }

        UpdateDestinationMarker(c);

        if (c.data.keepRunning)
        {
            foreach (Npc npc in c.npcs)
                if (npc.State == NpcState.Idle && !npc.CarrierId.IsValid) FleeFromPlayers(npc);
        }

        CheckFinished(c);
    }

    private static void UpdateBrawl(Case c)
    {
        // NPC đã bị khống chế / biến mất thì ra khỏi danh sách
        for (int i = c.npcs.Count - 1; i >= 0; i--)
        {
            Npc n = c.npcs[i];
            if (!IsAlive(n)) { RemoveNpcMarker(c, n); c.npcs.RemoveAt(i); c.done++; continue; }
            if (n.State == NpcState.Surrender || n.State == NpcState.Down || n.CarrierId.IsValid) { RemoveNpcMarker(c, n); c.npcs.RemoveAt(i); c.done++; }
        }

        // Những người còn đứng được (chưa bị khống chế) lao vào đánh người gần nhất trong nhóm
        foreach (Npc npc in c.npcs)
        {
            if (npc.State != NpcState.Idle) continue;
            Npc target = NearestOther(npc, c.npcs);
            if (target != null) npc.StartBrawl(target);
        }

        CheckFinished(c);
    }

    private static void UpdateContraband(Case c)
    {
        // Hàng cấm biến mất mà không qua OnItemCollected (hết lifeTime, admin xoá...) = thất lạc
        NetworkRunner runner = GameManager.Instance.Runner;
        for (int i = c.items.Count - 1; i >= 0; i--)
            if (!runner.TryFindObject(c.items[i], out NetworkObject _)) { RemoveItemMarker(c, c.items[i]); c.items.RemoveAt(i); c.lost++; }

        CheckFinished(c);
    }

    // ── Sự cố dân thường: bị tấn công khi đội ở xa / bị phát hiện nằm gục ──
    // Npc trừ uy tín ĐÚNG MỘT LẦN rồi báo vào đây: hiện marker trên map + một dòng nhiệm vụ trên HUD tới khi xử lý xong.
    // Không dùng MinorCaseData: đây là sự cố phát sinh, không phải vụ án trong DailyTask.

    private class Incident
    {
        public Npc npc;
        public bool injured;      // true: đã gục, cần đưa tới trạm y tế
        public float hoursLeft;   // giờ game còn lại (chỉ khi chưa gục); < 0 = không hết hạn
        public int marker;
    }

    private static readonly List<Incident> incidents = new List<Incident>();

    public static bool HasIncident(Npc npc) => FindIncident(npc) != null;

    private static Incident FindIncident(Npc npc)
    {
        foreach (Incident i in incidents) if (i.npc == npc) return i;
        return null;
    }

    /// <summary>Host (Npc): báo sự cố cho `npc` (chỉ gọi khi vừa trừ uy tín). `message` hiện cho cả đội. Đã có sự cố của NPC này thì bỏ qua.</summary>
    public static void ReportIncident(Npc npc, bool injured, string message)
    {
        if (!IsHost || !IsAlive(npc) || HasIncident(npc)) return;

        var inc = new Incident
        {
            npc = npc,
            injured = injured,
            hoursLeft = injured ? -1f : Mathf.Max(0.1f, ReputationSystem.Config.attackedIncidentHours),
            marker = MapMarkers.AddEntity(npc.Object, injured ? MapMarkerStyle.Danger : MapMarkerStyle.Objective)
        };
        incidents.Add(inc);
        if (!string.IsNullOrEmpty(message)) Notify(message);
    }

    /// <summary>Host (Npc): NPC có sự cố vừa gục → nhiệm vụ chuyển thành "đưa tới trạm y tế" (không hết hạn).</summary>
    public static void MarkInjured(Npc npc)
    {
        Incident inc = FindIncident(npc);
        if (inc == null || inc.injured) return;
        inc.injured = true;
        inc.hoursLeft = -1f;
        if (inc.marker != 0) MapMarkers.Remove(inc.marker);
        inc.marker = MapMarkers.AddEntity(npc.Object, MapMarkerStyle.Danger);
    }

    private static void ResolveIncident(Incident inc)
    {
        incidents.Remove(inc);
        if (inc.marker != 0) { MapMarkers.Remove(inc.marker); inc.marker = 0; }
    }

    private static void TickIncidents(float dt)
    {
        if (incidents.Count == 0) return;

        var cfg = ReputationSystem.Config;
        float gameHours = dt * DayNightCycle2D.timeScale * 24f / Mathf.Max(1f, DayNightCycle2D.DayDuration);

        for (int i = incidents.Count - 1; i >= 0; i--)
        {
            Incident inc = incidents[i];
            if (!IsAlive(inc.npc)) { ResolveIncident(inc); continue; }   // đã despawn / không còn

            if (inc.npc.State == NpcState.Down) { if (!inc.injured) MarkInjured(inc.npc); continue; }

            // Đã gục rồi giờ đứng dậy (được cứu / hồi phục) → xong
            if (inc.injured) { ResolveIncident(inc); continue; }

            // Chưa gục: có người chơi tới tận nơi, hoặc quá hạn → xong
            if (inc.npc.HasPlayerNear(cfg.policeSafeRadius)) { ResolveIncident(inc); continue; }
            if (inc.hoursLeft >= 0f)
            {
                inc.hoursLeft -= gameHours;
                if (inc.hoursLeft <= 0f) ResolveIncident(inc);
            }
        }
    }

    // ── HUD (MinorCaseHUD) ──────────────────────────────────────────────

    private static string _lastHud;
    private static float _hudResend;
    private const float HudResendInterval = 5f;   // gửi lại định kỳ để người vào muộn cũng có dữ liệu
    private const int HudMaxEntries = 6;

    /// <summary>Host: gửi tiến độ các vụ án tới mọi máy khi có thay đổi (hoặc định kỳ).</summary>
    private static void PushHud(float dt)
    {
        string payload = BuildHudPayload();
        _hudResend -= dt;
        if (payload == _lastHud && _hudResend > 0f) return;

        _lastHud = payload;
        _hudResend = HudResendInterval;
        if (GameManager.Instance != null) GameManager.Instance.SyncCaseHud(payload);
    }

    /// <summary>Số nhận dạng subType gửi xuống MinorCaseHUD (thêm CUỐI, khớp MinorCaseHUD).</summary>
    private static int HudType(MinorCaseSubType t)
    {
        switch (t)
        {
            case MinorCaseSubType.Contraband: return 1;
            case MinorCaseSubType.Brawl:      return 2;
            case MinorCaseSubType.Obtain:     return 3;
            case MinorCaseSubType.Vandalism:  return 4;
            case MinorCaseSubType.AtmRobbery: return 5;
            case MinorCaseSubType.Investigation: return 8;   // giai đoạn tìm đầu mối; sau khi lộ nghi phạm dùng type 0 (Pursuit)
            default:                          return 0;
        }
    }

    /// <summary>Mỗi vụ một dòng: subType \t done \t total \t phút-game-còn-lại (-1 = không giới hạn) \t tiêu đề.</summary>
    private static string BuildHudPayload()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < cases.Count && i < HudMaxEntries; i++)
        {
            Case c = cases[i];
            int type = c.data.subType == MinorCaseSubType.Investigation && c.revealed ? 0 : HudType(c.data.subType);
            int minutes = c.hoursLeft < 0f ? -1 : Mathf.CeilToInt(c.hoursLeft * 60f);
            string title = c.title.Replace('\t', ' ').Replace('\n', ' ');
            if (title.Length > 30) title = title.Substring(0, 30);   // giữ payload RPC nhỏ

            if (sb.Length > 0) sb.Append('\n');
            sb.Append(type).Append('\t').Append(c.done).Append('\t').Append(c.total).Append('\t').Append(minutes).Append('\t').Append(title);
        }

        // Sự cố dân thường: gộp mỗi loại một dòng (type 6 = đã gục cần cứu, 7 = đang bị tấn công cần tới xem)
        int injured = 0, attacked = 0;
        foreach (Incident inc in incidents) { if (inc.injured) injured++; else attacked++; }
        if (injured > 0)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(6).Append("\t0\t").Append(injured).Append("\t-1\tInjured citizens");
        }
        if (attacked > 0)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(7).Append("\t0\t").Append(attacked).Append("\t-1\tCitizens attacked");
        }
        return sb.ToString();
    }

    // ── Kết thúc ────────────────────────────────────────────────────────

    private static void CheckFinished(Case c)
    {
        if (!cases.Contains(c)) return;

        int remaining = c.data.subType == MinorCaseSubType.Contraband ? c.items.Count
                      : (c.data.subType == MinorCaseSubType.Investigation && !c.revealed) ? 1   // còn đang tìm đầu mối
                      : c.npcs.Count;
        if (remaining > 0) return;

        if (c.lost > 0) Fail(c); else Succeed(c);
    }

    private static void Succeed(Case c)
    {
        cases.Remove(c);
        RemoveAllMarkers(c);
        ReleaseGuards(c);
        ReleaseBuilding(c);
        int rep = c.data.rewardReputation;
        if (rep != 0) ReputationSystem.Add(rep, "Case solved: " + c.title);
        Notify(rep != 0 ? $"Case solved: {c.title}. +{rep} reputation." : $"Case solved: {c.title}.");
    }

    private static void Fail(Case c)
    {
        cases.Remove(c);
        RemoveAllMarkers(c);
        ReleaseGuards(c);
        ReleaseBuilding(c);
        CleanUp(c);

        int penalty = c.data.failReputationPenalty;
        if (penalty > 0) ReputationSystem.Add(-penalty, "Case unsolved: " + c.title);
        Notify(penalty > 0 ? $"Case unsolved: {c.title}. -{penalty} reputation." : $"Case unsolved: {c.title}.");
    }

    /// <summary>Hết giờ / thất bại: những gì còn lại của vụ án biến mất hoặc trở lại bình thường.</summary>
    private static void CleanUp(Case c)
    {
        NetworkRunner runner = GameManager.Instance.Runner;

        switch (c.data.subType)
        {
            case MinorCaseSubType.Pursuit:
                // Nghi phạm còn lại trốn thoát
                foreach (Npc n in c.npcs)
                    if (IsAlive(n)) runner.Despawn(n.Object);
                break;

            case MinorCaseSubType.Investigation:
                // Chưa lộ: đầu mối còn trên đất biến mất. Đã lộ: nghi phạm còn lại trốn thoát
                foreach (NetworkId id in c.items)
                    if (runner.TryFindObject(id, out NetworkObject no)) runner.Despawn(no);
                foreach (Npc n in c.npcs)
                    if (IsAlive(n)) runner.Despawn(n.Object);
                break;

            case MinorCaseSubType.Contraband:
                // Hàng chưa tịch thu bị tẩu tán
                foreach (NetworkId id in c.items)
                    if (runner.TryFindObject(id, out NetworkObject no)) runner.Despawn(no);
                break;

            case MinorCaseSubType.Brawl:
            case MinorCaseSubType.Vandalism:
                // Nhóm giải tán: không còn là tội phạm
                foreach (Npc n in c.npcs)
                    if (IsAlive(n)) n.ClearCriminal();
                break;

            case MinorCaseSubType.AtmRobbery:
                // Đã cướp xong: số còn lại trốn thoát cùng tiền. Chưa cướp: băng nhóm bỏ đi
                foreach (Npc n in c.npcs)
                {
                    if (!IsAlive(n)) continue;
                    if (c.robbed) runner.Despawn(n.Object); else n.ClearCriminal();
                }
                break;
        }
        c.npcs.Clear();
        c.items.Clear();
        c.witnesses.Clear();
    }

    // ── Khu (District) ──────────────────────────────────────────────────

    /// <summary>"Brawl (Mall)" khi vụ án gắn với một khu, ngược lại chỉ tên vụ án.</summary>
    private static string TitleWithDistrict(MinorCaseData mc)
    {
        if (mc.district == DistrictType.Any) return mc.CaseTitle;
        District d = District.Find(mc.district);
        return $"{mc.CaseTitle} ({(d != null ? d.DisplayName : mc.district.ToString())})";
    }

    /// <summary>
    /// Chỉ số zone trong NpcSpawner.zones để spawn NPC. District = Any → mc.npcZone nhập tay.
    /// Chọn khu → một NPC zone ngẫu nhiên của khu (phải nằm trong NpcSpawner.zones); không tìm được thì -1 (spawner tự random).
    /// </summary>
    private static int ResolveNpcZone(NpcSpawner spawner, MinorCaseData mc)
    {
        if (mc.district == DistrictType.Any) return mc.npcZone;

        District d = District.Find(mc.district);
        if (d == null) { Debug.LogWarning($"[MinorCase] '{mc.CaseTitle}': không có District '{mc.district}' trong scene — NPC spawn ở zone ngẫu nhiên."); return -1; }

        BoxCollider2D z = d.RandomNpcZone();
        if (z == null) { Debug.LogWarning($"[MinorCase] District '{d.DisplayName}' chưa có NPC Zone nào — NPC spawn ở zone ngẫu nhiên."); return -1; }

        int index = spawner.zones.IndexOf(z);
        if (index < 0) { Debug.LogWarning($"[MinorCase] NPC Zone '{z.name}' của khu '{d.DisplayName}' chưa nằm trong NpcSpawner.zones — NPC spawn ở zone ngẫu nhiên."); return -1; }
        return index;
    }

    // ── Minimap (MapMarkers) ────────────────────────────────────────────

    /// <summary>Pursuit / Brawl: đánh dấu các NPC của vụ án theo mapMarker (Entity = từng NPC, Location = một điểm ở trung tâm).</summary>
    private static void AddNpcMarkers(Case c, MapMarkerStyle style)
    {
        switch (c.data.mapMarker)
        {
            case MapMarkerMode.Entity:
                foreach (Npc n in c.npcs)
                {
                    int id = MapMarkers.AddEntity(n.Object, style);
                    if (id != 0) c.npcMarkers[n] = id;
                }
                break;

            case MapMarkerMode.Location:
                Vector2 sum = Vector2.zero;
                foreach (Npc n in c.npcs) sum += (Vector2)n.transform.position;
                c.areaMarker = MapMarkers.AddLocation(sum / Mathf.Max(1, c.npcs.Count), style);
                break;
        }
    }

    /// <summary>Contraband: đánh dấu các món hàng cấm theo mapMarker.</summary>
    private static void AddItemMarkers(Case c)
    {
        NetworkRunner runner = GameManager.Instance.Runner;

        switch (c.data.mapMarker)
        {
            case MapMarkerMode.Entity:
                foreach (NetworkId itemId in c.items)
                {
                    if (!runner.TryFindObject(itemId, out NetworkObject no)) continue;
                    int id = MapMarkers.AddEntity(no, MapMarkerStyle.Item);
                    if (id != 0) c.itemMarkers[itemId] = id;
                }
                break;

            case MapMarkerMode.Location:
                Vector2 sum = Vector2.zero;
                int count = 0;
                foreach (NetworkId itemId in c.items)
                {
                    if (!runner.TryFindObject(itemId, out NetworkObject no)) continue;
                    sum += (Vector2)no.transform.position;
                    count++;
                }
                if (count > 0) c.areaMarker = MapMarkers.AddLocation(sum / count, MapMarkerStyle.Item);
                break;
        }
    }

    /// <summary>Pursuit: có nghi phạm đang bị giữ / bị mang → hiện "nơi cần đến" ở đồn cảnh sát; hết thì bỏ.</summary>
    private static void UpdateDestinationMarker(Case c)
    {
        if (c.data.mapMarker == MapMarkerMode.None) return;

        bool anyHeld = false;
        foreach (Npc n in c.npcs)
            if (n.State == NpcState.Surrender || n.CarrierId.IsValid) { anyHeld = true; break; }

        if (anyHeld && c.destMarker == 0)
        {
            DropOffZone station = DropOffZone.FindByType(DropOffZone.ZoneType.PoliceStation);
            if (station != null) c.destMarker = MapMarkers.AddLocation(station.transform.position, MapMarkerStyle.Destination);
        }
        else if (!anyHeld && c.destMarker != 0)
        {
            MapMarkers.Remove(c.destMarker);
            c.destMarker = 0;
        }
    }

    private static void RemoveNpcMarker(Case c, Npc npc)
    {
        if (npc != null && c.npcMarkers.TryGetValue(npc, out int id))
        {
            MapMarkers.Remove(id);
            c.npcMarkers.Remove(npc);
        }
    }

    private static void RemoveItemMarker(Case c, NetworkId item)
    {
        if (c.itemMarkers.TryGetValue(item, out int id))
        {
            MapMarkers.Remove(id);
            c.itemMarkers.Remove(item);
        }
    }

    private static void RemoveAllMarkers(Case c)
    {
        foreach (int id in c.npcMarkers.Values) MapMarkers.Remove(id);
        foreach (int id in c.itemMarkers.Values) MapMarkers.Remove(id);
        if (c.areaMarker != 0) MapMarkers.Remove(c.areaMarker);
        if (c.destMarker != 0) MapMarkers.Remove(c.destMarker);
        c.npcMarkers.Clear();
        c.itemMarkers.Clear();
        c.areaMarker = c.destMarker = 0;
    }

    // ── Tiện ích ────────────────────────────────────────────────────────

    private static bool IsAlive(Npc n) => n != null && n.Object != null && n.Object.IsValid;

    private static void Notify(string text)
    {
        if (GameManager.Instance != null) GameManager.Instance.NotifyAll(text);
    }

    private static Npc NearestOther(Npc self, List<Npc> group)
    {
        Npc best = null;
        float bestSqr = float.MaxValue;
        foreach (Npc other in group)
        {
            if (other == null || other == self || !IsAlive(other)) continue;
            if (other.State == NpcState.Surrender || other.State == NpcState.Down || other.CarrierId.IsValid) continue;
            float d = ((Vector2)other.transform.position - (Vector2)self.transform.position).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = other; }
        }
        return best;
    }

    /// <summary>Cho NPC bỏ chạy khỏi người chơi còn đứng được gần nhất (không có người chơi thì chạy khỏi chính vị trí của mình).</summary>
    private static void FleeFromPlayers(Npc npc)
    {
        if (!IsAlive(npc)) return;
        Vector2 from = npc.transform.position;
        float bestSqr = float.MaxValue;

        if (Game.g_players != null)
        {
            foreach (Transform t in Game.g_players.transform)
            {
                Player p = t.GetComponent<Player>();
                if (p == null || p.fallen) continue;
                float d = ((Vector2)p.transform.position - (Vector2)npc.transform.position).sqrMagnitude;
                if (d < bestSqr) { bestSqr = d; from = p.transform.position; }
            }
        }
        npc.Flee(from);
    }
}
