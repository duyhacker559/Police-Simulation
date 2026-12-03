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

    [SerializeField] private Transform model;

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
        if (effects.Count > 0)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i].lifeTime <= 0f) { effects[i].lifeTime = 0f; continue; }

                effects[i].timer += Time.deltaTime;
                if (effects[i].timer >= effects[i].tick)
                {
                    float amount = Mathf.Floor(effects[i].timer / effects[i].tick);
                    foreach (Modify mod in effects[i].effects)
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
                    effects[i].timer    -= amount * effects[i].tick;
                    effects[i].lifeTime -= amount * effects[i].tick;
                }
            }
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
        MaxHealth     = amount;
        CurrentHealth = amount;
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

        if (holdingItem != null && holdingItem.itemRef)
        {
            maxArmor   += holdingItem.itemRef.armor;
            regenArmor += holdingItem.itemRef.armor_regen;
            defense    += holdingItem.itemRef.defense;
        }

        foreach (ItemInstance item in items)
        {
            if (item != null && item.itemRef != null)
            {
                maxArmor   += item.itemRef.armor;
                regenArmor += item.itemRef.armor_regen;
                defense    += item.itemRef.defense;
            }
        }

        if (Object.HasStateAuthority)
        {
            MaxArmor     = maxArmor;
            CurrentArmor = Mathf.Min(CurrentArmor, MaxArmor);
        }
        _defense   = defense;
        _armorGain = regenArmor;
    }

    public void addEffect(DamageEffect effect)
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

        for (int i = 0; i < effects.Count; i++)
        {
            if (effects[i].lifeTime <= 0f) { effects[i] = new DamageEffect(effect); return; }
        }
        effects.Add(new DamageEffect(effect));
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

        Transform parent = model != null ? model : transform;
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
