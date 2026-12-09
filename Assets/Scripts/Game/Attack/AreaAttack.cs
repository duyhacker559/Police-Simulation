using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class AreaInstance
{
    // Basic Stats
    public float damage;
    public float kb;
    public float stun;
    public float moraleDamage;   // morale bonus từ Item (cộng vào moraleDamage của special)
    public GameObject collider;
    public List<DamageEffect> effects;
    public AreaAttackItem special;

    // Mục tiêu: có thể nhiều loại cùng lúc. owner = người đánh (không tự trúng mình).
    public TargetMask targets = TargetMask.Enemy;
    public Transform owner;

    // Mang theo HealthSystem của người đánh (bất kỳ entity nào)
    public HealthSystem attacker;
    public bool lockTargets = false;

    // Giữ lại để code cũ còn tham chiếu
    public Transform group;

    public AreaInstance(float damage, float kb, float stun, List<DamageEffect> effects, GameObject collider,
                        TargetMask targets, AreaAttackItem special, Transform owner = null)
    {
        this.damage = damage;
        this.kb = kb;
        this.stun = stun;
        this.collider = collider;
        this.effects = effects;
        this.special = special;
        this.targets = targets;
        this.owner = owner;
    }

    // Constructor cũ (group Players/Enemies) → tự đổi sang mask
    public AreaInstance(float damage, float kb, float stun, List<DamageEffect> effects, GameObject collider,
                        Transform group, AreaAttackItem special)
        : this(damage, kb, stun, effects, collider, TargetMaskUtil.FromGroup(group), special, null)
    {
        this.group = group;
    }
}

public class AreaAttack : MonoBehaviour
{
    public AreaInstance data;
    GameObject hitbox;

    private Collider2D attackCollider;
    private HashSet<HealthSystem> piercedTargets = new HashSet<HealthSystem>();

    private static readonly Collider2D[] _results = new Collider2D[64];

    public void Initiate(AreaInstance areaInstance)
    {
        data = areaInstance;

        // Asset hitbox có thể tự chỉ định nhóm bị nhắm, ghi đè nhóm do người đánh truyền vào
        if (!data.lockTargets && data.special != null && data.special.overrideTarget)
            data.targets = data.special.GetTargetMask();

        if (data.attacker == null && data.owner != null)
            data.attacker = data.owner.GetComponentInParent<HealthSystem>();

        hitbox = Instantiate(data.collider, transform);
        attackCollider = hitbox.GetComponent<PolygonCollider2D>();
    }

    public void Attack()
    {
        // Rung camera (cục bộ mỗi máy): vùng đánh / vụ nổ chạy trên mọi máy nên mỗi máy tự rung theo khoảng cách của mình
        AreaAttackItem sp = data.special;
        if (sp != null && sp.shakeCamera)
            CameraShake.Add(transform.position, sp.shakeIntensity, sp.shakeDuration, sp.shakeRadius);

        // Không lọc theo layer nữa: mọi collider chạm hitbox đều được xét, rồi lọc theo
        // HealthSystem + nhóm (TargetMask) → đánh được mọi thứ có health system.
        ContactFilter2D filter = new ContactFilter2D();
        filter.NoFilter();
        filter.useTriggers = true;

        int hitCount = attackCollider.Overlap(filter, _results);

        for (int i = 0; i < hitCount; i++)
        {
            HealthSystem health = HitUtility.ResolveTarget(_results[i], data.targets, data.owner);
            if (health == null) continue;
            if (health.CurrentHealth <= 0f || !piercedTargets.Add(health)) continue;

            Vector2 dir = ((Vector2)health.transform.position - (Vector2)transform.position).normalized;
            HitUtility.ApplyHit(health, data.damage, data.kb, data.stun, dir, data.effects, data.special, data.attacker, data.moraleDamage);
        }

        Destroy(gameObject);
    }
}
