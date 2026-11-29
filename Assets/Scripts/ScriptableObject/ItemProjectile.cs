using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

[System.Serializable]
public enum Target
{
    Player,
    Enemy
}

[CreateAssetMenu(fileName = "ProjectileData", menuName = "Items/ProjectileItem")]
public class ProjectileItem : ScriptableObject
{
    public float damage = 0f;
    public float knockBack = 0f;
    public float knockBackDuration = 0f;

    public bool applyAll = false;
    public bool areaAttack = false;
    public GameObject hitbox;
    public List<DamageEffect> effects = new List<DamageEffect>();
    public AreaAttackItem areaAttackDat;

    [Space]

    public bool emitEffect = false;
    public GameObject animEffect;

    [Space]

    public bool trap = false;

    [Space]

    public bool canPierc = false;
    public int piercAmount = 0;

    [Space]
    [Tooltip("Bật để asset này tự chỉ định nhóm bị nhắm thay cho nhóm do người bắn/đánh truyền vào")]
    public bool overrideTarget = false;
    [Tooltip("Nhóm bị nhắm (chọn nhiều được). Để None thì dùng enum 'target' cũ bên dưới")]
    public TargetMask targetMask = TargetMask.None;
    [Tooltip("Cũ — chỉ dùng khi targetMask = None")]
    public Target target;

    public TargetMask GetTargetMask() =>
        targetMask != TargetMask.None ? targetMask : TargetMaskUtil.FromLegacy(target);

    [Space]
    [Header("Aggro / Morale")]
    [Tooltip("Nhân mức thu hút sự chú ý khi trúng đòn (nhân thêm aggroMultiplier của class người bắn)")]
    public float aggro = 1f;
    [Tooltip("Lượng độ gan dạ (0..1) mục tiêu bị mất mỗi lần trúng đòn. Gan dạ thấp → đầu hàng/bỏ chạy nhanh hơn")]
    [Range(0f, 1f)] public float moraleDamage = 0f;

    [Space]
    public bool overrideDeathAnim = false;
    public string deathAnim = "";
}