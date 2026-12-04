using UnityEngine;
using System.Collections.Generic;
using Fusion;

/// <summary>Thông tin một lần bị đánh — đi kèm theo projectile/hitbox từ người tấn công.</summary>
public struct DamageInfo
{
    public HealthSystem attacker;        // có thể null (DoT, môi trường)
    public TargetMask attackerFaction;
    public float amount;
    public Vector2 direction;
    public float moraleDamage;           // độ gan dạ nạn nhân bị mất (đã nhân hệ số class người bắn)
    public float aggro;                  // mức kích động/thu hút chú ý (đã nhân hệ số class người bắn)
}

[RequireComponent(typeof(SpriteRenderer))]
public class HealthSystem : NetworkBehaviour
{
    [Header("Health Settings")]
    [SerializeField] private float _maxHealthDefault = 100;
    [SerializeField] private bool _destroyOnDeath = true;

    [Header("Faction (Police Simulation)")]
    [Tooltip("Thực thể này thuộc nhóm nào. None = tự suy ra: nằm dưới Players → Player, dưới Enemies → Enemy, còn lại → Object")]
    [SerializeField] private TargetMask _faction = TargetMask.None;
    [Tooltip("Mặc định thực thể này tấn công nhóm nào khi vũ khí/đòn đánh không tự chỉ định. None = Player→Enemy, Enemy→Player, còn lại → tất cả trừ phe mình")]
    [SerializeField] private TargetMask _hostileTo = TargetMask.None;

    [Header("Armor Settings")]
    [SerializeField] private float _maxArmorDefault = 0f;

    [Header("Visual Feedback")]
    [SerializeField] private Color _damageColor = Color.red;
    [SerializeField] private Color _healColor   = Color.green;

    // ── Networked state ──────────────────────────────────────────────────────
    // Fusion replicates these to all clients automatically — no manual RPC needed.
    [Networked] public float CurrentHealth  { get; set; }
    [Networked] public float MaxHealth      { get; set; }
    [Networked] public float CurrentArmor   { get; set; }
    [Networked] public float MaxArmor       { get; set; }

    // ── Local-only fields ────────────────────────────────────────────────────
    public float _defense      = 0f;
    public float baseArmor     = 50f;
    public float baseDefense   = 0f;
    public float baseRegenArmor = 0f;
    public float speedBonus    = 0f;
    public float damageBonus   = 0f;
    public float defenseBonus  = 0f;

    // ── Modifier (passive của item đang mặc/cầm + buff/debuff có thời hạn) ───
    // Mọi Modify có key bất kỳ (trừ HP/MP/AP/Cash) đều được cộng dồn vào đây; script nào cũng đọc được bằng
    // GetValue("key", giáTrịGốc). Ví dụ: speed = health.GetValue("SpeedBoost", speed);
    //
    // _equipModifiers: mọi máy tự tính trong calculateArmor (trang bị được đồng bộ bằng RPC).
    // _timedModifiers: chỉ host tính (chỉ host chạy timer của effect).
    // Client chỉ biết chính xác phần timed của key đã đăng ký replicate (RegisterReplicated) — xem bên dưới.
    private readonly ModifierSet _equipModifiers = new ModifierSet();
    private readonly ModifierSet _timedModifiers = new ModifierSet();
    private float _itemMaxArmor, _itemRegenArmor, _itemDefense;   // tổng chỉ số giáp từ item, TRƯỚC khi áp modifier

    /// <summary>Phần MaxHealth đang được cộng thêm bởi modifier (để tách ra khỏi MaxHealth gốc + nâng cấp vĩnh viễn).</summary>
    [Networked] public float MaxHealthBonus { get; set; }

    // ── Replicate key số qua mạng ────────────────────────────────────────────
    public const int ReplicatedCapacity = 8;

    public struct ReplicatedModifier : INetworkStruct
    {
        public int keyHash;   // 0 = ô trống
        public float flat;
        public float pct;
    }

