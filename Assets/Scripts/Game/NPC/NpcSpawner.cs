using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Đặt trong scene Game: host giữ số lượng NPC trên map ở mức targetCount.
/// zones: các BoxCollider2D vùng spawn. Mỗi NPC thuộc về một zone (đi lại quanh zone đó) và có tên
/// 2 chữ duy nhất (nameList). NPC spawn ra luôn vô tội; CriminalSystem mới là nơi gán tội phạm.
/// clueNodes: các điểm có thể đặt đầu mối (ClueObject) gần zone của NPC phạm tội.
/// </summary>
public class NpcSpawner : MonoBehaviour
{
    /// <summary>Spawner đang hoạt động trong scene — NPC dùng để truy cập danh sách node.</summary>
    public static NpcSpawner Instance { get; private set; }

    /// <summary>Tag của các object node trong scene (NpcSpawnerEditor tìm theo tag này).</summary>
    public const string NodeTag = "Node";

    /// <summary>Tag của các node spawn đầu mối.</summary>
    public const string ClueNodeTag = "ClueNode";

    [Tooltip("Các NpcData (thuộc tính NPC) có thể spawn. Weight lấy từ NpcData.GetWeight(loop): loop càng cao, loại khó càng dễ ra. Trống = tự dùng mọi NpcData trong Resources/Add/Npc")]
    public List<NpcData> population = new List<NpcData>();
    public List<BoxCollider2D> zones = new List<BoxCollider2D>();
    [Tooltip("Khi vào game, tự thêm NPC zone của mọi District trong scene vào `zones` (chỉ thêm cái còn thiếu, không đổi chỉ số zone cũ). " +
             "Nhờ vậy chỉ cần gán zone vào District, không phải thêm lần nữa ở đây")]
    public bool collectZonesFromDistricts = true;
    [Header("Nodes (điểm đi dạo / chạy trốn của NPC)")]
    [Tooltip("Đặt các Transform rải trên map. Dùng menu ⋮ → Collect Nodes From Children để gom các object con.")]
    public List<Transform> nodes = new List<Transform>();
    [Tooltip("Số NPC cần có trên map. Thiếu bao nhiêu thì spawn bù bấy nhiêu")]
    public int targetCount = 10;
    [Tooltip("Cộng thêm vào targetCount cho mỗi loop sau loop 1 (0 = số NPC cố định)")]
    public int extraPerLoop = 0;
    [Tooltip("Khoảng cách giữa 2 lần kiểm tra số lượng NPC (giây)")]
    public float interval = 3f;
    [Tooltip("Tối đa spawn trong 1 lần kiểm tra (0 = bù đủ ngay)")]
    public int maxSpawnPerCheck = 0;
    [Tooltip("Số NPC tối đa spawn trong MỖI frame (0 = không giới hạn). Spawn dồn cả chục NPC trong một frame gây giật; chia ra nhiều frame thì mượt hơn")]
    [Min(0)] public int spawnsPerFrame = 1;

    private struct PendingSpawn { public int zone; public District district; }   // district null = NPC chung
    private readonly List<PendingSpawn> _queue = new List<PendingSpawn>();

    [Header("Danh tính NPC (giới tính → tên + trang phục lấy từ NpcGenderProfile ở Resources/Add/NpcGender)")]
    [Tooltip("Chỉ dùng khi giới tính được chọn không có NpcNameList riêng")]
    public NpcNameList nameList;

    [Header("Giới tính (kéo asset NpcGenderProfile vào)")]
    [Tooltip("Profile của nam: tên + trang phục. Kéo asset NpcGenderProfile (gender = Male) vào đây")]
    public NpcGenderProfile male;
    [Min(0)] public int maleWeight = 1;
    [Tooltip("Profile của nữ. Kéo asset NpcGenderProfile (gender = Female) vào đây")]
    public NpcGenderProfile female;
    [Min(0)] public int femaleWeight = 1;
    [Tooltip("Giới khác (nếu có). Weight lấy từ NpcGenderProfile.spawnWeight")]
    public List<NpcGenderProfile> otherGenders = new List<NpcGenderProfile>();

