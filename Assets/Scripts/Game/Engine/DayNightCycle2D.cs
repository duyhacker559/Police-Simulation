using Fusion;
using JetBrains.Annotations;
using System.Buffers;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering.Universal;

[System.Serializable]
public class WeightedItem<T>
{
    public T item;
    public int weight;

    public WeightedItem(T item, int weight)
    {
        this.item = item;
        this.weight = weight;
    }
}

[System.Serializable]
public class DaySpawn
{
    [SerializeField] public Gen[] Data;
}

[System.Serializable]
public class ZoneGroup
{
    public List<Transform> EnemyZone;
    public List<Transform> ItemZone;
}

[System.Serializable]
public class Gen
{
    public string tag = "";
    public float time = 0f;
    [SerializeField] public EnemyPackage enemyPackage;            // 1 gói = 1 danh sách (group + amount)
    [SerializeField] public ItemPackage itemPackage;
    [SerializeField] public CriminalPackageList criminalPackage;  // host chọn NPC vô tội để gán tội + rải đầu mối
    public int zoneGroup;
}

// Requires a NetworkObject on this GameObject so Runner is available.
public class DayNightCycle2D : NetworkBehaviour
{
    public static Transform EnemyZone;
    public static Transform ItemZone;

    public Light2D globalLight;
    public Gradient lightColorOverTime;
    public AnimationCurve intensityOverTime;

    [Header("Lighting (đèn phụ theo giờ)")]
    [Tooltip("Tag của các object chứa Light2D chịu ảnh hưởng ngày/đêm (đèn đường, đèn nhà...). Tìm cả Light2D ở object con. Tag phải được tạo trong Project Settings ▸ Tags")]
    [SerializeField] string lightingTag = "Lighting";
    [Tooltip("Độ tối (0 = sáng nhất ngày, 1 = tối nhất) bắt đầu bật đèn")]
    [SerializeField, UnityEngine.Range(0f, 1f)] float lampsOnStart = 0.3f;
    [Tooltip("Độ tối mà đèn đạt 100% cường độ gốc")]
    [SerializeField, UnityEngine.Range(0f, 1f)] float lampsOnFull = 0.7f;
    [Tooltip("Tắt hẳn component Light2D khi đèn ở 0% (đỡ tốn render)")]
    [SerializeField] bool disableLampWhenOff = true;
    [Tooltip("Quét lại tag Lighting mỗi N giây để bắt đèn spawn sau (0 = chỉ quét lúc đầu)")]
    [SerializeField, Min(0f)] float lampRescanInterval = 3f;

    private struct Lamp { public Light2D light; public float baseIntensity; }
    private readonly List<Lamp> _lamps = new List<Lamp>();
    private readonly HashSet<Light2D> _lampSet = new HashSet<Light2D>();
    private float _lampRescanTimer;
    private float _maxGlobalIntensity = -1f;

    public static float timeScale = 1f;

    static public int currentDay = 1;

    /// <summary>
    /// Số vòng lặp của daySpawn (1-based): ngày 1..N = loop 1, ngày N+1..2N = loop 2... (N = daySpawn.Count - 1,
    /// cùng chu kỳ với Generate). NpcSpawner dùng để tăng weight NPC khó.
    /// </summary>
    static public int LoopCount { get; private set; } = 1;

    /// <summary>Bắn khi kết thúc kịch bản daySpawn (ngày cuối của kịch bản xong) và loop tăng +1; tham số = LoopCount mới.</summary>
    public static event System.Action<int> LoopCompleted;
    static public int hour = 0;
    static public int minute = 0;

    private Transform enemyZone;
    private Transform itemZone;

    [UnityEngine.Range(0f, 24f)] public float timeOfDay = 6f;
    [UnityEngine.Range(0f, 24f)] public float _timeOfDay = 6f;

    public static float DayDuration;

    public float dayDuration = 60f; // 1 ngày kéo dài 60 giây

    [Space]
    public ZoneGroup[] zoneGroups;

    [Space]
    public List<DaySpawn> daySpawn = new List<DaySpawn>();   // Legacy: chỉ dùng khi dailyTasks trống

    [Tooltip("Kịch bản theo ngày: phần tử n = ngày n (phần tử 0 để trống). Có phần tử → dùng thay cho daySpawn")]
    public List<DailyTask> dailyTasks = new List<DailyTask>();

    private void Awake()
    {
        timeScale = 1f;
        enemyZone = transform.Find("EnemyZone");
        itemZone  = transform.Find("ItemZone");
        RefreshLamps();
    }