    [Networked, Capacity(ReplicatedCapacity)]
    private NetworkArray<ReplicatedModifier> ReplicatedModifiers => default;

    private static readonly List<string> replicatedKeys = new List<string>();

    /// <summary>
    /// Đăng ký key số mà CLIENT cũng cần đọc đúng (vd. tốc độ di chuyển — client dự đoán chuyển động).
    /// Host sẽ replicate tổng flat/percent của key đó. Gọi ở mọi máy (vd. trong Awake/static ctor), tối đa
    /// ReplicatedCapacity key. Key chỉ host đọc (sát thương, giáp, hồi mana...) thì KHÔNG cần đăng ký.
    /// Chỉ hỗ trợ Modify số (Int/Float); Bool/String không được replicate.
    /// </summary>
    public static void RegisterReplicated(params string[] keys)
    {
        foreach (string key in keys)
        {
            if (string.IsNullOrEmpty(key)) continue;
            if (replicatedKeys.Exists(k => string.Equals(k, key, System.StringComparison.OrdinalIgnoreCase))) continue;
            if (replicatedKeys.Count >= ReplicatedCapacity)
            {
                Debug.LogWarning($"[HealthSystem] Hết chỗ replicate (tối đa {ReplicatedCapacity}), bỏ qua key '{key}'. Tăng ReplicatedCapacity nếu cần.");
                return;
            }
            replicatedKeys.Add(key);
        }
    }

    static HealthSystem()
    {
        RegisterReplicated(ModifyKeys.SpeedBoost, ModifyKeys.MaxMP);   // Player cần ở cả host lẫn client
    }

    private bool StatAuthority => Object != null && Object.IsValid && Object.HasStateAuthority;

