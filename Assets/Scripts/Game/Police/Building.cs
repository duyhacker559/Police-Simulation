using Fusion;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Công trình của đội: là entity có máu, người chơi trả tiền để nâng cấp, enemy/NPC tội phạm
/// có thể nhắm tới. Game over khi mọi building đều sụp đổ.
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
    [Tooltip("Enemy/NPC tội phạm có thể chọn building này làm mục tiêu")]
    public bool targetable = true;
    public float interactRange = 3f;

    [Header("Nâng cấp")]
    public int maxLevel = 5;
    public int baseUpgradeCost = 100;
    public float costGrowth = 1.5f;
    public float healthPerLevel = 100f;
    public int armorPerLevel = 25;
    public int defensePerLevel = 1;

    [Header("Khi sụp đổ")]
    public SpriteRenderer[] sprites;
    public Color collapsedColor = new Color(0.25f, 0.25f, 0.25f, 1f);
    public Collider2D[] disableOnCollapse;

    [Networked] public int Level { get; set; }
    [Networked] public NetworkBool Collapsed { get; set; }

    private HealthSystem health;
    private bool _collapsedVisual;

    public bool IsAlive => !Collapsed && health != null && health.CurrentHealth > 0f;

    private void Awake()
    {
        health = GetComponent<HealthSystem>();
        health.SetFaction(TargetMask.Building);
    }

    public override void Spawned()
    {
        if (!All.Contains(this)) All.Add(this);
        EverRegistered = true;
        InteractionSystem.Register(this);

        if (Object.HasStateAuthority && !HostMigrationManager.IsResuming) ApplyLevelStats();
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        All.Remove(this);
        InteractionSystem.Unregister(this);
    }

    private void OnDestroy()
    {
        All.Remove(this);
        InteractionSystem.Unregister(this);
    }

    private void ApplyLevelStats()
    {
        health.SetBaseArmor(armorPerLevel * Level);
        health.SetBaseDefense(defensePerLevel * Level);
        health.calculateArmor(new List<ItemInstance>(), null);
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || Collapsed) return;

        if (health.CurrentHealth <= 0f)
        {
            Collapsed = true;
            GameManager.Instance?.NotifyAll($"{displayName} has collapsed!");
            CheckGameOver();
        }
    }

    private void Update()
    {
        if (Collapsed && !_collapsedVisual)
        {
            _collapsedVisual = true;
            if (sprites != null) foreach (var sr in sprites) if (sr != null) sr.color = collapsedColor;
            if (disableOnCollapse != null) foreach (var c in disableOnCollapse) if (c != null) c.enabled = false;
        }
    }

    // Host: game over khi không còn building nào đứng vững
    private static void CheckGameOver()
    {
        if (_gameOver || !EverRegistered) return;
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

    // ── Nâng cấp ────────────────────────────────────────────────────────────
    public int UpgradeCost => Mathf.RoundToInt(baseUpgradeCost * Mathf.Pow(costGrowth, Level));

    public NetworkId InteractId => Object.Id;
    public Transform InteractPoint => transform;
    public float InteractRange => interactRange;

    public bool CanInteract(Player player, InteractAction action) => action == InteractAction.Primary;

    public string GetPrompt(Player player)
    {
        if (Collapsed) return $"{displayName} — destroyed";
        if (Level >= maxLevel) return $"{displayName} Lv{Level} (max)";
        return $"[{InteractionSystem.KeyPrimary}] Upgrade {displayName} Lv{Level} → Lv{Level + 1}  (${UpgradeCost})";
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
}
