using Fusion;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Chạy vụ án lớn theo kịch bản <see cref="MajorCaseData"/>. Chỉ host làm việc. CHỈ MỘT vụ chạy cùng lúc.
///
/// Vòng đời (KHÔNG theo DailyTask): khi game bắt đầu và NpcSpawner đã sinh xong NPC → tự random một kịch bản trong Game.majorCases
/// (Resources/Add/MajorCase). Giải xong = THẮNG: GameManager mở màn thắng + vote "tiếp tục" (vụ án lớn mới random) hay "thôi".
/// Vụ án TỒN TẠI MÃI cho tới khi được giải: không có giờ giới hạn, không "thất bại". Trùm / nghi phạm biến mất thì được spawn lại.
/// Thời gian trôi (LoopCount tăng) làm vụ khó dần: thêm tay sai, đầu mối khó khai hơn; vụ mới chỉ được chọn khi LoopCount >= minLoop.
/// Thua ván không do vụ án mà do uy tín cực thấp (ReputationSystem) hoặc cả đội gục (GameManager).
///
/// Người chơi TỰ điều tra, không có gợi ý chỉ đường. HUD (MajorCaseHUD) chỉ liệt kê những gì ĐÃ BIẾT:
///   • Địa điểm (zone): điểm xuất phát + địa điểm được đầu mối chỉ ra. Có marker trên minimap, hết việc thì đánh dấu cleared.
///   • Đầu mối / nghi phạm: lộ ra khi node khác "reveals" chúng, hoặc khi người chơi tự tìm ra và nói chuyện với NPC.
///   • Bằng chứng đã có.
///
/// Hai chế độ:
///   Known   — biết trùm (tên hiện trên HUD). Trùm là dân thường cho tới khi các node con (requires) xong → trùm lộ tội, đứng yên với tay sai. Bắt sớm = bắt nhầm người.
///   Unknown — không biết trùm. Trùm + các Suspect đều là tội phạm từ đầu, lẫn vào dân. Lần theo đầu mối rồi thử bắt: trúng trùm là xong,
///             không thì bắt tiếp những người còn lại (hoặc bắt HẾT nếu mustArrestAllSuspects).
///
/// Informant: node có "requires" thì khoá tới khi đủ node con xong; khi mở, khai bằng hỏi khéo / nhờ vả / đe doạ / dọa tống ngục (Npc gọi HandleInterrogation).
/// Trạng thái nằm trong bộ nhớ host — host migration giữa chừng sẽ mất vụ án đang dở (giống MinorCaseSystem).
/// </summary>
public struct MajorCaseAiNodeInfo
{
    public MajorCaseData CaseData;
    public MajorCaseData.Node Node;
    public string RunId;
    public bool IsLocked;
    public bool IsDone;
    public string VerifiedLeadSummary;

    public string AiProfileId => Node != null ? Node.AiProfileId : "";
    public bool UsesAi => Node != null && Node.UsesAi;
    public bool CompletesByAiFacts => Node != null && Node.CompletesByAiFacts;
}

public struct MajorCaseEvidenceInfo
{
    public string NodeId;
    public string Label;
    public string From;
    public bool IsWorldObject;
}

public static class MajorCaseSystem
{
    public static event System.Action<MajorCaseData, string> CaseStarted;
    public static event System.Action<string, string, bool> NodeCompleted;
    public static event System.Action CaseEnded;

    private enum NodeStatus { Locked, Active, Done }

    private class NodeState
    {
        public MajorCaseData.Node def;
        public NodeStatus status;
        public bool known;              // đã hiện trên HUD
        public bool talked;             // người chơi đã nói chuyện (Informant)
        public bool arrested;           // Boss / Suspect đã bị bắt
        public Npc npc;
        public Building building;
        public NetworkId item;
        public int zone = -1;
        public string zoneName = "";
        public string revealedQuote = "";
    }

    private class Run
    {
        public string runId;
        public MajorCaseData data;
        public string title;
        public bool exposed;            // Known: trùm đã lộ tội
        public bool bossArrested;
        public NodeState boss;
        public readonly Dictionary<string, NodeState> byId = new Dictionary<string, NodeState>();
        public readonly List<NodeState> nodes = new List<NodeState>();
        public readonly List<Npc> minions = new List<Npc>();
        public readonly List<string> knownZones = new List<string>();
        public readonly Dictionary<string, int> zoneMarkers = new Dictionary<string, int>();
        public readonly List<string> evidence = new List<string>();
        public readonly List<string> evidenceNodeIds = new List<string>();
        public readonly List<string> evidenceFrom = new List<string>();   // nguồn của từng bằng chứng (tên NPC / vật thể), song song với evidence
        public readonly List<int> evidenceKind = new List<int>();         // 0 = lời khai (NPC), 1 = vật thể
        public bool crewSpawned;        // tay sai của trùm đã được spawn (chỉ một lần)
        public int bossMarker;          // marker Entity chỉ thẳng vào trùm (Known, sau khi lộ tội)
    }

    private static Run run;                                                   // vụ án đang chạy (tối đa 1)
    private static MajorCaseData lastCase;       // vụ vừa chạy: vụ mới ưu tiên khác vụ này
    private static bool waitingForVote;          // đã thắng, đang chờ người chơi vote → không tự mở vụ mới
    private static bool sessionOver;            // game over / người chơi chọn thôi → không mở vụ mới
    private static bool subscribed;
    private static float checkTimer, hudTimer;
    private static string lastPayload = "";
    private const float CheckInterval = 1f;
    private const float HudResendInterval = 5f;   // gửi lại định kỳ để người vào sau cũng thấy

    public static bool IsActive => run != null;
    public static MajorCaseData Current => run != null ? run.data : null;
    public static string CurrentRunId => run != null ? run.runId : "";

    private static bool IsHost
    {
        get
        {
            var gm = GameManager.Instance;
            return gm != null && gm.Runner != null && gm.Runner.IsServer && !HostMigrationManager.IsResuming;
        }
    }

    private static bool IsAlive(Npc n) => n != null && n.Object != null && n.Object.IsValid;

    private static void Notify(string text)
    {
        if (GameManager.Instance != null) GameManager.Instance.NotifyAll(text);
    }

