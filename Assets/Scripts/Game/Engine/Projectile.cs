using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class ProjectileData
{
    // Basic Stats
    public float speed;
    public float damage;
    public float lifeTime = 2f;
    public float kb = 0f;
    public float stun = 0f;
    public float moraleDamage = 0f;   // morale bonus từ Item (cộng vào moraleDamage của special)
    public List<DamageEffect> effect;
    public ProjectileItem special;

    // Mục tiêu: có thể nhiều loại cùng lúc. owner = người bắn (không tự trúng mình).
    public TargetMask targets = TargetMask.Enemy;
    public Transform owner;

    // Mang theo HealthSystem của người bắn (bất kỳ entity nào) để nạn nhân biết ai đánh mình
    public HealthSystem attacker;
    // true = nhóm bị nhắm do người bắn ép (vd NPC đánh trả), asset đạn không được ghi đè
    public bool lockTargets = false;

    // Giữ lại để code/asset cũ còn tham chiếu
    public Transform group;

    public ProjectileData(float speed, float damage, float kb, float stun, float lifeTime,
        List<DamageEffect> effect, ProjectileItem special, TargetMask targets, Transform owner = null)
    {
        this.speed = speed;
        this.damage = damage;
        this.kb = kb;
        this.stun = stun;
        this.lifeTime = lifeTime;
        this.effect = effect;
        this.special = special;
        this.targets = targets;
        this.owner = owner;
    }

    // Constructor cũ (group Players/Enemies) → tự đổi sang mask
    public ProjectileData(float speed, float damage, float kb, float stun, float lifeTime,
        List<DamageEffect> effect, ProjectileItem special, Transform group)
        : this(speed, damage, kb, stun, lifeTime, effect, special, TargetMaskUtil.FromGroup(group), null)
    {
        this.group = group;
    }

    public ProjectileData(ProjectileData item)
    {
        this.speed = item.speed;
        this.damage = item.damage;
        this.kb = item.kb;
        this.stun = item.stun;
        this.moraleDamage = item.moraleDamage;
        this.lifeTime = item.lifeTime;
        this.effect = item.effect;
        this.special = item.special;
        this.group = item.group;
        this.targets = item.targets;
        this.owner = item.owner;
        this.attacker = item.attacker;
        this.lockTargets = item.lockTargets;
    }
}


public class Projectile : MonoBehaviour
{
    private Rigidbody2D rb;
    private Vector3 lookVT;

    private HashSet<HealthSystem> piercedTargets = new HashSet<HealthSystem>();
    [SerializeField] public ProjectileData itemData;

    // Barrier: nhận cả Tag "Barrier" lẫn Layer "Barrier" (tường chỉ cần một trong hai)
    private static int _barrierLayer = -2;
    private static int BarrierLayer
    {
        get
        {
            if (_barrierLayer == -2) _barrierLayer = LayerMask.NameToLayer("Barrier");
            return _barrierLayer;
        }
    }
    private static int BarrierMask => BarrierLayer >= 0 ? 1 << BarrierLayer : 0;

    private static bool IsBarrier(Collider2D c)
    {
        return c != null && (c.CompareTag("Barrier") || (BarrierLayer >= 0 && c.gameObject.layer == BarrierLayer));
    }

    private Vector2 lastPos;
    private bool dead;

    public void Initialize(ProjectileData data)
    {
        itemData = data;

        // Asset đạn có thể tự chỉ định nhóm bị nhắm, ghi đè nhóm do người bắn truyền vào
        ProjectileItem sp = itemData.special;
        if (!itemData.lockTargets && sp != null && sp.overrideTarget)
            itemData.targets = sp.GetTargetMask();

        if (itemData.attacker == null && itemData.owner != null)
            itemData.attacker = itemData.owner.GetComponentInParent<HealthSystem>();
    }

    void Start()
    {
        lookVT = transform.right;
        rb = GetComponent<Rigidbody2D>();
        rb.linearVelocity = transform.right * itemData.speed; // bắn theo hướng mặt phải
        lastPos = rb.position;
        Destroy(gameObject, itemData.lifeTime);
    }