    /// <summary>Quét object có tag Lighting, gom mọi Light2D (kể cả con) vào danh sách điều khiển. Đèn mới sẽ được thêm, đèn đã có giữ nguyên cường độ gốc.</summary>
    public void RefreshLamps()
    {
        if (string.IsNullOrEmpty(lightingTag)) return;

        GameObject[] objs;
        try { objs = GameObject.FindGameObjectsWithTag(lightingTag); }
        catch (UnityException)
        {
            Debug.LogWarning($"[DayNightCycle2D] Tag '{lightingTag}' chưa tồn tại — tạo trong Project Settings ▸ Tags.");
            lightingTag = "";
            return;
        }

        foreach (GameObject go in objs)
        {
            foreach (Light2D l in go.GetComponentsInChildren<Light2D>(true))
            {
                if (l == null || l == globalLight || l.lightType == Light2D.LightType.Global) continue;
                if (!_lampSet.Add(l)) continue;
                _lamps.Add(new Lamp { light = l, baseIntensity = l.intensity });
            }
        }
    }

    private void UpdateLamps(float percent)
    {
        if (lampRescanInterval > 0f)
        {
            _lampRescanTimer -= Time.deltaTime;
            if (_lampRescanTimer <= 0f) { _lampRescanTimer = lampRescanInterval; RefreshLamps(); }
        }
        if (_lamps.Count == 0) return;

        if (_maxGlobalIntensity < 0f)
        {
            _maxGlobalIntensity = 0.0001f;
            foreach (Keyframe k in intensityOverTime.keys) _maxGlobalIntensity = Mathf.Max(_maxGlobalIntensity, k.value);
        }

        float darkness = 1f - Mathf.Clamp01(intensityOverTime.Evaluate(percent) / _maxGlobalIntensity);
        float factor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lampsOnStart, Mathf.Max(lampsOnStart + 0.0001f, lampsOnFull), darkness));

        for (int i = _lamps.Count - 1; i >= 0; i--)
        {
            Light2D l = _lamps[i].light;
            if (l == null) { _lampSet.Remove(l); _lamps.RemoveAt(i); continue; }   // đèn bị huỷ
            l.intensity = _lamps[i].baseIntensity * factor;
            if (disableLampWhenOff) l.enabled = factor > 0.001f;
        }
    }

    public static Vector2 GetRandomPositionInBarrier(Collider2D area, Vector2 enemyColliderSize)
    {
        Vector2 center = area.bounds.center;
        Vector2 size   = area.bounds.size;

        float paddingX = enemyColliderSize.x / 2f;
        float paddingY = enemyColliderSize.y / 2f;

        float x = UnityEngine.Random.Range(center.x - size.x / 2f + paddingX, center.x + size.x / 2f - paddingX);
        float y = UnityEngine.Random.Range(center.y - size.y / 2f + paddingY, center.y + size.y / 2f - paddingY);

        return new Vector2(x, y);
    }

    public T GetRandomWeightedItem<T>(List<WeightedItem<T>> list)
    {
        int totalWeight = 0;
        foreach (var entry in list) totalWeight += entry.weight;

        int randomValue   = UnityEngine.Random.Range(0, totalWeight);
        int currentWeight = 0;

        foreach (var entry in list)
        {
            currentWeight += entry.weight;
            if (randomValue < currentWeight)
                return entry.item;
        }

        return default;
    }

    /// <summary>Số ngày của một vòng kịch bản. Phần tử 0 của danh sách là chỗ trống (ngày 1 = phần tử 1), nên trừ 1.</summary>
    private int CycleLength => Mathf.Max(1, (UseDailyTasks ? dailyTasks.Count : daySpawn.Count) - 1);

    /// <summary>Có DailyTask thì dùng DailyTask; danh sách trống thì rơi về daySpawn cũ (Gen).</summary>
    private bool UseDailyTasks => dailyTasks != null && dailyTasks.Count > 0;

    void Generate(int _day)
    {
        // Runner chưa sẵn sàng (trước Spawned) hoặc không phải server thì bỏ qua.
        if (Runner == null || !Runner.IsServer) return;

        int maxDay    = CycleLength;
        int day       = ((_day - 1) % maxDay + maxDay) % maxDay + 1;
        int multiplier = math.clamp((int)Mathf.Ceil(_day / maxDay), 1, 10);

        if (UseDailyTasks)
        {
            DailyTask daily = day < dailyTasks.Count ? dailyTasks[day] : null;
            if (daily == null) return;

            foreach (DailyTask.Task task in daily.tasks)
            {
                if (task == null) continue;
                if (!(task.time < timeOfDay && _timeOfDay < task.time)) continue;
                _timeOfDay = task.time;
                RunTask(task, multiplier);
            }
            return;
        }

        // ── Legacy: daySpawn (Gen) ───────────────────────────────────────
        if (day >= daySpawn.Count) return;
        foreach (Gen genAction in daySpawn[day].Data)
        {
            if (genAction.time < timeOfDay && _timeOfDay < genAction.time)
            {
                _timeOfDay = genAction.time;

                SpawnEnemyPackage(genAction.enemyPackage, genAction.zoneGroup, multiplier);

                // Criminal package: cùng mốc giờ với spawn enemy / item
                if (genAction.criminalPackage != null)
                {
                    foreach (CriminalPackageList.Entry slot in genAction.criminalPackage.entries)
                    {
                        if (slot == null || slot.package == null) continue;

                        if (CriminalSystem.Instance != null) CriminalSystem.Instance.Assign(slot.package, slot.amount);
                        else Debug.LogWarning("[DayNightCycle2D] Có criminalPackage nhưng scene thiếu CriminalSystem.");
                    }
                }

                SpawnItemPackage(genAction.itemPackage, genAction.zoneGroup);
            }
        }
    }

    // ── Thực thi task (host) ─────────────────────────────────────────────

    private void RunTask(DailyTask.Task task, int multiplier)
    {
        switch (task.type)
        {
            case DailyTaskType.Enemy:
                SpawnEnemyPackage(task.enemyPackage, task.zoneGroup, multiplier);
                break;

            case DailyTaskType.Item:
                SpawnItemPackage(task.itemPackage, task.zoneGroup);
                break;

            case DailyTaskType.SpawnNPC:
                SpawnCriminalNpcs(task);
                break;

            case DailyTaskType.MinorCase:
                RunMinorCase(task.minorCase);
                break;
        }
    }

    // ── Minor Case (host) ────────────────────────────────────────────────
    // Theo dõi tiến độ / hoàn thành / hết giờ do MinorCaseSystem lo; ở đây chỉ khởi động theo subType.

    private void RunMinorCase(MinorCaseData mc)
    {
        if (mc == null) { Debug.LogWarning("[DayNightCycle2D] Task MinorCase chưa gán Minor Case data."); return; }
        Debug.Log($"[DayNightCycle2D] Chạy Minor Case '{mc.CaseTitle}' ({mc.subType}) ngày {currentDay}.");

        switch (mc.subType)
        {
            case MinorCaseSubType.Pursuit:
                MinorCaseSystem.StartPursuit(mc);
                break;

            case MinorCaseSubType.Contraband:
                StartContraband(mc);
                break;

            case MinorCaseSubType.Brawl:
                MinorCaseSystem.StartBrawl(mc);
                break;

            case MinorCaseSubType.Vandalism:
                MinorCaseSystem.StartVandalism(mc);
                break;

            case MinorCaseSubType.AtmRobbery:
                MinorCaseSystem.StartAtmRobbery(mc);
                break;

            case MinorCaseSubType.Investigation:
                StartInvestigation(mc);
                break;

            case MinorCaseSubType.Obtain:
                Debug.LogWarning($"[DayNightCycle2D] Minor Case '{mc.CaseTitle}' (Obtain) không dùng trong DailyTask — NPC tự tạo khi người chơi chat \"Need any help?\" (cấu hình ở NpcData ▸ Side Quest).");
                break;
        }
    }

    /// <summary>Investigation: chọn một Item Zone (District hoặc zone group) làm khu vực điều tra rồi giao cho MinorCaseSystem.</summary>
    private void StartInvestigation(MinorCaseData mc)
    {
        List<Transform> zones;
        if (mc.district != DistrictType.Any)
        {
            District d = District.Find(mc.district);
            if (d == null) { Debug.LogWarning($"[DayNightCycle2D] Minor Case '{mc.CaseTitle}': không có District '{mc.district}' trong scene."); return; }
            zones = d.itemZones;
            if (zones == null || zones.Count == 0) { Debug.LogWarning($"[DayNightCycle2D] District '{d.DisplayName}' chưa có Item Zone nào (bấm + Item Zone ở inspector của khu)."); return; }
        }
        else
        {
            if (!ValidZoneGroup(mc.zoneGroup)) return;
            zones = zoneGroups[mc.zoneGroup].ItemZone;
            if (zones == null || zones.Count == 0) { Debug.LogWarning($"[DayNightCycle2D] zoneGroup {mc.zoneGroup} chưa có ItemZone."); return; }
        }

        Transform zone = zones[UnityEngine.Random.Range(0, zones.Count)];
        BoxCollider2D box = zone != null ? zone.GetComponent<BoxCollider2D>() : null;
        if (box == null) { Debug.LogWarning($"[DayNightCycle2D] Investigation '{mc.CaseTitle}': Item Zone '{(zone != null ? zone.name : "null")}' không có BoxCollider2D."); return; }

        MinorCaseSystem.StartInvestigation(mc, box);
    }

    /// <summary>Contraband: rải `amount` món hàng cấm ngẫu nhiên trong ItemZone của zone group rồi giao cho MinorCaseSystem theo dõi.</summary>
    private void StartContraband(MinorCaseData mc)
    {
        if (mc.contrabandGroup == null && mc.contrabandItem == null) { Debug.LogWarning($"[DayNightCycle2D] Minor Case '{mc.CaseTitle}' (Contraband) chưa gán Contraband Group."); return; }

        // Chọn khu → ItemZone của District; Any → ItemZone của zoneGroup nhập tay
        List<Transform> zones;
        if (mc.district != DistrictType.Any)
        {
            District d = District.Find(mc.district);
            if (d == null) { Debug.LogWarning($"[DayNightCycle2D] Minor Case '{mc.CaseTitle}': không có District '{mc.district}' trong scene."); return; }
            zones = d.itemZones;
            if (zones == null || zones.Count == 0) { Debug.LogWarning($"[DayNightCycle2D] District '{d.DisplayName}' chưa có Item Zone nào (bấm + Item Zone ở inspector của khu)."); return; }
        }
        else
        {
            if (!ValidZoneGroup(mc.zoneGroup)) return;
            zones = zoneGroups[mc.zoneGroup].ItemZone;
            if (zones == null || zones.Count == 0) { Debug.LogWarning($"[DayNightCycle2D] zoneGroup {mc.zoneGroup} chưa có ItemZone."); return; }
        }

        string info = mc.CaseTitle;
        if (info.Length > 60) info = info.Substring(0, 60);   // cùng giới hạn với CriminalSystem.SpawnClues

        var spawned = new List<NetworkId>();
        int count = mc.ScaledAmount(1);
        for (int i = 0; i < count; i++)
        {
            Transform zone = zones[UnityEngine.Random.Range(0, zones.Count)];
            BoxCollider2D box = zone != null ? zone.GetComponent<BoxCollider2D>() : null;
            if (box == null) { Debug.LogWarning($"[DayNightCycle2D] Contraband '{mc.CaseTitle}': Item Zone '{(zone != null ? zone.name : "null")}' không có BoxCollider2D."); continue; }

            // Bốc một món theo weight từ Contraband Group; group trống thì dùng item cố định (cũ)
            ItemInstance template = mc.contrabandGroup != null
                ? GetRandomWeightedItem<ItemInstance>(mc.contrabandGroup.Items)
                : new ItemInstance(mc.contrabandItem, 0, 1);
            if (template == null || template.itemRef == null) { Debug.LogWarning($"[DayNightCycle2D] Contraband '{mc.CaseTitle}': Contraband Group không có món hợp lệ (kiểm tra Item và Weight > 0)."); continue; }

            var inst = new ItemInstance(template) { caseInfo = info };
            if (inst.amount <= 0) inst.amount = 1;
            NetworkObject obj = GameManager.SpawnClueItem(inst, GetRandomPositionInBarrier(box, new Vector2(0.1f, 0.1f)));
            if (obj != null) spawned.Add(obj.Id);
            else Debug.LogWarning($"[DayNightCycle2D] Contraband '{mc.CaseTitle}': spawn '{inst.itemRef.name}' thất bại (xem lỗi GameManager phía trên, ví dụ thiếu prefab 'ItemObject' trong Resources).");
        }
        Debug.Log($"[DayNightCycle2D] Contraband '{mc.CaseTitle}' bắt đầu: spawn {spawned.Count}/{count} món.");

        MinorCaseSystem.StartContraband(mc, spawned);
    }

    private bool ValidZoneGroup(int zoneGroup)
    {
        if (zoneGroups != null && zoneGroup >= 0 && zoneGroup < zoneGroups.Length) return true;
        Debug.LogWarning($"[DayNightCycle2D] zoneGroup {zoneGroup} không tồn tại (có {(zoneGroups != null ? zoneGroups.Length : 0)} zone group).");
        return false;
    }

    private void SpawnEnemyPackage(EnemyPackage package, int zoneGroup, int multiplier)
    {
        if (package == null || !ValidZoneGroup(zoneGroup)) return;
        List<Transform> zones = zoneGroups[zoneGroup].EnemyZone;
        if (zones == null || zones.Count == 0) { Debug.LogWarning($"[DayNightCycle2D] zoneGroup {zoneGroup} chưa có EnemyZone."); return; }

        foreach (EnemyPackage.Entry enemyPackage in package.entries)
        {
            if (enemyPackage == null || enemyPackage.group == null) continue;
            for (int i = 0; i < enemyPackage.amount * multiplier; i++)
            {
                int randomPlace      = UnityEngine.Random.Range(0, zones.Count);
                EnemyData randomEnemy = GetRandomWeightedItem<EnemyData>(enemyPackage.group.groups);
                if (randomEnemy == null) continue;
                if ((randomEnemy.isBoss && GameManager.bossCount < 1) || !randomEnemy.isBoss)
                {
                    GameManager.SpawnEnemy(
                        randomEnemy.ID,
                        GetRandomPositionInBarrier(
                            zones[randomPlace].GetComponent<BoxCollider2D>(),
                            new Vector2(0.1f, 0.1f)
                        )
                    );
                }
            }
        }
    }

    private void SpawnItemPackage(ItemPackage package, int zoneGroup)
    {
        if (package == null || !ValidZoneGroup(zoneGroup)) return;
        List<Transform> zones = zoneGroups[zoneGroup].ItemZone;
        if (zones == null || zones.Count == 0) { Debug.LogWarning($"[DayNightCycle2D] zoneGroup {zoneGroup} chưa có ItemZone."); return; }

        foreach (ItemPackage.Entry itemPackage in package.entries)
        {
            if (itemPackage == null || itemPackage.group == null) continue;
            for (int i = 0; i < itemPackage.amount; i++)
            {
                int randomPlace         = UnityEngine.Random.Range(0, zones.Count);
                ItemInstance randomItem  = GetRandomWeightedItem<ItemInstance>(itemPackage.group.Items);
                if (randomItem == null) continue;
                GameManager.SpawnItem(
                    randomItem,
                    GetRandomPositionInBarrier(
                        zones[randomPlace].GetComponent<BoxCollider2D>(),
                        new Vector2(0.1f, 0.1f)
                    ),
                    quaternion.identity
                );
            }
        }
    }

    /// <summary>Task SpawnNPC: spawn `amount` NPC tội phạm. npcData có → override; không thì NpcSpawner random theo weight.</summary>
    private void SpawnCriminalNpcs(DailyTask.Task task)
    {
        if (NpcSpawner.Instance == null) { Debug.LogWarning("[DayNightCycle2D] Task SpawnNPC nhưng scene thiếu NpcSpawner."); return; }

        for (int i = 0; i < Mathf.Max(1, task.amount); i++)
            NpcSpawner.Instance.SpawnCriminal(task.npcData, task.npcZone, task.crime);
    }

    public override void Spawned()
    {
        timeScale = 1f;
        // Only the server resets the day/time counters on session start.
        if (Runner.IsServer)
        {
            currentDay = 1;
            LoopCount  = 1;
            MinorCaseSystem.Reset();
            MajorCaseSystem.Reset();
            hour       = 0;
            minute     = 0;
        }
    }

    void Update()
    {
        if (Runner == null) return;

        timeOfDay  += (24f / dayDuration) * Time.deltaTime * timeScale;
        DayDuration = dayDuration;
        MinorCaseSystem.Tick(Time.deltaTime);   // host: đếm giờ + kiểm tra tiến độ các vụ án nhỏ
        MajorCaseSystem.Tick(Time.deltaTime);   // host: đếm giờ + giữ cây vụ án lớn ổn định
        int cycle = CycleLength;
        int newLoop = (Mathf.Max(1, currentDay) - 1) / cycle + 1;
        if (newLoop != LoopCount)
        {
            LoopCount = newLoop;
            if (newLoop > 1) LoopCompleted?.Invoke(newLoop);
        }
        Generate(currentDay);

        if (timeOfDay >= 24f)
        {
            timeOfDay  = 0f;
            _timeOfDay = 0f;
            currentDay++;

            // Daily income theo uy tín (host)
            if (Runner.IsServer) ReputationSystem.PayDailyIncome(currentDay);
        }

        hour   = Mathf.FloorToInt(timeOfDay);
        minute = Mathf.FloorToInt((timeOfDay - hour) * 60f);

        float percent = timeOfDay / 24f;

        // Đổi màu ánh sáng
        globalLight.color     = lightColorOverTime.Evaluate(percent);
        globalLight.intensity = intensityOverTime.Evaluate(percent);

        UpdateLamps(percent);   // đèn tag Lighting: sáng dần khi trời tối
    }
}
