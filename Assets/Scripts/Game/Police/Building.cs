using Fusion;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Loại building. Thêm loại mới: thêm giá trị CUỐI enum (prefab / asset cũ đã serialize theo số).</summary>
public enum BuildingSubType
{
    Generic,   // building thường
    Camera,    // camera giám sát — Inspect: lấy băng ghi hình
    Vendor,    // máy bán hàng tự động
    Storage,   // kho
    ATM,       // cây ATM — mục tiêu của vụ AtmRobbery
    Dispenser  // máy phát item: interact 1 lần nhận một lượng item, rồi hồi lại sau một khoảng thời gian game
}

public enum DispenserRefillUnit { Hours, Days }

/// <summary>
/// Công trình của đội. Máu vô hạn (mặc định): không bao giờ sụp; MỖI sát thương nhận vào bị quy ra mất uy tín
/// (ReputationConfig.buildingDamagePerReputation). Có thể Inspect khi đang tham gia một vụ án nhỏ (Vandalism / AtmRobbery)
/// để lấy item liên quan. Tắt infiniteHealth = kiểu cũ (hết máu thì sụp, sụp hết = game over).
/// Prefab cần: NetworkObject + HealthSystem + Collider2D (+ NetworkTransform nếu muốn).
/// </summary>
[RequireComponent(typeof(HealthSystem))]
public class Building : NetworkBehaviour, IInteractable
{
    public static readonly List<Building> All = new List<Building>();
    public static bool EverRegistered { get; private set; }
    private static bool _gameOver;

    public static void ResetStatics() { All.Clear(); EverRegistered = false; _gameOver = false; }

    [Header("Info")]
    public string displayName = "Building";
    public BuildingSubType subType = BuildingSubType.Generic;
    [Tooltip("ID định danh building (vd cctv_bank). Node WorldObject của vụ án lớn có thể trỏ đúng building này bằng Building Id — dùng khi nhiều building cùng loại đặt gần nhau. Trống = chỉ nhận theo loại / zone")]
    public string buildingId = "";
    [Tooltip("Enemy/NPC tội phạm có thể chọn building này làm mục tiêu")]
    public bool targetable = true;
    public float interactRange = 3f;

    [Header("Máu vô hạn")]
    [Tooltip("Bật: building không bao giờ sụp. Máu được hồi ngay, còn sát thương nhận vào bị quy ra mất uy tín (xem ReputationConfig). " +
             "Tắt: kiểu cũ — hết máu thì sụp, mọi building sụp = game over")]
    public bool infiniteHealth = true;

    [Header("Nâng cấp")]
    public int maxLevel = 5;
    public int baseUpgradeCost = 100;
    public float costGrowth = 1.5f;
    public float healthPerLevel = 100f;
    public int armorPerLevel = 25;
    [Tooltip("Mỗi level giảm bớt sát thương nhận vào → mất ít uy tín hơn")]
    public int defensePerLevel = 1;

    [Header("Điều tra (Inspect) — chỉ hiện khi building đang tham gia một vụ án")]
    public KeyCode inspectKey = KeyCode.X;
    public float inspectHoldTime = 1f;

    [Header("Dispenser (chỉ khi Sub Type = Dispenser)")]
    [Tooltip("Item phát ra mỗi lần interact (bốc ngẫu nhiên theo weight; amount của từng ItemInstance là số lượng mỗi món). Muốn phát cố định: group chỉ có một món")]
    public ItemGroup dispenserItems;
    [Tooltip("Số lần bốc từ Dispenser Items mỗi lần interact")]
    [Min(1)] public int dispenserAmount = 1;
    [Tooltip("Đơn vị thời gian GAME để máy hồi lại sau khi đã lấy")]
    public DispenserRefillUnit dispenserRefillUnit = DispenserRefillUnit.Hours;
    [Tooltip("Sau khi lấy, máy cần chừng này (giờ hoặc ngày game) mới đầy lại")]
    [Min(0.1f)] public float dispenserRefillTime = 6f;
    public KeyCode dispenseKey = KeyCode.C;
    public float dispenseHoldTime = 0.5f;

    [Header("Khi sụp đổ (chỉ khi infiniteHealth = false)")]
    public SpriteRenderer[] sprites;
    public Color collapsedColor = new Color(0.25f, 0.25f, 0.25f, 1f);
    public Collider2D[] disableOnCollapse;

