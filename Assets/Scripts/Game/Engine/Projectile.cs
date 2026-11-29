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
        Destroy(gameObject, itemData.lifeTime);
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
        ProjectileItem sp = itemData.special;

        // Trúng bất cứ thứ gì có HealthSystem thuộc nhóm bị nhắm
        HealthSystem health = HitUtility.ResolveTarget(other, itemData.targets, itemData.owner);

        if (health != null && health.CurrentHealth > 0f && !piercedTargets.Contains(health))
        {
            piercedTargets.Add(health);

            HitUtility.ApplyHit(health, itemData.damage, itemData.kb, itemData.stun,
                                lookVT.normalized, itemData.effect, sp, itemData.attacker);

            if (sp != null && sp.emitEffect && GameManager.Instance != null
                && GameManager.Instance.Runner != null && GameManager.Instance.Runner.IsServer)
            {
                GameManager.Instance.SummonEffect(sp.animEffect.name, rb.position);
            }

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

        // Chạm tường xoá đạn
        if (other.CompareTag("Barrier"))
        {
            if (sp != null && sp.emitEffect && GameManager.Instance != null
                && GameManager.Instance.Runner != null && GameManager.Instance.Runner.IsServer)
            {
                GameManager.Instance.SummonEffect(sp.animEffect.name, rb.position);
            }

            Destroy(gameObject);
        }
    }
}