    private void OnValidate()
    {
        if (male != null && male.gender != NpcGender.Male) Debug.LogWarning("[NpcSpawner] Ô 'male' đang chứa profile có gender = " + male.gender, this);
        if (female != null && female.gender != NpcGender.Female) Debug.LogWarning("[NpcSpawner] Ô 'female' đang chứa profile có gender = " + female.gender, this);
    }

    /// <summary>Profile theo giới tính: ưu tiên profile kéo vào spawner (có trên mọi máy vì là object trong scene), sau đó Resources/Add/NpcGender.</summary>
    public NpcGenderProfile GetProfile(NpcGender g)
    {
        if (male != null && male.gender == g) return male;
        if (female != null && female.gender == g) return female;
        foreach (var p in otherGenders) if (p != null && p.gender == g) return p;
        return Game.GetGenderProfile(g);
    }

    /// <summary>Số NPC cần có trên map ở loop hiện tại.</summary>
    public int DesiredCount => Mathf.Max(0, targetCount + extraPerLoop * Mathf.Max(0, DayNightCycle2D.LoopCount - 1));

    [Header("Zone")]
    [Tooltip("NPC chỉ đi dạo ở các node cách zone của nó không quá khoảng này")]
    public float zoneWanderMargin = 8f;

    [Header("Clue nodes (điểm spawn đầu mối)")]
    [Tooltip("Các Transform đặt đầu mối. Dùng Editor: Find Nodes (Tag = ClueNode)")]
    public List<Transform> clueNodes = new List<Transform>();
    [Tooltip("Đầu mối ưu tiên đặt ở node cách zone của NPC không quá khoảng này")]
    public float clueRadius = 15f;

    private float _timer;
    private int _pendingZone = -1;
    private bool _enqueuedOnce;

    /// <summary>Host: true khi NPC của ván đã được sinh xong (đã xếp hàng đủ ít nhất một lượt và hàng đợi đã cạn). MajorCaseSystem chờ cờ này để mở vụ án lớn.</summary>
    public bool InitialSpawnDone { get; private set; }

    private void Awake() { Instance = this; }

    // Start (không phải Awake): lúc này mọi District đã OnEnable và tự đăng ký vào District.All
    private void Start()
    {
        if (collectZonesFromDistricts) MergeDistrictZones();
    }

    /// <summary>
    /// Thêm NPC zone của mọi District đang bật vào `zones` nếu chưa có. Chỉ nối thêm vào cuối nên chỉ số các zone cũ
    /// (DailyTask.npcZone, MinorCase District = Any) không bị lệch. Trả về số zone vừa thêm.
    /// </summary>
    public int MergeDistrictZones()
    {
        int added = 0;
        foreach (District d in District.All)
        {
            if (d == null) continue;
            foreach (BoxCollider2D z in d.npcZones)
            {
                if (z == null || zones.Contains(z)) continue;
                zones.Add(z);
                added++;
            }
        }
        if (added > 0) Debug.Log($"[NpcSpawner] Đã thêm {added} NPC zone từ District vào zones (tổng {zones.Count}).");
        return added;
    }
    private void OnDestroy() { if (Instance == this) Instance = null; }

    public bool HasNodes
    {
        get
        {
            for (int i = 0; i < nodes.Count; i++) if (nodes[i] != null) return true;
            return false;
        }
    }

    [ContextMenu("Collect Nodes From Children")]
    private void CollectNodesFromChildren()
    {
        nodes.Clear();
        foreach (Transform c in transform) nodes.Add(c);
    }

    private static readonly List<Transform> _tmpNodes = new List<Transform>();
    private static readonly List<KeyValuePair<Transform, float>> _tmpScored = new List<KeyValuePair<Transform, float>>();
    private const float MinNodeDistance = 1f;   // node quá gần (đã đứng tại đó) thì bỏ qua