    [Header("Khi bị cướp (ATM)")]
    public Color robbedColor = new Color(1f, 0.6f, 0.35f, 1f);

    // Vị trí/góc xoay lúc spawn: Runner.Spawn(pos, rot) chỉ áp dụng trên host (trừ khi prefab có NetworkTransform),
    // nên lưu vào dữ liệu networked để client / người vào sau tự đặt building đúng chỗ thay vì ở (0,0).
    [Networked] private Vector2 SpawnPosition { get; set; }
    [Networked] private float SpawnRotationZ { get; set; }
    [Networked] private NetworkBool HasSpawnPose { get; set; }

    [Networked] public int Level { get; set; }
    [Networked] public NetworkBool Collapsed { get; set; }
    /// <summary>Building đang tham gia vụ án và còn item để Inspect (MinorCaseSystem đặt).</summary>
    [Networked] public NetworkBool Inspectable { get; set; }
    /// <summary>ATM đang bị cướp / vừa bị cướp trong vụ AtmRobbery (MinorCaseSystem đặt).</summary>
    [Networked] public NetworkBool Robbed { get; set; }
    /// <summary>Dispenser: mốc thời gian game (tính bằng phút từ đầu ngày 1) mà máy đầy lại. 0 = đang đầy.</summary>
    [Networked] public int DispenserReadyAt { get; set; }

    private HealthSystem health;
    private bool _collapsedVisual;
    private bool _robbedVisual;
    private Color[] _origColors;
    private InspectPrompt _inspectPrompt;
    private DispensePrompt _dispensePrompt;

    // Uy tín từ sát thương (host)
    private float _damageAccum;
    private float _flushTimer;
    private HealthSystem _lastAttacker;

    public bool IsAlive => !Collapsed && health != null && (infiniteHealth || health.CurrentHealth > 0f);

    public Vector2 Position => transform.position;

    private void Awake()
    {
        health = GetComponent<HealthSystem>();
        health.SetFaction(TargetMask.Building);
        health.Damaged += OnDamaged;

        if (sprites != null)
        {
            _origColors = new Color[sprites.Length];
            for (int i = 0; i < sprites.Length; i++) _origColors[i] = sprites[i] != null ? sprites[i].color : Color.white;
        }
    }

    /// <summary>Host: spawn building tại vị trí cho trước và đồng bộ vị trí đó cho mọi máy. Dùng thay cho runner.Spawn trực tiếp.</summary>
    public static NetworkObject SpawnAt(NetworkRunner runner, GameObject prefab, Vector2 position, Quaternion rotation)
    {
        return runner.Spawn(prefab, position, rotation, null, (r, obj) =>
        {
            Building bd = obj.GetComponent<Building>();
            if (bd == null) return;
            bd.SpawnPosition = position;
            bd.SpawnRotationZ = rotation.eulerAngles.z;
            bd.HasSpawnPose = true;
        });
    }

    public override void Spawned()
    {
        if (HasSpawnPose)
            transform.SetPositionAndRotation(new Vector3(SpawnPosition.x, SpawnPosition.y, transform.position.z),
                                             Quaternion.Euler(0f, 0f, SpawnRotationZ));
        if (!All.Contains(this)) All.Add(this);
        EverRegistered = true;
        InteractionSystem.Register(this);
        _inspectPrompt = new InspectPrompt(this);
        PromptSystem.Register(_inspectPrompt);
        _dispensePrompt = new DispensePrompt(this);
        PromptSystem.Register(_dispensePrompt);
        SetupGlow();

        if (Object.HasStateAuthority && !HostMigrationManager.IsResuming) ApplyLevelStats();
    }

    // ── Highlight (vòng sáng khi tới gần / là mục tiêu prompt gần nhất) ─────────
    private PromptGlow _glow;

    /// <summary>Tạo vòng sáng dùng chung cho mọi prompt của building (nâng cấp / Inspect / Dispense), cỡ theo sprite để bao trọn building.</summary>
    private void SetupGlow()
    {
        if (_glow != null) return;
        _glow = PromptGlow.Ensure(gameObject);

        float size = 0f;
        if (sprites != null)
            foreach (SpriteRenderer sr in sprites)
                if (sr != null) size = Mathf.Max(size, sr.bounds.size.x, sr.bounds.size.y);
        if (size > 0f) _glow.diameter = Mathf.Max(_glow.diameter, size * 1.1f);
    }

    private void SetHighlight(bool on)
    {
        if (_glow == null) SetupGlow();
        _glow.SetVisible(on);
    }