    private bool IsReplicatedKey(string key)
    {
        for (int i = 0; i < replicatedKeys.Count; i++)
            if (string.Equals(replicatedKeys[i], key, System.StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private NumericBonus GetNumeric(string key)
    {
        // Key đã đăng ký replicate: mọi máy (kể cả host) đọc giá trị host đã ghi → host và client luôn khớp nhau
        if (Object != null && Object.IsValid && IsReplicatedKey(key))
        {
            int hash = ModifyKeys.Hash(key);
            for (int i = 0; i < ReplicatedCapacity; i++)
            {
                ReplicatedModifier slot = ReplicatedModifiers.Get(i);
                if (slot.keyHash == hash) return new NumericBonus(slot.flat, slot.pct);
            }
            return default;
        }
        return _equipModifiers.Get(key).numeric + _timedModifiers.Get(key).numeric;
    }

    // ── GetValue: giá trị cuối = giá trị gốc + mọi modifier của key ─────────

    /// <summary>Số thực: (gốc + tổng Flat) × (1 + tổng Percent). Không có modifier thì trả về đúng baseValue.</summary>
    public float GetValue(string key, float baseValue) => GetNumeric(key).Apply(baseValue);

    /// <summary>Số nguyên: như bản float rồi làm tròn.</summary>
    public int GetValue(string key, int baseValue) => Mathf.RoundToInt(GetNumeric(key).Apply(baseValue));

    /// <summary>Bool: true nếu gốc là true HOẶC có Modify Bool nào của key này bằng true. (Không replicate, chỉ đúng trên host + phần item.)</summary>
    public bool GetValue(string key, bool baseValue)
    {
        ModifierEntry e = _equipModifiers.Get(key);
        ModifierEntry t = _timedModifiers.Get(key);
        return baseValue || (e.hasBool && e.boolValue) || (t.hasBool && t.boolValue);
    }

    /// <summary>String: Modify String của key thắng (buff có thời hạn ưu tiên hơn item), không có thì trả về baseValue.</summary>
    public string GetValue(string key, string baseValue)
    {
        ModifierEntry t = _timedModifiers.Get(key);
        if (t.hasString) return t.stringValue;
        ModifierEntry e = _equipModifiers.Get(key);
        return e.hasString ? e.stringValue : baseValue;
    }

    /// <summary>Có modifier nào đang tác động lên key này không.</summary>
    public bool HasModifier(string key) => _equipModifiers.Has(key) || _timedModifiers.Has(key);

    public string deathAnim = "";
    public List<AudioSource> hurt;
    public List<AudioSource> heal;

    private Color hitColor = Color.white;
    private List<SpriteRenderer> parts            = new List<SpriteRenderer>();
    private List<Transform>      renderedPart      = new List<Transform>();
    private List<Color>          partOriginalColor = new List<Color>();
    private SpriteRenderer       _spriteRenderer;

    private bool  isDamaged = false;
    private float timer     = 0f;
    private float duration  = 0.2f;
    private float armorCD   = 0f;
    private float _armorGain = 0f;

    [Tooltip("Model: nơi chứa sprite để nhấp nháy đỏ/xanh khi trúng đòn/hồi máu (glow hit)")]
    [SerializeField] private Transform model;
    [Tooltip("Container (Transform) chứa particle của effect. Trống = dùng Model. Nên tách riêng khỏi Model để particle không bị tính vào glow hit")]
    [SerializeField] private Transform effectParticleContainer;

    private List<DamageEffect> effects = new List<DamageEffect>();

    // ── Faction / targeting ──────────────────────────────────────────────────

    /// <summary>Mọi HealthSystem đang sống — để AI/vũ khí tìm mục tiêu theo TargetMask.</summary>
    public static readonly List<HealthSystem> All = new List<HealthSystem>();

    public TargetMask Faction
    {
        get
        {
            if (_faction != TargetMask.None) return _faction;
            if (Game.g_players != null && transform.IsChildOf(Game.g_players.transform)) return TargetMask.Player;
            if (Game.g_enemies != null && transform.IsChildOf(Game.g_enemies.transform)) return TargetMask.Enemy;
            return TargetMask.Object;
        }
    }

    public TargetMask HostileTo
    {
        get
        {
            if (_hostileTo != TargetMask.None) return _hostileTo;
            TargetMask f = Faction;
            // Police Simulation: người chơi có thể đánh trúng cả NPC (đánh nhầm dân thường → trừ uy tín)
            if (f == TargetMask.Player) return TargetMask.Enemy | TargetMask.Civilian | TargetMask.Suspect;
            if (f == TargetMask.Enemy)  return TargetMask.Player | TargetMask.Civilian | TargetMask.Building;
            return TargetMask.All & ~f;
        }
    }

    /// <summary>Chạy trên MỌI máy khi thực thể bị trúng đòn (cùng lúc với hiệu ứng nháy đỏ) — dùng cho animation "Hit".</summary>
    public event System.Action HitVisual;

    // ── Sự kiện bị đánh (chỉ chạy trên state authority/host) ────────────────
    public event System.Action<HealthSystem, DamageInfo> Damaged;
    public HealthSystem LastAttacker { get; private set; }

    private void NotifyDamaged(HealthSystem attacker, float amount, Vector2 direction, float moraleDamage, float aggro)
    {
        if (attacker != null) LastAttacker = attacker;
        Damaged?.Invoke(this, new DamageInfo
        {
            attacker = attacker,
            attackerFaction = attacker != null ? attacker.Faction : TargetMask.None,
            amount = amount,
            direction = direction,
            moraleDamage = moraleDamage,
            aggro = aggro
        });
    }

    public void SetFaction(TargetMask faction) { _faction = faction; }
    public void SetHostileTo(TargetMask mask)  { _hostileTo = mask; }

    public bool IsTargetedBy(TargetMask mask) => (mask & Faction) != 0;

    /// <summary>Tìm HealthSystem gần nhất thuộc nhóm `mask`, còn sống, không bị tường chắn.</summary>
    public static HealthSystem FindNearest(Vector2 from, TargetMask mask, float maxDistance,
                                           LayerMask obstacleMask, Transform ignore = null)
    {
        HealthSystem best = null;
        float bestDist = maxDistance;

        for (int i = 0; i < All.Count; i++)
        {
            HealthSystem h = All[i];
            if (h == null || h.CurrentHealth <= 0f || !h.IsTargetedBy(mask)) continue;
            if (ignore != null && h.transform.IsChildOf(ignore)) continue;

            Vector2 p = h.transform.position;
            float d = Vector2.Distance(from, p);
            if (d >= bestDist) continue;

            if (obstacleMask.value != 0 && Physics2D.Linecast(from, p, obstacleMask).collider != null) continue;

            best = h;
            bestDist = d;
        }
        return best;
    }

    // ── Unity lifecycle ──────────────────────────────────────────────────────

    private void OnDestroy() { All.Remove(this); }

    public override void Despawned(NetworkRunner runner, bool hasState) { All.Remove(this); }

    private void Awake()
    {
        Transform root = transform;
        if (model != null) root = model;

        SpriteRenderer[] spriteRenderers = root.GetComponentsInChildren<SpriteRenderer>(true);

        foreach (SpriteRenderer sr in spriteRenderers)
        {
            renderedPart.Add(sr.transform);
            parts.Add(sr);
            partOriginalColor.Add(sr.color);
        }
    }

    public override void Spawned()
    {
        if (!All.Contains(this)) All.Add(this);

        // Khởi tạo networked values trên server; clients nhận qua replication.
        // Bỏ qua khi resume sau host migration (máu đã được copy từ snapshot).
        if (Object.HasStateAuthority && !HostMigrationManager.IsResuming)
        {
            MaxHealthBonus = 0f;
            MaxHealth   = _maxHealthDefault;
            CurrentHealth = MaxHealth;
            MaxArmor    = _maxArmorDefault;
            CurrentArmor = 0f;
        }
    }

    private void Update()
    {
        if (Runner == null) return;

        TickEffectParticles();

        // Flash effect timer
        if (isDamaged)
        {
            timer += Time.deltaTime;
            float t = Mathf.Clamp01(timer / duration);

            for (int i = parts.Count - 1; i >= 0; i--)
            {
                if (parts[i] == null)
                {
                    parts.RemoveAt(i);
                    if (i < renderedPart.Count) renderedPart.RemoveAt(i);
                    if (i < partOriginalColor.Count) partOriginalColor.RemoveAt(i);
                    continue;
                }

                Color origColor = (i < partOriginalColor.Count) ? partOriginalColor[i] : Color.white;
                parts[i].color = Color.Lerp(hitColor, origColor, t);
            }

            if (timer >= duration)
            {
                timer = 0f;
                isDamaged = false;
            }
        }

        // Armor regen — only server mutates state
        if (!Object.HasStateAuthority) return;

        armorCD += Time.deltaTime;
        if (CurrentArmor < MaxArmor && armorCD >= 0f)
        {
            armorCD -= 2f;
            AddArmor((int)_armorGain);
        }

        // Damage-over-time effects
        bool statEffectExpired = false;
        if (effects.Count > 0)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i].lifeTime <= 0f) { effects[i].lifeTime = 0f; continue; }

                effects[i].timer += Time.deltaTime;
                if (effects[i].timer >= effects[i].tick)
                {
                    float amount = Mathf.Floor(effects[i].timer / effects[i].tick);
                    ApplyEffectTick(effects[i], amount);
                    effects[i].timer    -= amount * effects[i].tick;
                    effects[i].lifeTime -= amount * effects[i].tick;

                    // Buff/debuff stat hết hạn → tính lại stat. Hết hạn được kiểm tra theo mỗi tick của effect
                    if (effects[i].lifeTime <= 0f && effects[i].HasPassiveModifiers) statEffectExpired = true;
                }
            }
        }