    /// <summary>
    /// Đi dạo: chọn ngẫu nhiên một node nằm trong `radius`; nếu không có node nào trong bán kính
    /// thì chọn node gần nhất. `exclude` = node vừa đi để không lặp lại. Trả null nếu không có node phù hợp.
    /// </summary>
    public Transform PickWanderNode(Vector2 from, float radius, Transform exclude = null, int zone = -1)
    {
        _tmpNodes.Clear();
        Transform nearest = null;
        float nearestDist = float.MaxValue;

        // NPC thuộc một zone chỉ đi dạo ở các node gần zone đó (nếu có node như vậy)
        bool useZone = false;
        if (zone >= 0)
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i] != null && IsNearZone(nodes[i].position, zone, zoneWanderMargin)) { useZone = true; break; }

        for (int i = 0; i < nodes.Count; i++)
        {
            Transform n = nodes[i];
            if (n == null || n == exclude) continue;
            if (useZone && !IsNearZone(n.position, zone, zoneWanderMargin)) continue;

            float d = Vector2.Distance(from, n.position);
            if (d < MinNodeDistance) continue;

            if (d <= radius) _tmpNodes.Add(n);
            if (d < nearestDist) { nearestDist = d; nearest = n; }
        }

        if (_tmpNodes.Count > 0) return _tmpNodes[Random.Range(0, _tmpNodes.Count)];
        return nearest;
    }

    /// <summary>
    /// Chạy trốn: chọn node xa `threat` hơn chỗ đang đứng, ưu tiên node trong `maxRange` quanh NPC
    /// (xa mối đe doạ và không quá xa NPC). Không có node trong tầm thì lấy node tốt nhất ở bất kỳ đâu.
    /// Trả null nếu không có node nào giúp NPC rời xa mối đe doạ.
    /// </summary>
    public Transform PickFleeNode(Vector2 from, Vector2 threat, float maxRange, Transform exclude = null)
    {
        float current = Vector2.Distance(from, threat);
        _tmpScored.Clear();
        bool anyInRange = false;

        for (int i = 0; i < nodes.Count; i++)
        {
            Transform n = nodes[i];
            if (n == null || n == exclude) continue;

            float dThreat = Vector2.Distance(n.position, threat);
            float dSelf = Vector2.Distance(n.position, from);
            if (dSelf < MinNodeDistance || dThreat <= current + 1f) continue;   // phải đưa NPC ra xa mối đe doạ

            bool inRange = dSelf <= maxRange;
            if (inRange) anyInRange = true;

            // Xa mối đe doạ càng tốt, gần NPC càng tốt; node trong tầm luôn được ưu tiên
            float score = dThreat - dSelf * 0.5f + (inRange ? 1000f : 0f);
            _tmpScored.Add(new KeyValuePair<Transform, float>(n, score));
        }

        if (_tmpScored.Count == 0) return null;

        _tmpScored.Sort((a, b) => b.Value.CompareTo(a.Value));
        int top = Mathf.Min(3, _tmpScored.Count);   // chọn ngẫu nhiên trong top 3 để NPC không dồn về cùng một chỗ
        return _tmpScored[Random.Range(0, top)].Key;
    }

    // ───────────────────────────── Zone / danh tính ─────────────────────────────

    /// <summary>Zone chứa điểm `p`, không có thì zone gần nhất; -1 nếu chưa có zone.</summary>
    public int ZoneIndexAt(Vector2 p)
    {
        int best = -1;
        float bestSqr = float.MaxValue;
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i] == null) continue;
            if (zones[i].OverlapPoint(p)) return i;

            float d = SqrDistanceToZone(i, p);
            if (d < bestSqr) { bestSqr = d; best = i; }
        }
        return best;
    }

    private float SqrDistanceToZone(int zone, Vector2 p)
    {
        Bounds b = zones[zone].bounds;
        return b.SqrDistance(new Vector3(p.x, p.y, b.center.z));
    }

    /// <summary>Điểm `p` có nằm trong zone hoặc cách zone không quá `margin` không.</summary>
    public bool IsNearZone(Vector2 p, int zone, float margin)
    {
        if (zone < 0 || zone >= zones.Count || zones[zone] == null) return true;
        return SqrDistanceToZone(zone, p) <= margin * margin;
    }

    /// <summary>Một điểm ngẫu nhiên bên trong zone (dùng khi đi dạo mà chưa có node).</summary>
    public bool TryGetZonePoint(int zone, out Vector2 point)
    {
        point = default;
        if (zone < 0 || zone >= zones.Count || zones[zone] == null) return false;
        point = DayNightCycle2D.GetRandomPositionInBarrier(zones[zone], new Vector2(0.2f, 0.2f));
        return true;
    }

    /// <summary>
    /// Npc.InitOnSpawn gọi (host): gán zone, giới tính, trang phục (body+tay cùng bộ, chân, tóc)
    /// và tên 2 chữ duy nhất theo giới tính.
    /// </summary>
    public void AssignIdentity(Npc npc)
    {
        int zone = _pendingZone;
        _pendingZone = -1;
        if (zone < 0) zone = ZoneIndexAt(npc.transform.position);
        npc.ZoneIndex = zone;

        NpcGenderProfile profile = PickGender();
        if (profile != null)
        {
            npc.Gender = (int)profile.gender;
            npc.OutfitIndex = NpcGenderProfile.RandomIndex(profile.outfits.Count);
            npc.LegIndex = NpcGenderProfile.RandomIndex(profile.legs.Count);
            npc.HairIndex = NpcGenderProfile.RandomIndex(profile.hairs.Count);
        }
        else
        {
            npc.Gender = 0; npc.OutfitIndex = -1; npc.LegIndex = -1; npc.HairIndex = -1;
        }

        NpcNameList names = profile != null && profile.nameList != null ? profile.nameList : nameList;
        if (names != null)
        {
            var used = new HashSet<string>();
            foreach (Npc other in Npc.All)
                if (other != null && other != npc) used.Add(other.NpcName.ToString());
            npc.NpcName = names.GenerateUnique(used);
        }
    }

    private readonly List<KeyValuePair<NpcGenderProfile, int>> _genderPool = new List<KeyValuePair<NpcGenderProfile, int>>();

    private NpcGenderProfile PickGender()
    {
        _genderPool.Clear();
        if (male != null) _genderPool.Add(new KeyValuePair<NpcGenderProfile, int>(male, maleWeight));
        if (female != null) _genderPool.Add(new KeyValuePair<NpcGenderProfile, int>(female, femaleWeight));
        foreach (var p in otherGenders) if (p != null) _genderPool.Add(new KeyValuePair<NpcGenderProfile, int>(p, p.spawnWeight));

        // Chưa kéo gì vào spawner: dùng mọi profile trong Resources/Add/NpcGender
        if (_genderPool.Count == 0 && Game.npcGenders != null)
            foreach (var p in Game.npcGenders) if (p != null) _genderPool.Add(new KeyValuePair<NpcGenderProfile, int>(p, p.spawnWeight));
        if (_genderPool.Count == 0) return null;

        int total = 0;
        foreach (var kv in _genderPool) total += Mathf.Max(0, kv.Value);
        if (total <= 0) return _genderPool[Random.Range(0, _genderPool.Count)].Key;

        int r = Random.Range(0, total), cur = 0;
        foreach (var kv in _genderPool)
        {
            cur += Mathf.Max(0, kv.Value);
            if (r < cur) return kv.Key;
        }
        return null;
    }

    /// <summary>
    /// Chọn node đặt đầu mối cho NPC thuộc `zone`: ưu tiên node chưa dùng trong `clueRadius` quanh zone,
    /// không có thì node chưa dùng gần zone nhất, hết node chưa dùng thì node gần nhất bất kỳ.
    /// </summary>
    public Transform PickClueNode(int zone, List<Transform> used)
    {
        var near = new List<Transform>();
        Transform nearestFree = null, nearestAny = null;
        float freeDist = float.MaxValue, anyDist = float.MaxValue;

        foreach (Transform n in clueNodes)
        {
            if (n == null) continue;

            float d = (zone >= 0 && zone < zones.Count && zones[zone] != null)
                ? SqrDistanceToZone(zone, n.position) : 0f;
            bool isUsed = used != null && used.Contains(n);

            if (d < anyDist) { anyDist = d; nearestAny = n; }
            if (isUsed) continue;
            if (d < freeDist) { freeDist = d; nearestFree = n; }
            if (d <= clueRadius * clueRadius) near.Add(n);
        }

        if (near.Count > 0) return near[Random.Range(0, near.Count)];
        return nearestFree != null ? nearestFree : nearestAny;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        foreach (Transform n in nodes)
            if (n != null) Gizmos.DrawWireSphere(n.position, 0.4f);

        Gizmos.color = Color.yellow;
        foreach (Transform n in clueNodes)
            if (n != null) Gizmos.DrawWireCube(n.position, Vector3.one * 0.6f);
    }

    private void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null || !gm.Runner.IsServer || HostMigrationManager.IsResuming) return;
        if (zones.Count == 0) return;

        DrainSpawnQueue();
        if (_enqueuedOnce && _queue.Count == 0) InitialSpawnDone = true;

        _timer -= Time.deltaTime;
        if (_timer > 0f) return;
        _timer = interval;

        EnqueueMissing(DayNightCycle2D.LoopCount);
        _enqueuedOnce = true;
    }

    /// <summary>Mỗi frame spawn tối đa `spawnsPerFrame` NPC trong hàng đợi.</summary>
    private void DrainSpawnQueue()
    {
        if (_queue.Count == 0) return;

        int loop = DayNightCycle2D.LoopCount;
        int budget = spawnsPerFrame > 0 ? spawnsPerFrame : int.MaxValue;
        while (_queue.Count > 0 && budget > 0)
        {
            PendingSpawn p = _queue[0];
            _queue.RemoveAt(0);
            budget--;
            if (!SpawnAmbient(p.zone, loop)) { _queue.Clear(); return; }   // hết NpcData để spawn
        }
    }

    private int QueuedFor(District d)
    {
        int count = 0;
        foreach (PendingSpawn p in _queue) if (p.district == d) count++;
        return count;
    }

    /// <summary>Tính số NPC còn thiếu (đã trừ phần đang chờ trong hàng đợi) rồi xếp vào hàng đợi; DrainSpawnQueue spawn dần.</summary>
    private void EnqueueMissing(int loop)
    {
        // 1) Khu có npcTarget > 0 tự giữ số NPC thường của riêng nó (District.npcTarget)
        bool anyManaged = false;
        foreach (District d in District.All)
        {
            if (d == null || !d.ManagesNpcs) continue;
            anyManaged = true;

            int have = 0;
            foreach (Npc n in Npc.All)
                if (n != null && d.HasNpcZone(ZoneCollider(n.ZoneIndex))) have++;

            int missingHere = d.DesiredNpcCount(loop) - have - QueuedFor(d);
            if (maxSpawnPerCheck > 0) missingHere = Mathf.Min(missingHere, maxSpawnPerCheck);

            for (int i = 0; i < missingHere; i++)
            {
                int zi = zones.IndexOf(d.RandomNpcZone());
                if (zi < 0) break;   // khu chưa có NPC zone nào nằm trong NpcSpawner.zones
                _queue.Add(new PendingSpawn { zone = zi, district = d });
            }
        }

        // 2) NPC chung: không có khu nào quản lý → như cũ (đếm mọi NPC, spawn ở mọi zone).
        //    Có khu quản lý → chỉ đếm NPC ngoài các khu đó và chỉ spawn ở zone ngoài các khu đó.
        int existing = Npc.All.Count;
        List<int> open = null;
        if (anyManaged)
        {
            existing = 0;
            foreach (Npc n in Npc.All)
                if (n != null && !IsInManagedDistrict(n.ZoneIndex)) existing++;

            open = new List<int>();
            for (int i = 0; i < zones.Count; i++)
                if (zones[i] != null && !IsInManagedDistrict(i)) open.Add(i);
            if (open.Count == 0) return;   // mọi zone đều thuộc khu có quản lý
        }

        // Thiếu bao nhiêu NPC so với số cần có thì xếp hàng spawn bù bấy nhiêu
        int missing = DesiredCount - existing - QueuedFor(null);
        if (missing <= 0) return;
        if (maxSpawnPerCheck > 0) missing = Mathf.Min(missing, maxSpawnPerCheck);

        for (int i = 0; i < missing; i++)
        {
            int zoneIndex = open != null ? open[Random.Range(0, open.Count)] : Random.Range(0, zones.Count);
            _queue.Add(new PendingSpawn { zone = zoneIndex, district = null });
        }
    }

    private BoxCollider2D ZoneCollider(int zoneIndex)
    {
        return (zoneIndex >= 0 && zoneIndex < zones.Count) ? zones[zoneIndex] : null;
    }

    /// <summary>Zone này thuộc một khu có tự quản lý số NPC (District.npcTarget &gt; 0) không.</summary>
    private bool IsInManagedDistrict(int zoneIndex)
    {
        BoxCollider2D z = ZoneCollider(zoneIndex);
        if (z == null) return false;
        foreach (District d in District.All)
            if (d != null && d.ManagesNpcs && d.HasNpcZone(z)) return true;
        return false;
    }

    /// <summary>
    /// Spawn một NPC thường (vô tội) ở zone `zoneIndex`. Trả về false khi không còn NpcData nào để spawn (dừng cả đợt);
    /// zone null thì bỏ qua và trả về true.
    /// </summary>
    private bool SpawnAmbient(int zoneIndex, int loop)
    {
        NpcData data = PickData(loop);
        if (data == null) return false;

        BoxCollider2D zone = ZoneCollider(zoneIndex);
        if (zone == null) return true;

        Vector2 p = DayNightCycle2D.GetRandomPositionInBarrier(zone, new Vector2(0.2f, 0.2f));
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 3f, NavMesh.AllAreas))
            p = hit.position;

        // NPC spawn ra luôn vô tội; zone được truyền qua _pendingZone (SpawnNpc chạy đồng bộ)
        _pendingZone = zoneIndex;
        GameManager.SpawnNpc(data.ID, p, null, null);
        _pendingZone = -1;
        return true;
    }

    /// <summary>
    /// Host: spawn một NPC tội phạm theo kịch bản (DailyTask.SpawnNPC). data == null → random theo weight ở loop hiện tại;
    /// zone &lt; 0 → zone ngẫu nhiên; pkg == null → CriminalSystem.defaultPackage. Không bị giới hạn bởi CriminalSystem.maxCriminals
    /// (kịch bản do designer chủ động đặt). Trả về true nếu spawn được.
    /// </summary>
    public bool SpawnCriminal(NpcData data, int zone, CriminalPackage pkg)
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null || !gm.Runner.IsServer || HostMigrationManager.IsResuming) return false;
        if (zones.Count == 0) { Debug.LogWarning("[NpcSpawner] SpawnCriminal: chưa có zone nào."); return false; }

        if (data == null) data = PickData(DayNightCycle2D.LoopCount);
        if (data == null) { Debug.LogWarning("[NpcSpawner] SpawnCriminal: không có NpcData nào để spawn."); return false; }

        int zoneIndex = (zone >= 0 && zone < zones.Count && zones[zone] != null) ? zone : Random.Range(0, zones.Count);
        BoxCollider2D box = zones[zoneIndex];
        if (box == null) return false;

        Vector2 p = DayNightCycle2D.GetRandomPositionInBarrier(box, new Vector2(0.2f, 0.2f));
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 3f, NavMesh.AllAreas))
            p = hit.position;

        _pendingZone = zoneIndex;
        bool ok = GameManager.SpawnNpc(data.ID, p, true, null, pkg);
        _pendingZone = -1;
        return ok;
    }

    /// <summary>
    /// Host (MinorCaseSystem): spawn một NPC tội phạm và TRẢ VỀ tham chiếu Npc (null nếu thất bại). Khác SpawnCriminal:
    /// `near` có giá trị → NPC xuất hiện quanh điểm đó (nhóm ẩu đả đứng gần nhau). Nhớ truyền `pkg` khác null,
    /// nếu không NPC dùng CriminalSystem.defaultPackage (có thể rải đầu mối).
    /// </summary>
    public Npc SpawnWanted(NpcData data, int zone, CriminalPackage pkg, Vector2? near = null)
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null || !gm.Runner.IsServer || HostMigrationManager.IsResuming) return null;
        if (zones.Count == 0) { Debug.LogWarning("[NpcSpawner] SpawnWanted: chưa có zone nào."); return null; }

        if (data == null) data = PickData(DayNightCycle2D.LoopCount);
        if (data == null) { Debug.LogWarning("[NpcSpawner] SpawnWanted: không có NpcData nào để spawn."); return null; }

        int zoneIndex = (zone >= 0 && zone < zones.Count && zones[zone] != null) ? zone : Random.Range(0, zones.Count);
        BoxCollider2D box = zones[zoneIndex];
        if (box == null) return null;

        Vector2 p = near.HasValue
            ? near.Value + Random.insideUnitCircle * 1.5f
            : DayNightCycle2D.GetRandomPositionInBarrier(box, new Vector2(0.2f, 0.2f));
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 3f, NavMesh.AllAreas))
            p = hit.position;

        GameManager.LastSpawnedNpc = null;
        _pendingZone = zoneIndex;
        bool ok = GameManager.SpawnNpc(data.ID, p, true, null, pkg);
        _pendingZone = -1;
        return ok ? GameManager.LastSpawnedNpc : null;
    }

    /// <summary>
    /// Host (MajorCaseSystem): spawn một NPC VÔ TỘI ở zone `zone` (-1 = ngẫu nhiên) và TRẢ VỀ tham chiếu Npc (null nếu thất bại).
    /// `near` có giá trị → NPC xuất hiện quanh điểm đó. Khác SpawnWanted: NPC không bị gán tội (dùng cho đầu mối / trùm chưa lộ diện).
    /// </summary>
    public Npc SpawnCivilian(NpcData data, int zone, Vector2? near = null)
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null || !gm.Runner.IsServer || HostMigrationManager.IsResuming) return null;
        if (zones.Count == 0) { Debug.LogWarning("[NpcSpawner] SpawnCivilian: chưa có zone nào."); return null; }

        if (data == null) data = PickData(DayNightCycle2D.LoopCount);
        if (data == null) { Debug.LogWarning("[NpcSpawner] SpawnCivilian: không có NpcData nào để spawn."); return null; }

        int zoneIndex = (zone >= 0 && zone < zones.Count && zones[zone] != null) ? zone : Random.Range(0, zones.Count);
        BoxCollider2D box = zones[zoneIndex];
        if (box == null) return null;

        Vector2 p = near.HasValue
            ? near.Value + Random.insideUnitCircle * 1.5f
            : DayNightCycle2D.GetRandomPositionInBarrier(box, new Vector2(0.2f, 0.2f));
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 3f, NavMesh.AllAreas))
            p = hit.position;

        GameManager.LastSpawnedNpc = null;
        _pendingZone = zoneIndex;
        bool ok = GameManager.SpawnNpc(data.ID, p, null, null);
        _pendingZone = -1;
        return ok ? GameManager.LastSpawnedNpc : null;
    }

    /// <summary>Chọn NpcData theo weight ở `loop`: loop cao → weight của loại khó (weightPerLoop lớn) tăng theo.</summary>
    public NpcData PickData(int loop)
    {
        IList<NpcData> pool = population.Count > 0 ? (IList<NpcData>)population : Game.npcs;
        if (pool == null) return null;

        float total = 0f;
        for (int i = 0; i < pool.Count; i++) if (pool[i] != null) total += pool[i].GetWeight(loop);
        if (total <= 0f) return null;

        float r = Random.Range(0f, total), cur = 0f;
        NpcData last = null;
        for (int i = 0; i < pool.Count; i++)
        {
            NpcData d = pool[i];
            if (d == null) continue;
            float w = d.GetWeight(loop);
            if (w <= 0f) continue;
            last = d;
            cur += w;
            if (r < cur) return d;
        }
        return last;
    }
}