    public override void Despawned(NetworkRunner runner, bool hasState) { Cleanup(); }

    private void OnDestroy()
    {
        if (health != null) health.Damaged -= OnDamaged;
        Cleanup();
    }

    private void Cleanup()
    {
        All.Remove(this);
        InteractionSystem.Unregister(this);
        if (_inspectPrompt != null) PromptSystem.Unregister(_inspectPrompt);
        if (_dispensePrompt != null) PromptSystem.Unregister(_dispensePrompt);
    }

    private void ApplyLevelStats()
    {
        health.SetBaseArmor(armorPerLevel * Level);
        health.SetBaseDefense(defensePerLevel * Level);
        health.calculateArmor(new List<ItemInstance>(), null);
    }

    // ── Sát thương → uy tín (host) ──────────────────────────────────────────
    private void OnDamaged(HealthSystem self, DamageInfo info)
    {
        if (!infiniteHealth || Collapsed || info.amount <= 0f) return;
        _damageAccum += info.amount;
        if (info.attacker != null) _lastAttacker = info.attacker;
    }

    private void FlushDamagePenalty()
    {
        _flushTimer -= Runner.DeltaTime;
        if (_flushTimer > 0f) return;

        var cfg = ReputationSystem.Config;
        _flushTimer = Mathf.Max(0.1f, cfg.buildingPenaltyInterval);

        float per = Mathf.Max(0.01f, cfg.buildingDamagePerReputation);
        int points = Mathf.FloorToInt(_damageAccum / per);
        if (points <= 0) return;

        _damageAccum -= points * per;
        if (cfg.buildingMaxPenaltyPerInterval > 0) points = Mathf.Min(points, cfg.buildingMaxPenaltyPerInterval);

        Component source = _lastAttacker;   // người chơi gây ra thì áp hệ số uy tín của class
        _lastAttacker = null;
        ReputationSystem.Add(-points, $"{displayName} was damaged", source);
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || Collapsed) return;

        if (infiniteHealth)
        {
            float max = health.MaxHealth;
            if (max > 0f && health.CurrentHealth < max) health.SetHealth(Mathf.CeilToInt(max));
            FlushDamagePenalty();
            return;
        }