        if (statEffectExpired) RefreshStats();

        TickEquipPassives();
    }

    /// <summary>Áp các Modify HP/MP của một effect cho `amount` tick (dùng chung cho effect có thời hạn và passive của item).</summary>
    private void ApplyEffectTick(DamageEffect effect, float amount)
    {
        foreach (Modify mod in effect.effects)
        {
            switch (mod.modify_ID)
            {
                case "HP":
                    if (mod.modify_IntValue > 0) TakeDamage((int)(mod.modify_IntValue * amount));
                    else Heal((int)((0 - mod.modify_IntValue) * amount));
                    break;
                case "MP":
                    Player player = transform.GetComponent<Player>();
                    if (player != null)
                    {
                        if (mod.modify_IntValue > 0) player.LoseMana(amount * mod.modify_IntValue);
                        else player.GainMana(amount * (0 - mod.modify_IntValue));
                    }
                    break;
            }
        }
    }

    // ── Passive DamageEffect của item đang mặc/cầm ──────────────────────────
    // Item.passiveDamageEffects được tự gán (addEffect) y như effect của consumable/damage, và gán lại
    // mỗi Item.passiveRefreshTime giây để làm mới thời gian (lifeTime). Tháo item KHÔNG xoá effect:
    // nó tự hết theo lifeTime. Vì vậy lifeTime nên lớn hơn passiveRefreshTime để không bị hở.
    // Chỉ host chạy (Update đã return sớm với client).
    private class EquipPassive { public Item item; public float timer; }
    private readonly Dictionary<string, EquipPassive> _equipPassives = new Dictionary<string, EquipPassive>();
    private readonly List<string> _equipPassiveKeys = new List<string>();
    private const float MinPassiveRefresh = 0.1f;

    private void CollectEquipItem(Item item, HashSet<string> seenKeys)
    {
        _equipModifiers.AddRange(item.passiveEffects);

        if (item.passiveDamageEffects == null || item.passiveDamageEffects.Count == 0) return;

        string key = item.itemID;
        while (seenKeys.Contains(key)) key += "'";               // cùng loại item mặc 2 nơi: mỗi bản có nhịp riêng
        seenKeys.Add(key);

        // Item mới trang bị: timer = refresh time để gán effect ngay ở frame kế tiếp; item cũ giữ nguyên nhịp
        if (!_equipPassives.TryGetValue(key, out EquipPassive ep))
            _equipPassives[key] = ep = new EquipPassive { item = item, timer = Mathf.Max(MinPassiveRefresh, item.passiveRefreshTime) };
        ep.item = item;
    }

    private void FinishEquipPassives(HashSet<string> seenKeys)
    {
        // Item đã tháo: bỏ nhịp refresh (effect đã gán vẫn chạy tới khi hết lifeTime)
        _equipPassiveKeys.Clear();
        foreach (string k in _equipPassives.Keys) if (!seenKeys.Contains(k)) _equipPassiveKeys.Add(k);
        foreach (string k in _equipPassiveKeys) _equipPassives.Remove(k);
    }

    private void TickEquipPassives()
    {
        if (_equipPassives.Count == 0 || CurrentHealth <= 0f) return;

        foreach (EquipPassive ep in _equipPassives.Values)
        {
            float refresh = Mathf.Max(MinPassiveRefresh, ep.item.passiveRefreshTime);
            ep.timer += Time.deltaTime;
            if (ep.timer < refresh) continue;
            ep.timer = 0f;

            List<DamageEffect> list = ep.item.passiveDamageEffects;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null) addEffect(list[i], true);   // true = làm mới effect cùng ID đang chạy thay vì cộng thêm
        }
    }

    // ── Public API (gọi từ server/host) ─────────────────────────────────────

    public void TakeDamage(int damage, HealthSystem attacker = null, Vector2 direction = default,
                           float moraleDamage = 0f, float aggro = 1f)
    {
        if (!Object.HasStateAuthority) return;

        float damageDeal = damage;
        if (damageDeal > 0) damageDeal = Mathf.Max(1, damage - _defense);

        if (damage > 0 && CurrentHealth > 0f) NotifyDamaged(attacker, damageDeal, direction, moraleDamage, aggro);

        armorCD = -10f;
        if (CurrentArmor > 0 && damage > 0)
        {
            if (CurrentArmor > damageDeal) { CurrentArmor -= damageDeal; return; }
            else { damageDeal -= CurrentArmor; CurrentArmor = 0f; }
        }

        if (CurrentHealth <= 0) return;

        if (damage > 0)
        {
            Rpc_FlashEffect();
            GameManager.Instance.ShowDamage(transform.position, (int)damageDeal);
        }
        else if (damage < 0)
        {
            Rpc_FlashEffectHeal();
            GameManager.Instance.ShowHeal(transform.position, (int)-damageDeal);
        }

        CurrentHealth = Mathf.Clamp(CurrentHealth - damageDeal, 0, MaxHealth);
    }

    public void Heal(int amount)
    {
        if (!Object.HasStateAuthority) return;
        CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
        Rpc_FlashEffectHeal();
        GameManager.Instance.ShowHeal(transform.position, amount);
    }

    public void AddMaxHP(float amount)
    {
        if (!Object.HasStateAuthority) return;
        MaxHealth += amount;
    }

    public void AddArmor(int amount)
    {
        if (!Object.HasStateAuthority) return;
        CurrentArmor = Mathf.Min(MaxArmor, CurrentArmor + amount);
    }

    public void SetHealth(int amount)
    {
        if (!Object.HasStateAuthority) return;
        CurrentHealth = amount;
    }

    public void SetMaxHealth(int amount)
    {
        if (!Object.HasStateAuthority) return;
        MaxHealthBonus = 0f;
        MaxHealth      = amount;
        RefreshStats();                  // cộng lại bonus từ passive/buff đang có
        CurrentHealth  = MaxHealth;
    }

    public void SetArmor(int amount)
    {
        if (!Object.HasStateAuthority) return;
        CurrentArmor = amount;
    }

    public void SetBaseDefense(int amount)   { baseDefense   = amount; }
    public void SetBaseRegenArmor(int amount) { baseRegenArmor = amount; }
    public void SetBaseArmor(float amount)   { baseArmor     = amount; }

    public void calculateArmor(List<ItemInstance> items, ItemInstance holdingItem)
    {
        float maxArmor = baseArmor, regenArmor = baseRegenArmor, defense = baseDefense;
        _equipModifiers.Clear();
        HashSet<string> seenPassives = new HashSet<string>();

        if (holdingItem != null && holdingItem.itemRef)
        {
            maxArmor   += holdingItem.itemRef.armor;
            regenArmor += holdingItem.itemRef.armor_regen;
            defense    += holdingItem.itemRef.defense;
            CollectEquipItem(holdingItem.itemRef, seenPassives);
        }

        foreach (ItemInstance item in items)
        {
            if (item != null && item.itemRef != null)
            {
                maxArmor   += item.itemRef.armor;
                regenArmor += item.itemRef.armor_regen;
                defense    += item.itemRef.defense;
                CollectEquipItem(item.itemRef, seenPassives);
            }
        }

        FinishEquipPassives(seenPassives);

        _itemMaxArmor   = maxArmor;
        _itemRegenArmor = regenArmor;
        _itemDefense    = defense;
        RefreshStats();
    }

    /// <summary>
    /// Tính lại mọi stat từ: chỉ số gốc + item (đã lưu ở calculateArmor) + modifier (passive item, buff đang chạy).
    /// Gọi khi đổi trang bị, khi effect có stat được thêm vào hoặc hết hạn.
    /// </summary>
    private void RefreshStats()
    {
        bool authority = StatAuthority;

        // Buff/debuff có thời hạn: chỉ host chạy timer nên chỉ host mới biết effect nào còn hiệu lực
        _timedModifiers.Clear();
        if (authority)
        {
            for (int i = 0; i < effects.Count; i++)
                if (effects[i].lifeTime > 0f) _timedModifiers.AddRange(effects[i].effects);
        }

        _defense   = Mathf.Max(0f, GetValue(ModifyKeys.DefenseBoost, _itemDefense));
        _armorGain = Mathf.Max(0f, GetValue(ModifyKeys.ArmorRegenBoost, _itemRegenArmor));

        if (!authority) return;

        // Giáp
        MaxArmor     = Mathf.Max(0f, GetValue(ModifyKeys.ArmorBoost, _itemMaxArmor));
        CurrentArmor = Mathf.Min(CurrentArmor, MaxArmor);

        // Máu tối đa: tách phần bonus ra khỏi MaxHealth để không cộng dồn lặp, vẫn giữ nâng cấp vĩnh viễn (AddMaxHP)
        float baseMax = MaxHealth - MaxHealthBonus;
        float newMax  = Mathf.Max(1f, GetValue(ModifyKeys.MaxHP, baseMax));
        MaxHealthBonus = newMax - baseMax;
        MaxHealth      = newMax;
        if (CurrentHealth > MaxHealth) CurrentHealth = MaxHealth;   // tăng max không tự hồi máu, giảm max thì cắt bớt

        // Key đã đăng ký replicate: ghi tổng flat/percent để client đọc được
        int slotIndex = 0;
        for (int k = 0; k < replicatedKeys.Count && slotIndex < ReplicatedCapacity; k++)
        {
            NumericBonus b = _equipModifiers.Get(replicatedKeys[k]).numeric + _timedModifiers.Get(replicatedKeys[k]).numeric;
            WriteSlot(slotIndex++, new ReplicatedModifier { keyHash = ModifyKeys.Hash(replicatedKeys[k]), flat = b.flat, pct = b.pct });
        }
        for (; slotIndex < ReplicatedCapacity; slotIndex++) WriteSlot(slotIndex, default);
    }

    private void WriteSlot(int index, ReplicatedModifier value)
    {
        ReplicatedModifier cur = ReplicatedModifiers.Get(index);
        if (cur.keyHash == value.keyHash && Mathf.Approximately(cur.flat, value.flat) && Mathf.Approximately(cur.pct, value.pct)) return;
        ReplicatedModifiers.Set(index, value);
    }

    /// <param name="refreshExisting">true (passive của item): effect cùng ID đang chạy chỉ được làm mới lifeTime, không cộng thêm.</param>
    public void addEffect(DamageEffect effect, bool refreshExisting = false)
    {
        // Regen (HP < 0) và MP effect luôn được nhận bất kể armor
        // DoT (HP > 0) bị armor chặn
        bool isDamageDoT = false;
        if (effect.effects != null)
        {
            foreach (Modify mod in effect.effects)
            {
                if (mod.modify_ID == "HP" && mod.modify_IntValue > 0)
                {
                    isDamageDoT = true;
                    break;
                }
            }
        }

        if (isDamageDoT && CurrentArmor > 0) return;

        EffectIconRegistry.Register(effect);

        // Báo cho người chơi sở hữu thực thể này để hiện icon trên HUD
        if (Object != null && Object.HasStateAuthority && effect.lifeTime > 0f)
            Rpc_EffectApplied(effect.id ?? "", effect.displayName ?? "", effect.particleId ?? "", effect.lifeTime);

        bool hasStats = effect.lifeTime > 0f && effect.HasPassiveModifiers;

        // Passive của item: làm mới tại chỗ (giữ nhịp tick), không tạo bản mới mỗi lần refresh
        if (refreshExisting && !string.IsNullOrEmpty(effect.id))
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i].lifeTime > 0f && effects[i].id == effect.id)
                {
                    effects[i].lifeTime = Mathf.Max(effects[i].lifeTime, effect.lifeTime);
                    return;
                }
            }
        }

        // Buff/debuff stat không stack: cùng ID đang chạy thì ghi đè (làm mới thời gian) thay vì cộng thêm.
        // (Chỉ áp cho effect có stat — DoT/HoT cũ giữ nguyên hành vi.)
        if (hasStats && !effect.canStack && !string.IsNullOrEmpty(effect.id))
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i].lifeTime > 0f && effects[i].id == effect.id)
                {
                    effects[i] = new DamageEffect(effect);
                    RefreshStats();
                    return;
                }
            }
        }

        bool placed = false;
        for (int i = 0; i < effects.Count; i++)
        {
            if (effects[i].lifeTime <= 0f) { effects[i] = new DamageEffect(effect); placed = true; break; }
        }
        if (!placed) effects.Add(new DamageEffect(effect));

        if (hasStats) RefreshStats();
    }

    /// <summary>Host → All: mọi máy hiện particle; chỉ máy có input authority (người chơi local) hiện icon lên HUD.</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_EffectApplied(NetworkString<_32> id, NetworkString<_16> label, NetworkString<_32> particleId, float duration)
    {
        PlayEffectParticle(particleId.ToString(), duration);

        if (!Object.HasInputAuthority || EffectBarUI.Instance == null) return;
        string effectId = id.ToString();
        EffectBarUI.Instance.Show(effectId, EffectIconRegistry.GetIcon(effectId), label.ToString(), duration);
    }

    // ── Particle của effect (chạy trên mọi máy) ─────────────────────────────
    private class ActiveParticle { public GameObject go; public float endTime; }
    private readonly Dictionary<string, ActiveParticle> activeParticles = new Dictionary<string, ActiveParticle>();
    private readonly List<string> finishedParticles = new List<string>();

    private void PlayEffectParticle(string particleId, float duration)
    {
        EffectTableItem item = EffectTable.Get(particleId);
        if (item == null || item.prefab == null) return;

        float end = Time.time + duration;

        // Đã có particle cùng ID: chỉ kéo dài thời gian
        if (activeParticles.TryGetValue(particleId, out ActiveParticle cur) && cur.go != null)
        {
            cur.endTime = Mathf.Max(cur.endTime, end);
            return;
        }

        Transform parent = effectParticleContainer != null ? effectParticleContainer : (model != null ? model : transform);
        GameObject go = Instantiate(item.prefab, parent);
        go.transform.localPosition = item.offset;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * item.scale;
        activeParticles[particleId] = new ActiveParticle { go = go, endTime = end };
    }

    private void TickEffectParticles()
    {
        if (activeParticles.Count == 0) return;

        finishedParticles.Clear();
        foreach (var kv in activeParticles)
            if (kv.Value.go == null || Time.time >= kv.Value.endTime) finishedParticles.Add(kv.Key);

        foreach (string key in finishedParticles)
        {
            GameObject go = activeParticles[key].go;
            activeParticles.Remove(key);
            if (go == null) continue;

            // Ngừng phát nhưng để hạt còn lại tan hết rồi mới huỷ
            foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>())
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(go, 3f);
        }
    }

    // ── RPCs (visual only — không mang state) ───────────────────────────────
    private void ApplyFlash(Color flashColor, bool playHurtSound)
    {
        if (playHurtSound)
        {
            PlayerUI.PlayRandomSound(hurt);
        } else
        {
            PlayerUI.PlayRandomSound(heal);
        }

        timer = 0f;
        isDamaged = true;
        hitColor = flashColor;

        for (int i = parts.Count - 1; i >= 0; i--)
        {
            if (parts[i] == null)
            {
                parts.RemoveAt(i);
                if (i < renderedPart.Count) renderedPart.RemoveAt(i);
                if (i < partOriginalColor.Count) partOriginalColor.RemoveAt(i);
                continue;
            }

            parts[i].color = flashColor;
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void Rpc_FlashEffect()
    {
        ApplyFlash(_damageColor, playHurtSound: true);
        HitVisual?.Invoke();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void Rpc_FlashEffectHeal()
    {
        ApplyFlash(_healColor, playHurtSound: false);
    }

    // Giữ UpdateStats() như stub rỗng để không break code cũ còn gọi nó
    public void UpdateStats() { }
}