    // Gói tội phạm tối giản cho trùm / nghi phạm: không rải đầu mối kiểu Minor, đồng hồ là của vụ án
    private static CriminalPackage _bossPackage, _suspectPackage;
    private static CriminalPackage BossPackage => _bossPackage != null ? _bossPackage : (_bossPackage = MakePackage("Major case boss", 0.8f));
    private static CriminalPackage SuspectPackage => _suspectPackage != null ? _suspectPackage : (_suspectPackage = MakePackage("Major case suspect", 0.6f));

    private static CriminalPackage MakePackage(string name, float stubbornness)
    {
        var p = ScriptableObject.CreateInstance<CriminalPackage>();
        p.hideFlags = HideFlags.HideAndDontSave;
        p.caseName = name;
        p.timeLimitHours = 0f;   // không đồng hồ riêng: vụ án lớn tồn tại cho tới khi được giải
        p.stubbornness = stubbornness;
        return p;
    }

    /// <summary>Xoá vụ án lớn đang chạy + hàng chờ (gọi khi bắt đầu phiên mới).</summary>
    public static void Reset()
    {
        bool hadRun = run != null;
        if (run != null) ClearMarkers(run);
        run = null;
        lastCase = null;
        waitingForVote = sessionOver = false;
        checkTimer = hudTimer = 0f;
        lastPayload = "";
        if (GameManager.Instance != null && IsHost) GameManager.Instance.SyncMajorHud("");
        if (hadRun) CaseEnded?.Invoke();
    }

    // ── Bắt đầu ─────────────────────────────────────────────────────────

    /// <summary>Bắt đầu một vụ án cụ thể (dùng cho Admin / test). Đang có vụ khác chạy thì bỏ qua — chỉ một vụ lớn cùng lúc.</summary>
    public static void Start(MajorCaseData data)
    {
        if (!IsHost || data == null) return;
        EnsureSubscribed();

        if (run != null) { Debug.Log($"[MajorCase] Đang có vụ án lớn '{run.title}' — bỏ qua '{data.CaseTitle}'."); return; }
        waitingForVote = false;
        Begin(data);
    }

    /// <summary>Random một kịch bản (ưu tiên khác vụ vừa rồi) và bắt đầu. Trả về false nếu không có kịch bản nào hợp lệ.</summary>
    public static bool StartRandom()
    {
        if (!IsHost || run != null) return false;
        EnsureSubscribed();

        MajorCaseData[] all = Game.majorCases;
        if (all == null || all.Length == 0) return false;

        // Vụ khó hơn chỉ xuất hiện khi LoopCount đủ lớn (minLoop). Ưu tiên khác vụ vừa rồi; hết lựa chọn thì cho lặp lại / hạ điều kiện loop
        int loop = Mathf.Max(1, DayNightCycle2D.LoopCount);
        var pool = new List<MajorCaseData>();
        foreach (MajorCaseData d in all) if (d != null && d != lastCase && d.minLoop <= loop && d.Validate().Count == 0) pool.Add(d);
        if (pool.Count == 0)
            foreach (MajorCaseData d in all) if (d != null && d.minLoop <= loop && d.Validate().Count == 0) pool.Add(d);
        if (pool.Count == 0)   // chưa vụ nào đủ loop: lấy các vụ dễ nhất
        {
            int lowest = int.MaxValue;
            foreach (MajorCaseData d in all) if (d != null && d.Validate().Count == 0) lowest = Mathf.Min(lowest, d.minLoop);
            foreach (MajorCaseData d in all) if (d != null && d.minLoop == lowest && d.Validate().Count == 0) pool.Add(d);
        }
        if (pool.Count == 0) { Debug.LogError("[MajorCase] Không có kịch bản hợp lệ nào trong Resources/Add/MajorCase."); sessionOver = true; return false; }

        waitingForVote = false;
        MajorCaseData pick = pool[Random.Range(0, pool.Count)];
        Begin(pick);
        return run != null;
    }

    /// <summary>GameManager gọi khi vote kết quả = tiếp tục: random vụ mới. Không còn vụ nào thì báo cho người chơi.</summary>
    public static void ContinueAfterVote()
    {
        waitingForVote = false;
        if (!StartRandom()) Notify("No more major cases available.");
    }

    /// <summary>GameManager gọi khi game kết thúc (thua / vote thôi): không tự mở vụ mới nữa.</summary>
    public static void EndSession() { sessionOver = true; waitingForVote = false; }

    private static void Begin(MajorCaseData data)
    {
        List<string> errors = data.Validate();
        if (errors.Count > 0)
        {
            foreach (string e in errors) Debug.LogError($"[MajorCase] '{data.name}': {e}", data);
            Debug.LogError($"[MajorCase] '{data.name}': kịch bản có lỗi, vụ án không bắt đầu.", data);
            return;
        }

        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner == null || spawner.zones.Count == 0) { Debug.LogWarning("[MajorCase] Thiếu NpcSpawner / zone trong scene."); return; }

        bool known = data.bossMode == MajorBossMode.Known;
        var r = new Run { runId = System.Guid.NewGuid().ToString("N"), data = data, title = data.CaseTitle };

        foreach (MajorCaseData.Node def in data.nodes)
        {
            if (def == null) continue;
            var ns = new NodeState { def = def, status = NodeStatus.Locked };
            ns.known = def.startKnown || (known && def.kind == MajorNodeKind.Boss);
            r.nodes.Add(ns);
            r.byId[def.id] = ns;
            if (def.kind == MajorNodeKind.Boss) r.boss = ns;

            ResolveZone(spawner, def, out ns.zone, out ns.zoneName);
        }

        run = r;   // phải gán trước khi spawn (Maintain / marker dùng)
        lastCase = data;

        foreach (NodeState ns in r.nodes)
        {
            MajorCaseData.Node def = ns.def;
            if (!def.IsNpc) continue;

            // Tội phạm từ đầu: Suspect, và Boss ở chế độ Unknown. Boss Known là dân thường tới khi lộ tội
            bool criminal = def.kind == MajorNodeKind.Suspect || (def.kind == MajorNodeKind.Boss && !known);
            ns.npc = SpawnNodeNpc(spawner, ns, criminal);
            if (ns.npc == null) Debug.LogWarning($"[MajorCase] '{data.name}': không spawn được NPC cho node '{def.id}'.");
        }

        foreach (string z in data.startLocations) AddZone(r, z);
        foreach (NodeState ns in r.nodes) if (ns.known) AddZoneOf(r, ns);