        if (health.CurrentHealth <= 0f) Collapse();
    }

    private void Collapse()
    {
        Collapsed = true;
        GameManager.Instance?.NotifyAll($"{displayName} has collapsed!");
        CheckGameOver();
    }

    /// <summary>Admin/test: ép sụp (kể cả khi máu vô hạn) để thử game over.</summary>
    public void AdminCollapse()
    {
        if (!Object.HasStateAuthority || Collapsed) return;
        Collapse();
    }

    private void Update()
    {
        if (Collapsed && !_collapsedVisual)
        {
            _collapsedVisual = true;
            if (sprites != null) foreach (var sr in sprites) if (sr != null) sr.color = collapsedColor;
            if (disableOnCollapse != null) foreach (var c in disableOnCollapse) if (c != null) c.enabled = false;
        }

        if (!Collapsed && Robbed != _robbedVisual)
        {
            _robbedVisual = Robbed;
            if (sprites != null)
                for (int i = 0; i < sprites.Length; i++)
                    if (sprites[i] != null) sprites[i].color = _robbedVisual ? robbedColor : (_origColors != null ? _origColors[i] : Color.white);
        }
    }

    // Host: game over khi không còn building nào đứng vững
    private static void CheckGameOver()
    {
        if (_gameOver || !EverRegistered) return;
        if (GameManager.Instance == null || !GameManager.Instance.buildingsCollapseEndsGame) return;   // mặc định: chỉ thua khi uy tín cực thấp hoặc cả đội gục
        for (int i = 0; i < All.Count; i++)
            if (All[i] != null && !All[i].Collapsed) return;

        _gameOver = true;
        if (GameManager.Instance != null) GameManager.Instance.TriggerGameOver();
    }

    /// <summary>Building còn sống gần nhất mà enemy/NPC có thể nhắm.</summary>
    public static Building FindNearestTarget(Vector2 from, float maxDistance = float.MaxValue)
    {
        Building best = null;
        float bestDist = maxDistance;
        for (int i = 0; i < All.Count; i++)
        {
            Building b = All[i];
            if (b == null || !b.targetable || !b.IsAlive) continue;
            float d = Vector2.Distance(from, b.transform.position);
            if (d < bestDist) { bestDist = d; best = b; }
        }
        return best;
    }

    // ── Trạng thái do vụ án đặt (host) ──────────────────────────────────────
    public void SetInspectable(bool value) { if (Object != null && Object.HasStateAuthority) Inspectable = value; }
    public void SetRobbed(bool value)      { if (Object != null && Object.HasStateAuthority) Robbed = value; }

    /// <summary>Host: spawn một item ngoài thế giới cạnh building (người chơi nhặt như item thường).</summary>
    public NetworkObject DropItem(ItemInstance inst)
    {
        if (!Object.HasStateAuthority || inst == null) return null;
        Vector2 p = (Vector2)transform.position + Vector2.down * 1.2f + Random.insideUnitCircle * 1.0f;
        return GameManager.SpawnClueItem(inst, p);
    }

    // ── Nâng cấp / tương tác ────────────────────────────────────────────────
    public int UpgradeCost => Mathf.RoundToInt(baseUpgradeCost * Mathf.Pow(costGrowth, Level));

    public NetworkId InteractId => Object.Id;
    public Transform InteractPoint => transform;
    public float InteractRange => interactRange;

    public bool CanInspect(Player player) => player != null && !player.fallen && !Collapsed && Inspectable;

    public bool CanInteract(Player player, InteractAction action)
    {
        if (action == InteractAction.Primary) return true;
        if (action == InteractAction.Inspect) return CanInspect(player);
        if (action == InteractAction.Dispense) return subType == BuildingSubType.Dispenser && !Collapsed && player != null && !player.fallen;
        return false;
    }

    public string InspectVerb
    {
        get
        {
            switch (subType)
            {
                case BuildingSubType.Camera:  return "Review footage of";
                case BuildingSubType.Vendor:  return "Check";
                case BuildingSubType.Storage: return "Search";
                case BuildingSubType.ATM:     return "Examine";
                default:                      return "Inspect";
            }
        }
    }

    // ── Dispenser ───────────────────────────────────────────────────────────
    /// <summary>Thời gian game hiện tại, tính bằng phút từ đầu ngày 1 (mọi máy đều có).</summary>
    private static int NowMinutes => (Mathf.Max(1, DayNightCycle2D.currentDay) - 1) * 1440 + DayNightCycle2D.hour * 60 + DayNightCycle2D.minute;

    private int RefillMinutes => Mathf.Max(1, Mathf.RoundToInt(dispenserRefillTime * (dispenserRefillUnit == DispenserRefillUnit.Days ? 1440f : 60f)));

    public bool IsDispenser => subType == BuildingSubType.Dispenser;

    /// <summary>Số phút game còn lại tới khi máy đầy lại (0 = sẵn sàng).</summary>
    public int DispenserMinutesLeft => !IsDispenser ? 0 : Mathf.Max(0, DispenserReadyAt - NowMinutes);

    public bool DispenserReady => DispenserMinutesLeft <= 0;

    private static string FormatMinutes(int minutes)
    {
        minutes = Mathf.Max(1, minutes);
        int d = minutes / 1440, h = (minutes % 1440) / 60, m = minutes % 60;
        if (d > 0) return h > 0 ? $"{d}d {h}h" : $"{d}d";
        if (h > 0) return m > 0 ? $"{h}h {m}m" : $"{h}h";
        return $"{m}m";
    }

    private void Dispense(Player player)
    {
        if (!IsDispenser) return;

        int left = DispenserMinutesLeft;
        if (left > 0) { player.Rpc_Toast($"{displayName} is refilling — {FormatMinutes(left)} left."); return; }
        if (!MinorCaseSystem.HasValidItems(dispenserItems)) { player.Rpc_Toast($"{displayName} is empty."); return; }

        var names = new List<string>();
        for (int i = 0, n = Mathf.Max(1, dispenserAmount); i < n; i++)
        {
            ItemInstance inst = MinorCaseSystem.RollItem(dispenserItems, "");
            if (inst == null) break;
            string label = inst.amount > 1 ? $"{inst.itemRef.itemName} x{inst.amount}" : inst.itemRef.itemName;
            if (DropItem(inst) != null) names.Add(label);
        }

        if (names.Count == 0) { player.Rpc_Toast($"{displayName} is empty."); return; }

        DispenserReadyAt = NowMinutes + RefillMinutes;
        player.Rpc_Toast($"{displayName}: {string.Join(", ", names)}. Refills in {FormatMinutes(RefillMinutes)}.");
    }

    public string GetPrompt(Player player)
    {
        if (Collapsed) return $"{displayName} — destroyed";
        string status = Robbed ? " — ROBBED" : "";
        if (IsDispenser) status += DispenserReady ? " — READY" : $" — refills in {FormatMinutes(DispenserMinutesLeft)}";
        if (Level >= maxLevel) return $"{displayName} Lv{Level} (max){status}";
        return $"[{InteractionSystem.KeyPrimary}] Upgrade {displayName} Lv{Level} → Lv{Level + 1}  (${UpgradeCost}){status}";
    }

    /// <summary>Admin/test: nâng cấp miễn phí.</summary>
    public void AdminUpgrade()
    {
        if (!Object.HasStateAuthority || Collapsed || Level >= maxLevel) return;
        Level++;
        health.AddMaxHP(healthPerLevel);
        health.Heal((int)healthPerLevel);
        ApplyLevelStats();
    }

    public void Interact(Player player, InteractAction action)
    {
        if (!Object.HasStateAuthority || Collapsed) return;

        if (action == InteractAction.Inspect)
        {
            if (CanInspect(player))
            {
                MinorCaseSystem.OnBuildingInspected(this, player);
                MajorCaseSystem.OnBuildingInspected(this, player);
            }
            return;
        }

        if (action == InteractAction.Dispense)
        {
            if (CanInteract(player, action)) Dispense(player);
            return;
        }

        if (Level >= maxLevel) { player.Rpc_Toast($"{displayName} is at max level."); return; }

        int cost = UpgradeCost;
        if (player.cash < cost) { player.Rpc_Toast($"Not enough cash (${cost} needed)."); return; }

        player.UpdateCash(player.cash - cost);
        Level++;

        health.AddMaxHP(healthPerLevel);
        health.Heal((int)healthPerLevel);
        ApplyLevelStats();

        player.Rpc_Toast($"{displayName} upgraded to Lv{Level}.");
    }

    // ── Prompt Dispenser: sẵn sàng → nhận item; đang hồi → hiện thời gian còn lại ──
    private class DispensePrompt : IPromptSource
    {
        private readonly Building _b;
        public DispensePrompt(Building b) { _b = b; }
        private bool Dead => _b == null;

        public Transform PromptPoint => Dead ? null : _b.transform;
        public float PromptRange => Dead ? 0f : _b.interactRange;
        public string PromptGroup => "building";

        public bool TryGetPrompt(Player player, out PromptInfo info)
        {
            info = default;
            if (Dead || !_b.CanInteract(player, InteractAction.Dispense)) return false;

            int left = _b.DispenserMinutesLeft;
            info = new PromptInfo
            {
                key = _b.dispenseKey,
                text = left <= 0 ? $"Take from {_b.displayName}" : $"{_b.displayName} refilling — {FormatMinutes(left)} left",
                holdTime = left <= 0 ? _b.dispenseHoldTime : 0f
            };
            return true;
        }

        public void OnPromptTriggered(Player player)
        {
            if (!Dead && player != null) player.RequestInteract(_b.InteractId, InteractAction.Dispense);
        }

        public void OnPromptNear(bool near) { }
        public void OnPromptHighlight(bool on) { if (!Dead) _b.SetHighlight(on); }
    }

    // ── Prompt Inspect (cùng nhóm "building" với prompt nâng cấp) ───────────
    private class InspectPrompt : IPromptSource
    {
        private readonly Building _b;
        public InspectPrompt(Building b) { _b = b; }
        private bool Dead => _b == null;

        public Transform PromptPoint => Dead ? null : _b.transform;
        public float PromptRange => Dead ? 0f : _b.interactRange;
        public string PromptGroup => "building";

        public bool TryGetPrompt(Player player, out PromptInfo info)
        {
            info = default;
            if (Dead || !_b.CanInspect(player)) return false;
            info = new PromptInfo { key = _b.inspectKey, text = $"{_b.InspectVerb} {_b.displayName}", holdTime = _b.inspectHoldTime };
            return true;
        }

        public void OnPromptTriggered(Player player)
        {
            if (!Dead && player != null) player.RequestInteract(_b.InteractId, InteractAction.Inspect);
        }

        public void OnPromptNear(bool near) { }
        public void OnPromptHighlight(bool on) { if (!Dead) _b.SetHighlight(on); }
    }
}
