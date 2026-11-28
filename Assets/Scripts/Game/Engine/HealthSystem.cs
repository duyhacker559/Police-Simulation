using UnityEngine;
using System.Collections.Generic;
using Fusion;

[RequireComponent(typeof(SpriteRenderer))]
public class HealthSystem : NetworkBehaviour
{
    [Header("Health Settings")]
    [SerializeField] private float _maxHealthDefault = 100;
    [SerializeField] private bool _destroyOnDeath = true;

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

    // ── Unity lifecycle ──────────────────────────────────────────────────────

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

        armorCD += Time.fixedDeltaTime;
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

                effects[i].timer += Time.fixedDeltaTime;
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

    public void TakeDamage(int damage)
    {
        if (!Object.HasStateAuthority) return;

        float damageDeal = damage;
        if (damageDeal > 0) damageDeal = Mathf.Max(1, damage - _defense);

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
        if (CurrentArmor == 0)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i].lifeTime <= 0f) { effects[i] = new DamageEffect(effect); return; }
            }
            effects.Add(new DamageEffect(effect));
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
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void Rpc_FlashEffectHeal()
    {
        ApplyFlash(_healColor, playHurtSound: false);
    }

    // Giữ UpdateStats() như stub rỗng để không break code cũ còn gọi nó
    public void UpdateStats() { }
}