        Notify($"New major case: {r.title}. {data.announcement}");
        Recompute(r);
        PushHud(true);
        CaseStarted?.Invoke(data, r.runId);
    }

    private static Npc SpawnNodeNpc(NpcSpawner spawner, NodeState ns, bool criminal)
    {
        MajorCaseData.Node def = ns.def;
        Npc npc;
        if (criminal)
        {
            CriminalPackage pkg = def.kind == MajorNodeKind.Boss ? BossPackage : SuspectPackage;
            npc = spawner.SpawnWanted(def.npcData, ns.zone, pkg);
        }
        else npc = spawner.SpawnCivilian(def.npcData, ns.zone);

        ApplyLoopHealth(npc, def.kind == MajorNodeKind.Boss ? run.data.bossHealthPercentPerLoop : run.data.minionHealthPercentPerLoop);
        if (npc != null && !string.IsNullOrWhiteSpace(def.npcName)) npc.SetCustomName(def.npcName.Trim());
        return npc;
    }

    // ── Cây điều kiện ───────────────────────────────────────────────────

    /// <summary>Mở mọi node đã đủ node con xong. Lặp tới khi không còn thay đổi.</summary>
    private static void Recompute(Run r)
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (NodeState ns in r.nodes)
            {
                if (ns.status != NodeStatus.Locked) continue;

                int done = 0;
                foreach (string id in ns.def.requires)
                    if (r.byId.TryGetValue(id, out NodeState child) && child.status == NodeStatus.Done) done++;
                if (done < ns.def.NeededChildren) continue;

                Activate(r, ns);
                changed = true;
            }
        }
    }

    private static void Activate(Run r, NodeState ns)
    {
        ns.status = NodeStatus.Active;

        switch (ns.def.kind)
        {
            case MajorNodeKind.Boss:
                // Known: đủ bằng chứng → lộ tội. Unknown: trùm đã là tội phạm từ đầu, requires không có tác dụng
                if (r.data.bossMode == MajorBossMode.Known) ExposeBoss(r, ns);
                break;

            case MajorNodeKind.WorldObject:
                if (!MaterializeObject(r, ns))
                    Debug.LogWarning($"[MajorCase] '{r.title}': không tạo được vật thể cho node '{ns.def.id}' — node này không thể hoàn thành.");
                break;
        }
    }

    private static void Complete(Run r, NodeState ns, Player by)
    {
        if (ns.status == NodeStatus.Done) return;
        ns.status = NodeStatus.Done;
        ns.known = true;
        if (ns.building != null) ns.building.SetInspectable(false);

        string label = ns.def.EvidenceLabel;
        r.evidence.Add(label);
        r.evidenceNodeIds.Add(ns.def.id);
        r.evidenceFrom.Add(ns.def.IsNpc && IsAlive(ns.npc) ? ns.npc.DisplayName : ns.def.Title);
        r.evidenceKind.Add(ns.def.IsNpc ? 0 : 1);
        Notify($"{r.title}: evidence obtained — {label}.");
        if (ns.def.rewardReputation != 0) ReputationSystem.Add(ns.def.rewardReputation, "Lead followed: " + ns.def.Title, by);

        // Lộ thông tin: node / địa điểm mới hiện lên HUD
        bool revealedSomething = false;
        foreach (string id in ns.def.reveals)
        {
            if (!r.byId.TryGetValue(id, out NodeState target) || target.known) continue;
            target.known = true;
            AddZoneOf(r, target);
            revealedSomething = true;
        }
        foreach (string z in ns.def.revealZones)
            if (AddZone(r, z)) revealedSomething = true;
        if (revealedSomething) Notify($"{r.title}: new leads on your case board.");

        Recompute(r);
        PushHud(true);
        NodeCompleted?.Invoke(ns.def.id, label, !ns.def.IsNpc);
    }

    // ── Trùm lộ tội (Known) ─────────────────────────────────────────────

    private static void ExposeBoss(Run r, NodeState ns)
    {
        r.exposed = true;
        MajorCaseData.Node def = ns.def;
        NpcSpawner spawner = NpcSpawner.Instance;

        if (!IsAlive(ns.npc))
        {
            // Trùm đang mất tích: Maintain sẽ spawn lại (đã đánh dấu exposed nên spawn dưới dạng tội phạm) và chỉ điểm tại đó
            Debug.LogWarning($"[MajorCase] '{r.title}': chưa có NPC trùm lúc lộ tội — sẽ spawn lại.");
            Notify($"{r.title}: enough evidence! The ringleader is out there — find them.");
            return;
        }

        Npc boss = ns.npc;
        boss.BecomeCriminal(BossPackage);
        Vector2 pos = boss.transform.position;
        boss.Hold(pos);   // trùm ở yên cùng đàn em

        int count = SpawnCrew(r, spawner, def, boss, pos);

        // Đủ bằng chứng: chỉ điểm thẳng vào trùm (marker bám theo NPC + địa điểm hiện lên bảng vụ án)
        AddZoneOf(r, ns);
        if (r.bossMarker != 0) MapMarkers.Remove(r.bossMarker);
        r.bossMarker = MapMarkers.AddEntity(boss.Object, MapMarkerStyle.Suspect);

        string text = string.IsNullOrWhiteSpace(def.revealAnnouncement)
            ? $"{r.title}: enough evidence! {boss.DisplayName} is guilty — arrest them and take them to the police station."
            : def.revealAnnouncement.Replace("{name}", boss.DisplayName);
        if (count > 0 && string.IsNullOrWhiteSpace(def.revealAnnouncement)) text += " Watch out for their men.";
        Notify(text);
    }

    /// <summary>Máu thêm theo LoopCount cho NPC của vụ án. Phải gọi ngay sau khi spawn (Npc.Start mới gán máu tối đa).</summary>
    private static void ApplyLoopHealth(Npc npc, float percentPerLoop)
    {
        if (npc == null) return;
        npc.HealthScale = 1f + Mathf.Max(0f, percentPerLoop) * Mathf.Max(0, DayNightCycle2D.LoopCount - 1);
    }

    /// <summary>Spawn tay sai quanh trùm (một lần). Độ khó theo thời gian: LoopCount càng cao thì càng đông.</summary>
    private static int SpawnCrew(Run r, NpcSpawner spawner, MajorCaseData.Node def, Npc boss, Vector2 pos)
    {
        if (r.crewSpawned) return 0;
        r.crewSpawned = true;

        int count = 0;
        int players = def.scaleMinionsWithPlayers ? MinorCaseData.PlayerCount() : 1;
        MajorCaseData.MinionEntry first = null;
        foreach (MajorCaseData.MinionEntry m in def.minions)
        {
            if (m == null) continue;
            if (first == null) first = m;
            count += SpawnMinions(r, spawner, boss, m.npcData, Mathf.Max(1, m.amount) * players, pos);
        }
        int extra = Mathf.FloorToInt(Mathf.Max(0, DayNightCycle2D.LoopCount - 1) * Mathf.Max(0f, r.data.extraMinionsPerLoop));
        if (extra > 0) count += SpawnMinions(r, spawner, boss, first != null ? first.npcData : null, extra, pos);
        return count;
    }

    private static int SpawnMinions(Run r, NpcSpawner spawner, Npc boss, NpcData data, int amount, Vector2 pos)
    {
        if (spawner == null) return 0;
        int spawned = 0;
        for (int i = 0; i < amount; i++)
        {
            Npc minion = spawner.SpawnWanted(data, boss.ZoneIndex, SuspectPackage, pos);
            if (minion == null) continue;
            ApplyLoopHealth(minion, r.data.minionHealthPercentPerLoop);
            minion.Hold(pos);
            r.minions.Add(minion);
            spawned++;
        }
        return spawned;
    }

    /// <summary>Trùm / nghi phạm biến mất (despawn) khi chưa bị bắt: spawn lại dạng tội phạm. Trùm đã lộ tội thì đứng yên + chỉ điểm lại.</summary>
    private static void RespawnCriminal(Run r, NodeState ns)
    {
        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner == null) return;
        MajorCaseData.Node def = ns.def;

        CriminalPackage pkg = def.kind == MajorNodeKind.Boss ? BossPackage : SuspectPackage;
        Npc npc = spawner.SpawnWanted(def.npcData, ns.zone, pkg);
        if (npc == null) return;   // thử lại ở lượt Maintain sau
        ApplyLoopHealth(npc, def.kind == MajorNodeKind.Boss ? r.data.bossHealthPercentPerLoop : r.data.minionHealthPercentPerLoop);
        if (!string.IsNullOrWhiteSpace(def.npcName)) npc.SetCustomName(def.npcName.Trim());
        ns.npc = npc;

        if (def.kind == MajorNodeKind.Boss && r.data.bossMode == MajorBossMode.Known && r.exposed)
        {
            npc.Hold(npc.transform.position);
            SpawnCrew(r, spawner, def, npc, npc.transform.position);   // lần lộ tội trước chưa có trùm → tay sai chưa được spawn
            if (r.bossMarker != 0) MapMarkers.Remove(r.bossMarker);
            r.bossMarker = MapMarkers.AddEntity(npc.Object, MapMarkerStyle.Suspect);
            AddZoneOf(r, ns);
        }
    }

    // ── Bắt giữ / kết thúc ──────────────────────────────────────────────

    private static void OnArrested(Npc npc, Player by)
    {
        if (!IsHost || run == null || npc == null) return;
        Run r = run;

        foreach (NodeState ns in r.nodes)
        {
            if (ns.npc != npc || ns.arrested) continue;
            if (ns.def.kind != MajorNodeKind.Boss && ns.def.kind != MajorNodeKind.Suspect) continue;

            // Known: trùm chưa lộ tội thì chỉ là dân thường bị bắt nhầm (Npc tự xử lý) — không tính vào vụ án
            if (ns.def.kind == MajorNodeKind.Boss && r.data.bossMode == MajorBossMode.Known && !r.exposed) return;

            ns.arrested = true;
            ns.known = true;

            if (ns.def.kind == MajorNodeKind.Boss)
            {
                r.bossArrested = true;
                if (r.bossMarker != 0) { MapMarkers.Remove(r.bossMarker); r.bossMarker = 0; }
                if (r.data.bossMode == MajorBossMode.Unknown) Notify($"{r.title}: {npc.DisplayName} was the ringleader!");
            }
            else
            {
                int left = SuspectsLeft(r);
                if (r.data.bossMode == MajorBossMode.Unknown && !r.bossArrested)
                    Notify($"{r.title}: {npc.DisplayName} was only an accomplice. The ringleader is still out there ({left} suspect(s) left).");
                else Notify($"{r.title}: {npc.DisplayName} arrested.");
            }

            PushHud(true);
            if (IsSolved(r)) Succeed(r, by);
            return;
        }
    }

    private static int SuspectsLeft(Run r)
    {
        int n = 0;
        foreach (NodeState ns in r.nodes)
            if ((ns.def.kind == MajorNodeKind.Suspect || ns.def.kind == MajorNodeKind.Boss) && !ns.arrested) n++;
        return n;
    }

    private static bool IsSolved(Run r)
    {
        if (!r.bossArrested) return false;
        if (r.data.bossMode == MajorBossMode.Unknown && r.data.mustArrestAllSuspects) return SuspectsLeft(r) == 0;
        return true;
    }

    private static void Succeed(Run r, Player by)
    {
        Finish(r, false);

        int rep = r.data.rewardReputation + (r.boss != null ? r.boss.def.arrestReputation : 0);
        if (rep != 0) ReputationSystem.Add(rep, "Major case solved: " + r.title, by);
        Notify(rep != 0 ? $"Major case solved: {r.title}. +{rep} reputation." : $"Major case solved: {r.title}.");

        // THẮNG: GameManager mở màn thắng + vote tiếp tục / thôi
        waitingForVote = true;
        if (GameManager.Instance != null) GameManager.Instance.BeginWinVote(r.title, ColorUtility.ToHtmlStringRGB(r.data.caseColor));
        else waitingForVote = false;
    }

    /// <summary>Dọn vụ án: marker, vật thể, tay sai và nghi phạm còn lại thôi canh (không bị Hold nữa).</summary>
    private static void Finish(Run r, bool escape)
    {
        if (run == r) run = null;
        ClearMarkers(r);
        lastPayload = "";
        if (GameManager.Instance != null) GameManager.Instance.SyncMajorHud("");

        NetworkRunner runner = GameManager.Instance.Runner;
        foreach (NodeState ns in r.nodes)
        {
            if (ns.building != null) ns.building.SetInspectable(false);
            if (ns.item.IsValid && runner != null && runner.TryFindObject(ns.item, out NetworkObject no)) runner.Despawn(no);
        }

        var crew = new List<Npc>(r.minions);
        foreach (NodeState ns in r.nodes)
            if (ns.def.IsNpc && ns.def.kind != MajorNodeKind.Informant && !ns.arrested) crew.Add(ns.npc);

        foreach (Npc n in crew)
        {
            if (!IsAlive(n)) continue;
            n.Release();
            if (escape && runner != null) runner.Despawn(n.Object);
        }
        CaseEnded?.Invoke();
    }

    // ── Vòng lặp (host) ─────────────────────────────────────────────────

    public static void Tick(float dt)
    {
        if (!IsHost) return;

        if (run == null)
        {
            TryAutoStart();
            return;
        }
        Run r = run;

        checkTimer -= dt;
        if (checkTimer <= 0f)
        {
            checkTimer = CheckInterval;
            Maintain(r);
            if (run != r) return;   // Maintain có thể kết thúc vụ án
        }

        hudTimer -= dt;
        if (hudTimer <= 0f) { hudTimer = HudResendInterval; PushHud(true); }
        else PushHud(false);
    }

    /// <summary>Game vừa bắt đầu (hoặc vừa vote tiếp tục / fail không kết thúc game): khi NPC đã sinh xong thì random một vụ án lớn.</summary>
    private static void TryAutoStart()
    {
        if (waitingForVote || sessionOver) return;
        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner == null || !spawner.InitialSpawnDone) return;
        if (Game.majorCases == null || Game.majorCases.Length == 0) return;

        checkTimer -= Time.deltaTime;
        if (checkTimer > 0f) return;
        checkTimer = 2f;   // thử lại mỗi 2 giây nếu lần trước thất bại (vd. chưa có người chơi)

        if (UnityEngine.Object.FindFirstObjectByType<Player>() == null) return;   // chờ người chơi vào ván
        StartRandom();
    }

    /// <summary>Giữ cây ổn định: đầu mối bị mất thì spawn lại; trùm / nghi phạm biến mất thì tính là trốn thoát.</summary>
    private static void Maintain(Run r)
    {
        NpcSpawner spawner = NpcSpawner.Instance;

        for (int i = r.minions.Count - 1; i >= 0; i--)
            if (!IsAlive(r.minions[i])) r.minions.RemoveAt(i);

        foreach (NodeState ns in r.nodes)
        {
            MajorCaseData.Node def = ns.def;

            if (def.kind == MajorNodeKind.Boss || def.kind == MajorNodeKind.Suspect)
            {
                if (ns.arrested || IsAlive(ns.npc)) continue;

                bool bossPreExpose = def.kind == MajorNodeKind.Boss && r.data.bossMode == MajorBossMode.Known && !r.exposed;
                if (bossPreExpose)   // chưa lộ tội: thay thế để cây không kẹt
                {
                    if (spawner != null)
                    {
                        ns.npc = spawner.SpawnCivilian(def.npcData, ns.zone);
                        if (ns.npc != null && !string.IsNullOrWhiteSpace(def.npcName)) ns.npc.SetCustomName(def.npcName.Trim());
                    }
                    continue;
                }

                RespawnCriminal(r, ns);   // vụ án không thất bại: người biến mất thì xuất hiện lại
                continue;
            }

            if (def.kind == MajorNodeKind.Informant)
            {
                if (ns.status == NodeStatus.Done || IsAlive(ns.npc) || spawner == null) continue;
                ns.npc = spawner.SpawnCivilian(def.npcData, ns.zone);
                if (ns.npc != null && !string.IsNullOrWhiteSpace(def.npcName)) ns.npc.SetCustomName(def.npcName.Trim());
                continue;
            }

            // WorldObject: building bị phá sập → chọn building khác
            if (ns.status == NodeStatus.Active && def.objectType == MajorObjectType.Building && (ns.building == null || !ns.building.IsAlive))
                MaterializeObject(r, ns);
        }

        UpdateClearedMarkers(r);
    }

    // ── Vật thể (WorldObject) ───────────────────────────────────────────

    private static bool MaterializeObject(Run r, NodeState ns)
    {
        MajorCaseData.Node def = ns.def;
        NpcSpawner spawner = NpcSpawner.Instance;
        BoxCollider2D zoneBox = (spawner != null && ns.zone >= 0 && ns.zone < spawner.zones.Count) ? spawner.zones[ns.zone] : null;

        if (def.objectType == MajorObjectType.Building)
        {
            // Có Building Id: chọn đúng building mang ID đó (không xét loại / zone) — tránh nhầm khi nhiều building đặt gần nhau
            if (!string.IsNullOrWhiteSpace(def.buildingId))
            {
                string wantId = def.buildingId.Trim();
                foreach (Building b in Building.All)
                {
                    if (b == null || !b.IsAlive || IsBuildingTaken(b)) continue;
                    if (!string.Equals((b.buildingId ?? "").Trim(), wantId, System.StringComparison.OrdinalIgnoreCase)) continue;
                    if (ns.building != null) ns.building.SetInspectable(false);
                    ns.building = b;
                    b.SetInspectable(true);
                    return true;
                }
                Debug.LogWarning($"[MajorCase] '{r.title}': node '{def.id}' cần Building có Building Id '{wantId}' nhưng không tìm thấy (chưa đặt / đã bị dùng).");
                if (def.groundItem == null) return false;
            }
            else
            {
            // Ưu tiên building trong zone của node (không chỉ định zone → mọi building, chọn ngẫu nhiên).
            // Zone có chỉ định mà không có building nào bên trong → lấy building cùng loại GẦN zone nhất.
            bool hasZone = zoneBox != null && !string.IsNullOrWhiteSpace(def.zoneName);
            var inZone = new List<Building>();
            Building nearest = null;
            float nearestDist = float.MaxValue;
            foreach (Building b in Building.All)
            {
                if (b == null || !b.IsAlive || b == ns.building) continue;
                if (!def.anyBuilding && b.subType != def.buildingSubType) continue;
                if (IsBuildingTaken(b)) continue;

                if (!hasZone) { inZone.Add(b); continue; }
                Vector3 bp = new Vector3(b.transform.position.x, b.transform.position.y, zoneBox.bounds.center.z);
                if (zoneBox.bounds.Contains(bp)) { inZone.Add(b); continue; }
                float d = zoneBox.bounds.SqrDistance(bp);
                if (d < nearestDist) { nearestDist = d; nearest = b; }
            }

            Building chosen = inZone.Count > 0 ? inZone[Random.Range(0, inZone.Count)] : nearest;
            if (chosen != null)
            {
                if (ns.building != null) ns.building.SetInspectable(false);
                ns.building = chosen;
                ns.building.SetInspectable(true);
                return true;
            }

            }

            // Không có building phù hợp: nếu node có gán Ground Item thì đặt item đó trong NPC spawn zone
            if (def.groundItem == null) return false;
        }

        // GroundItem: đặt ngẫu nhiên trong NPC spawn zone của node (không dùng clue node)
        if (def.groundItem == null || spawner == null || spawner.zones.Count == 0) return false;
        if (zoneBox == null) return false;
        Vector2 pos = DayNightCycle2D.GetRandomPositionInBarrier(zoneBox, new Vector2(0.2f, 0.2f));

        string info = r.title.Length > 60 ? r.title.Substring(0, 60) : r.title;
        var inst = new ItemInstance(def.groundItem, 0, 1) { clueId = "major:" + def.id, caseInfo = info };
        NetworkObject spawned = GameManager.SpawnClueItem(inst, new Vector3(pos.x, pos.y, 0f));
        if (spawned == null) return false;
        ns.item = spawned.Id;
        return true;
    }

    private static bool IsBuildingTaken(Building b)
    {
        if (run == null) return false;
        foreach (NodeState n in run.nodes) if (n.building == b) return true;
        return false;
    }

    /// <summary>Building gọi (host) khi người chơi Inspect. Đúng building của một node đang mở → node xong.</summary>
    public static void OnBuildingInspected(Building b, Player by)
    {
        if (!IsHost || run == null || b == null) return;
        foreach (NodeState ns in run.nodes)
        {
            if (ns.building != b || ns.status != NodeStatus.Active) continue;
            if (by != null) by.Rpc_Toast($"{run.title}: found something at the {b.displayName}.");
            Complete(run, ns, by);
            return;
        }
    }

    /// <summary>PlayerInventory gọi (host) khi một người chơi nhặt item. Đúng item của node đang mở → node xong.</summary>
    public static void OnItemCollected(NetworkId itemObject, Player by)
    {
        if (!IsHost || run == null || !itemObject.IsValid) return;
        foreach (NodeState ns in run.nodes)
        {
            if (ns.status != NodeStatus.Active || !ns.item.IsValid || ns.item != itemObject) continue;
            Complete(run, ns, by);
            return;
        }
    }

    // ── Thẩm vấn Informant ──────────────────────────────────────────────

    private static NodeState FindInformant(Npc npc)
    {
        if (run == null || npc == null) return null;
        foreach (NodeState n in run.nodes)
            if (n.npc == npc && n.def.kind == MajorNodeKind.Informant) return n;
        return null;
    }

    /// <summary>Npc gọi (host) khi một người chơi bắt đầu nói chuyện: đầu mối tự lộ diện trên HUD là "đã gặp".</summary>
    public static void OnTalkStarted(Npc npc, Player p)
    {
        if (!IsHost) return;
        NodeState ns = FindInformant(npc);
        if (ns == null || (ns.talked && ns.known)) return;
        ns.talked = true;
        ns.known = true;
        AddZoneOf(run, ns);
        PushHud(true);
    }

    /// <summary>
    /// Npc gọi khi người chơi chọn: 0 = hỏi, 5 = nhờ vả (làm việc giúp), 6 = đe doạ, 7 = dọa tống ngục.
    /// Trả về true nếu NPC này là Informant của vụ án lớn (đã xử lý, `reply` là câu NPC nói); false = Npc xử lý như bình thường.
    /// </summary>
    public static bool HandleInterrogation(Npc npc, Player p, int choice, float bravery, out string reply)
    {
        reply = null;
        if (!IsHost || npc == null || p == null) return false;

        NodeState ns = FindInformant(npc);
        if (ns == null) return false;
        Run r = run;

        if (!ns.talked || !ns.known) { ns.talked = true; ns.known = true; AddZoneOf(r, ns); PushHud(true); }

        MajorCaseData.Node def = ns.def;
        if (ns.status == NodeStatus.Done) { reply = "I've already told you everything I know."; return true; }
        if (ns.status == NodeStatus.Locked)
        {
            reply = string.IsNullOrWhiteSpace(def.lockedLine) ? "I've got nothing to say to you." : def.lockedLine;
            return true;
        }

        MajorUnlockMethod method;
        switch (choice)
        {
            case 0: method = MajorUnlockMethod.Ask; break;
            case 5: method = MajorUnlockMethod.Favor; break;
            case 6: method = MajorUnlockMethod.Threaten; break;
            case 7: method = MajorUnlockMethod.JailThreat; break;
            default: return false;
        }

        if ((def.methods & method) == 0)
        {
            switch (method)
            {
                case MajorUnlockMethod.Ask:        reply = "Talking won't get you anywhere with me."; break;
                case MajorUnlockMethod.Favor:      reply = "I don't need anything from you, officer."; break;
                case MajorUnlockMethod.Threaten:   reply = "You don't scare me."; break;
                default:                           reply = "Prison? You've got no grounds for that."; break;
            }
            return true;
        }

        ReputationConfig cfg = ReputationSystem.Config;
        string success = string.IsNullOrWhiteSpace(def.revealLine) ? "Alright... I'll tell you what I know." : def.revealLine;

        switch (method)
        {
            case MajorUnlockMethod.Ask:
            {
                // Để lâu (LoopCount cao) thì đầu mối khó khai hơn
                float loopPenalty = Mathf.Max(0, DayNightCycle2D.LoopCount - 1) * Mathf.Max(0f, r.data.askChancePenaltyPerLoop);
                float chance = Mathf.Clamp(def.askChance * (1f - bravery * 0.6f) - loopPenalty, 0.05f, 1f);
                if (Random.value < chance) { reply = success; Complete(r, ns, p); }
                else reply = "I don't want any trouble. Maybe if you made it worth my while... or leaned on me a bit.";
                return true;
            }

            case MajorUnlockMethod.Favor:
            {
                if (def.favorItem == null) { reply = "I don't need anything from you, officer."; return true; }
                PlayerInventory inv = p.GetComponent<PlayerInventory>();
                int amount = Mathf.Max(1, def.favorAmount);
                if (inv != null && inv.TakeItem(def.favorItem, amount))
                {
                    reply = $"Thanks for the {def.favorItem.itemName}. " + success;
                    Complete(r, ns, p);
                }
                else reply = $"Maybe I'll remember something... bring me {amount}x {def.favorItem.itemName}.";
                return true;
            }

            default: // Threaten / JailThreat
            {
                bool jail = method == MajorUnlockMethod.JailThreat;
                int cost = Mathf.Max(0, jail ? cfg.jailThreatCost : cfg.threatCost);
                if (ReputationSystem.Value < cost) { reply = $"(You need at least {cost} reputation to do that.)"; return true; }

                ReputationSystem.Add(-cost, jail ? "Threatened a suspect with prison" : "Threatened a suspect", p);
                float chance = Mathf.Clamp01((jail ? cfg.jailThreatChance : cfg.threatChance) - bravery * cfg.pressureBraveryResist);
                if (Random.value < chance)
                {
                    reply = (jail ? "Not prison, please! " : "Alright, alright! ") + success;
                    Complete(r, ns, p);
                }
                else reply = jail ? "You've got nothing on me. Lock me up, I'm not talking!" : "I'm not telling you anything.";
                return true;
            }
        }
    }

    /// <summary>NPC này thuộc vụ án lớn đang chạy? (host)</summary>
    public static bool IsInvolved(Npc npc)
    {
        if (run == null || npc == null) return false;
        foreach (NodeState n in run.nodes) if (n.npc == npc) return true;
        return run.minions.Contains(npc);
    }

    /// <summary>Host: lấy thông tin node vụ án lớn gắn với NPC này (dùng cho cầu nối AI Chat).</summary>
    public static bool TryGetAiNode(Npc npc, out MajorCaseAiNodeInfo info)
    {
        info = default;
        if (run == null || npc == null) return false;
        foreach (NodeState n in run.nodes)
        {
            if (n.npc != npc) continue;
            info = new MajorCaseAiNodeInfo
            {
                CaseData = run.data,
                Node = n.def,
                RunId = run.runId,
                IsLocked = n.status == NodeStatus.Locked,
                IsDone = n.status == NodeStatus.Done,
                VerifiedLeadSummary = BuildVerifiedLeadSummary(run, n)
            };
            return true;
        }
        return false;
    }

    private static string BuildVerifiedLeadSummary(Run r, NodeState ns)
    {
        if (r == null || ns == null || ns.def == null) return string.Empty;

        var targets = new List<string>();
        var seen = new HashSet<string>(System.StringComparer.Ordinal);

        void AppendTarget(NodeState target)
        {
            if (target == null || target.def == null || !seen.Add(target.def.id)) return;
            string label = target.def.IsNpc && IsAlive(target.npc) ? target.npc.DisplayName : target.def.Title;
            if (!string.IsNullOrWhiteSpace(target.zoneName))
                targets.Add($"{label} at {target.zoneName}");
            else
                targets.Add(label);
        }

        if (ns.def.reveals != null)
        {
            foreach (string id in ns.def.reveals)
                if (r.byId.TryGetValue(id, out NodeState target)) AppendTarget(target);
        }

        // Also include direct parent nodes unlocked by this node (e.g. cctv, safe, or boss when reveals is empty).
        foreach (NodeState candidate in r.nodes)
        {
            if (candidate == null || candidate.def?.requires == null) continue;
            if (candidate.def.requires.Contains(ns.def.id)) AppendTarget(candidate);
        }

        if (targets.Count == 0) return string.Empty;
        return "Verified lead location(s) on the city map: " + string.Join("; ", targets) + ".";
    }

    /// <summary>Host: danh sách bằng chứng thật đã thu thập được trong vụ án lớn hiện tại.</summary>
    public static List<MajorCaseEvidenceInfo> GetCompletedEvidence()
    {
        var list = new List<MajorCaseEvidenceInfo>();
        if (run == null) return list;
        for (int i = 0; i < run.evidence.Count; i++)
        {
            list.Add(new MajorCaseEvidenceInfo
            {
                NodeId = i < run.evidenceNodeIds.Count ? run.evidenceNodeIds[i] : "",
                Label = run.evidence[i],
                From = i < run.evidenceFrom.Count ? run.evidenceFrom[i] : "",
                IsWorldObject = i < run.evidenceKind.Count && run.evidenceKind[i] == 1
            });
        }
        return list;
    }

    /// <summary>Host: hoàn thành node Informant sau khi người chơi khai thác đủ fact qua AI Chat.</summary>
    public static bool CompleteNodeFromAi(Npc npc, Player by, string revealedQuote = null)
    {
        if (!IsHost || run == null || npc == null) return false;
        foreach (NodeState ns in run.nodes)
        {
            if (ns.npc != npc) continue;
            if (ns.status != NodeStatus.Active) return false;
            if (!string.IsNullOrWhiteSpace(revealedQuote)) ns.revealedQuote = revealedQuote.Trim();
            Complete(run, ns, by);
            return true;
        }
        return false;
    }

    // ── Địa điểm (zone) + minimap ───────────────────────────────────────

    private static void ResolveZone(NpcSpawner spawner, MajorCaseData.Node def, out int index, out string zoneName)
    {
        index = FindZone(spawner, def.zoneName);
        if (index < 0)
        {
            if (!string.IsNullOrWhiteSpace(def.zoneName))
                Debug.LogWarning($"[MajorCase] node '{def.id}': không có zone tên '{def.zoneName}' trong NpcSpawner.zones — dùng zone ngẫu nhiên.");
            index = Random.Range(0, spawner.zones.Count);
        }
        BoxCollider2D z = spawner.zones[index];
        zoneName = z != null ? z.gameObject.name : "";
    }

    private static int FindZone(NpcSpawner spawner, string name)
    {
        if (spawner == null || string.IsNullOrWhiteSpace(name)) return -1;
        string n = name.Trim();
        for (int i = 0; i < spawner.zones.Count; i++)
        {
            BoxCollider2D z = spawner.zones[i];
            if (z != null && string.Equals(z.gameObject.name, n, System.StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    private static void AddZoneOf(Run r, NodeState ns)
    {
        if (r != null && ns != null && !string.IsNullOrEmpty(ns.zoneName)) AddZone(r, ns.zoneName);
    }

    /// <summary>Thêm địa điểm vào bảng vụ án + đặt marker minimap. Trả về true nếu là địa điểm mới.</summary>
    private static bool AddZone(Run r, string zoneName)
    {
        if (r == null || string.IsNullOrWhiteSpace(zoneName)) return false;
        NpcSpawner spawner = NpcSpawner.Instance;
        int idx = FindZone(spawner, zoneName);
        if (idx < 0) { Debug.LogWarning($"[MajorCase] '{r.title}': không có zone tên '{zoneName}' trong NpcSpawner.zones."); return false; }

        string real = spawner.zones[idx].gameObject.name;
        if (r.knownZones.Contains(real)) return false;
        r.knownZones.Add(real);
        r.zoneMarkers[real] = MapMarkers.AddLocation(spawner.zones[idx].bounds.center, MapMarkerStyle.Objective);
        return true;
    }

    /// <summary>Địa điểm hết việc (mọi Informant / WorldObject ở đó đã xong) thì bỏ marker.</summary>
    private static void UpdateClearedMarkers(Run r)
    {
        foreach (string z in r.knownZones)
        {
            if (!r.zoneMarkers.TryGetValue(z, out int id) || id == 0) continue;
            if (!IsZoneCleared(r, z)) continue;
            MapMarkers.Remove(id);
            r.zoneMarkers[z] = 0;
        }
    }

    private static bool IsZoneCleared(Run r, string zone)
    {
        bool any = false;
        foreach (NodeState ns in r.nodes)
        {
            if (ns.def.kind != MajorNodeKind.Informant && ns.def.kind != MajorNodeKind.WorldObject) continue;
            if (ns.zoneName != zone) continue;
            any = true;
            if (ns.status != NodeStatus.Done) return false;
        }
        return any;   // zone không có việc gì (chỉ là điểm xuất phát) thì không tự cleared
    }

    private static void ClearMarkers(Run r)
    {
        if (r.bossMarker != 0) { MapMarkers.Remove(r.bossMarker); r.bossMarker = 0; }
        foreach (int id in r.zoneMarkers.Values) if (id != 0) MapMarkers.Remove(id);
        r.zoneMarkers.Clear();
    }

    // ── HUD (MajorCaseHUD) ──────────────────────────────────────────────
    //
    // Payload: mỗi dòng một mục, các trường cách nhau bằng tab.
    //   H  title  colorHex  mode(0 Known / 1 Unknown)  minutesLeft(-1 = không giới hạn)  phase  evidenceCount  arrested  suspectsTotal
    //        phase: 0 = đang điều tra, 1 = trùm đã lộ tội (Known), 2 = đã bắt trùm (còn nghi phạm)
    //   L  zone  cleared(0/1)
    //   C  name  zone  state     (Contact — Informant) state: 0 chưa gặp, 1 đã nói chuyện, 2 đã khai
    //   S  name  zone  state  isBoss   (Suspect / Boss) state: 0 đang tự do, 1 đã bị bắt; isBoss=1 CHỈ ở chế độ Known
    //   E  evidenceName
    // Chỉ gửi những gì NGƯỜI CHƠI ĐÃ BIẾT.

    private static void PushHud(bool force)
    {
        if (!IsHost || GameManager.Instance == null) return;
        string payload = run != null ? BuildHudPayload(run) : "";
        if (!force && payload == lastPayload) return;
        lastPayload = payload;
        GameManager.Instance.SyncMajorHud(payload);
    }

    private static string Clean(string s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim();
        return s.Length > max ? s.Substring(0, max) : s;
    }

    private static string BuildHudPayload(Run r)
    {
        var sb = new StringBuilder();
        Color c = r.data.caseColor;
        string hex = ColorUtility.ToHtmlStringRGB(c);
        int minutes = -1;   // vụ án lớn không có giới hạn thời gian
        int phase = r.bossArrested ? 2 : (r.exposed ? 1 : 0);
        int suspectsTotal = 0;
        foreach (NodeState ns in r.nodes) if (ns.def.kind == MajorNodeKind.Suspect || ns.def.kind == MajorNodeKind.Boss) suspectsTotal++;

        sb.Append("H\t").Append(Clean(r.title, 80)).Append('\t').Append(hex).Append('\t')
          .Append(r.data.bossMode == MajorBossMode.Known ? 0 : 1).Append('\t').Append(minutes).Append('\t')
          .Append(phase).Append('\t').Append(r.evidence.Count).Append('\t')
          .Append(SuspectsArrested(r)).Append('\t').Append(suspectsTotal).Append('\n');

        foreach (string z in r.knownZones)
            sb.Append("L\t").Append(Clean(z, 60)).Append('\t').Append(IsZoneCleared(r, z) ? 1 : 0).Append('\n');

        bool unknown = r.data.bossMode == MajorBossMode.Unknown;
        foreach (NodeState ns in r.nodes)
        {
            if (!ns.known || !ns.def.IsNpc) continue;
            string name = Clean(IsAlive(ns.npc) ? ns.npc.DisplayName : ns.def.Title, 50);
            string zone = Clean(ns.zoneName, 60);   // cùng độ dài với dòng L để HUD gom người theo địa điểm

            if (ns.def.kind == MajorNodeKind.Informant)
                sb.Append("C\t").Append(name).Append('\t').Append(zone).Append('\t')
                  .Append(ns.status == NodeStatus.Done ? 2 : (ns.talked ? 1 : 0)).Append('\t')
                  .Append(ns.status == NodeStatus.Done ? Clean(!string.IsNullOrWhiteSpace(ns.revealedQuote) ? ns.revealedQuote : ns.def.revealLine, 600) : "").Append('\n');
            else
                sb.Append("S\t").Append(name).Append('\t').Append(zone).Append('\t').Append(ns.arrested ? 1 : 0).Append('\t')
                  .Append(!unknown && ns.def.kind == MajorNodeKind.Boss ? 1 : 0).Append('\n');
        }

        for (int i = 0; i < r.evidence.Count; i++)
            sb.Append("E\t").Append(Clean(r.evidence[i], 400)).Append('\t')
              .Append(i < r.evidenceFrom.Count ? Clean(r.evidenceFrom[i], 100) : "").Append('\t')
              .Append(i < r.evidenceKind.Count ? r.evidenceKind[i] : 0).Append('\n');
        return sb.ToString().TrimEnd('\n');
    }

    private static int SuspectsArrested(Run r)
    {
        int n = 0;
        foreach (NodeState ns in r.nodes)
            if ((ns.def.kind == MajorNodeKind.Suspect || ns.def.kind == MajorNodeKind.Boss) && ns.arrested) n++;
        return n;
    }

    private static void EnsureSubscribed()
    {
        if (subscribed) return;
        subscribed = true;
        Npc.Arrested += OnArrested;
    }
}
