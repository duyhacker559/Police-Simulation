using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Phe / loại mục tiêu. Là [Flags] nên một đòn đánh có thể nhắm nhiều loại cùng lúc
/// (ví dụ Suspect | Enemy). Thêm loại mới ở đây (tối đa 32 bit).
/// </summary>
[Flags]
public enum TargetMask
{
    None     = 0,
    Player   = 1 << 0,   // giữ giá trị 1/2 giống thứ tự cũ của enum Target
    Enemy    = 1 << 1,
    Civilian = 1 << 2,
    Suspect  = 1 << 3,
    Police   = 1 << 4,
    Object   = 1 << 5,   // vật thể phá được (cửa, xe, thùng...) có HealthSystem
    Building = 1 << 6,   // công trình của đội (có thể nâng cấp, game over khi sụp hết)
    All      = Player | Enemy | Civilian | Suspect | Police | Object | Building
}

/// <summary>Thực thể có thể bị choáng (EnemyAI, Player, NPC sau này...).</summary>
public interface IStunnable
{
    void Stunned(float duration);
}

public static class TargetMaskUtil
{
    /// <summary>Chuyển enum Target cũ (Player/Enemy) sang mask mới — để asset cũ vẫn chạy.</summary>
    public static TargetMask FromLegacy(Target t) => t == Target.Player ? TargetMask.Player : TargetMask.Enemy;

    /// <summary>Chuyển Transform group cũ (Players/Enemies) sang mask.</summary>
    public static TargetMask FromGroup(Transform group)
    {
        if (group == null) return TargetMask.None;
        if (Game.g_players != null && group == Game.g_players.transform) return TargetMask.Player;
        if (Game.g_enemies != null && group == Game.g_enemies.transform) return TargetMask.Enemy;
        return TargetMask.None;
    }

    public static bool Overlaps(this TargetMask a, TargetMask b) => (a & b) != 0;
}

/// <summary>Logic chọn mục tiêu + áp dụng đòn đánh, dùng chung cho Projectile và AreaAttack.</summary>
public static class HitUtility
{
    /// <summary>
    /// Từ một collider trúng đòn, tìm HealthSystem (kể cả collider nằm ở object con)
    /// và kiểm tra nó có thuộc nhóm bị nhắm, không phải chính người tấn công.
    /// </summary>
    public static HealthSystem ResolveTarget(Collider2D col, TargetMask mask, Transform owner)
    {
        if (col == null || mask == TargetMask.None) return null;

        HealthSystem health = col.GetComponentInParent<HealthSystem>();
        if (health == null) return null;
        if (!health.IsTargetedBy(mask)) return null;
        if (owner != null && health.transform.IsChildOf(owner)) return null;
        return health;
    }

    /// <summary>Tính độ gan dạ bị mất và mức kích động của một đòn đánh.</summary>
    public static void ResolveImpact(ProjectileItem special, HealthSystem attacker, out float moraleDamage, out float aggro, float extraMorale = 0f)
    {
        float m = (special != null ? special.moraleDamage : 0f) + extraMorale;
        float a = special != null ? special.aggro : 1f;

        Player p = attacker != null ? attacker.GetComponent<Player>() : null;
        if (p != null && p.Class != null)
        {
            m *= p.Class.moraleDamageMultiplier;
            a *= p.Class.aggroMultiplier;
        }

        moraleDamage = m;
        aggro = a;
    }

    /// <summary>Gây sát thương + hiệu ứng + choáng + đẩy lùi lên một mục tiêu đã hợp lệ.</summary>
    public static void ApplyHit(HealthSystem health, float damage, float kb, float stun,
                                Vector2 knockDir, List<DamageEffect> effects, ProjectileItem special,
                                HealthSystem attacker = null, float extraMorale = 0f)
    {
        // Morale/aggro = giá trị của vũ khí × hệ số class của người bắn (nếu là Player)
        ResolveImpact(special, attacker, out float moraleDamage, out float aggro, extraMorale);

        // attacker đi kèm đòn đánh → nạn nhân biết ai đánh mình (NPC dùng để đánh trả/bỏ chạy)
        health.TakeDamage((int)damage, attacker, knockDir, moraleDamage, aggro);   // chỉ có tác dụng trên state authority

        if (health.CurrentHealth <= 0f && special != null && special.overrideDeathAnim)
            health.deathAnim = special.deathAnim;

        bool authority = health.Object != null && health.Object.HasStateAuthority;

        Player player = health.GetComponent<Player>();
        if (player != null)
        {
            // Player do host quyết định stun/knockback (state [Networked]); các máy khác bỏ qua
            if (authority)
            {
                if (kb > 0f) player.Knockback(kb, knockDir, stun);
                else if (stun > 0f) player.Stunned(stun);
            }
        }
        else
        {
            IStunnable stunnable = health.GetComponent<IStunnable>();
            if (stunnable != null) stunnable.Stunned(stun);

            Rigidbody2D rb = health.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.AddForce(knockDir * kb, ForceMode2D.Impulse);
            }
        }

        if (effects != null)
        {
            for (int i = 0; i < effects.Count; i++)
                health.addEffect(effects[i]);
        }
    }
}