    // Đạn nhanh có thể "xuyên" tường mỏng giữa hai bước vật lý: quét đoạn đường vừa đi để bắt barrier
    void FixedUpdate()
    {
        if (dead || rb == null) return;

        Vector2 now = rb.position;
        int mask = BarrierMask;
        if (mask != 0 && (now - lastPos).sqrMagnitude > 0.000001f)
        {
            RaycastHit2D hit = Physics2D.Linecast(lastPos, now, mask);
            if (hit.collider != null)
            {
                HitBarrier(hit.point);
                return;
            }
        }
        lastPos = now;
    }

    // Đạn có collider không-trigger thì nhận va chạm ở đây
    void OnCollisionEnter2D(Collision2D collision)
    {
        if (dead || !IsBarrier(collision.collider)) return;

        Vector2 point = collision.contactCount > 0 ? collision.GetContact(0).point : rb.position;
        HitBarrier(point);
    }

    private void HitBarrier(Vector2 point)
    {
        if (dead) return;
        dead = true;

        // Hiệu ứng / nổ diện rộng xảy ra đúng chỗ chạm tường
        transform.position = new Vector3(point.x, point.y, transform.position.z);
        if (rb != null) rb.linearVelocity = Vector2.zero;

        EmitHitEffect(point);
        Destroy(gameObject);
    }

    /// <summary>
    /// Sinh effect của asset đạn (ProjectileItem.emitEffect + animEffect) tại điểm trúng.
    /// Đạn chỉ tồn tại ở máy của người bắn (có thể là client), nên máy nào cũng gọi được:
    /// client gửi yêu cầu lên host, host phát cho mọi máy (GameManager.SummonEffect).
    /// </summary>
    private void EmitHitEffect(Vector2 point)
    {
        ProjectileItem sp = itemData != null ? itemData.special : null;
        if (sp == null || !sp.emitEffect) return;
        if (sp.animEffect == null)
        {
            Debug.LogWarning($"[Projectile] '{sp.name}': bật Emit Effect nhưng chưa gán Anim Effect.", sp);
            return;
        }
        if (GameManager.Instance == null) return;
        GameManager.Instance.SummonEffect(sp.animEffect.name, point);
    }

    private void OnDestroy()
    {
        AreaAttack();
    }

    private void AreaAttack()
    {
        try
        {
            ProjectileItem sp = itemData.special;
            if (sp != null && sp.areaAttack)
            {
                GameManager.SummonAttackArea(
                    transform.position,
                    Quaternion.Euler(0, 0, 0),
                    new AreaInstance(
                        sp.damage,
                        sp.knockBack,
                        sp.knockBackDuration,
                        sp.effects,
                        sp.hitbox,
                        itemData.targets,
                        sp.areaAttackDat,
                        itemData.owner
                    ) { attacker = itemData.attacker, lockTargets = true }
                );
            }
        }
        catch
        {

        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (dead) return;

        ProjectileItem sp = itemData.special;

        // Trúng bất cứ thứ gì có HealthSystem thuộc nhóm bị nhắm
        HealthSystem health = HitUtility.ResolveTarget(other, itemData.targets, itemData.owner);

        if (health != null && health.CurrentHealth > 0f && !piercedTargets.Contains(health))
        {
            piercedTargets.Add(health);

            HitUtility.ApplyHit(health, itemData.damage, itemData.kb, itemData.stun,
                                lookVT.normalized, itemData.effect, sp, itemData.attacker, itemData.moraleDamage);

            EmitHitEffect(rb != null ? rb.position : (Vector2)transform.position);

            if (sp != null && sp.applyAll)
            {
                AreaAttack();
            }

            if (sp == null || !sp.canPierc || piercedTargets.Count >= sp.piercAmount)
            {
                Destroy(gameObject);
                return;
            }
        }

        // Chạm tường (Tag hoặc Layer "Barrier") xoá đạn
        if (IsBarrier(other))
        {
            HitBarrier(rb != null ? rb.position : (Vector2)transform.position);
        }
    }
}
