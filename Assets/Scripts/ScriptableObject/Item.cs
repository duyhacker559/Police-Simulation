using JetBrains.Annotations;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Windows;

[System.Serializable]
public class DamageEffect
{
    public bool _show = false;
    public float timer = 0f;
    public float tick = 1f;
    public float lifeTime = 0f;

    public string id = "";
    public int power = 1;
    public bool canStack = false;
    public bool canOveride = false;

    [Header("Hiển thị trên màn hình")]
    [Tooltip("Icon hiện trên HUD khi effect đang chạy. Cần ID duy nhất để các máy client tìm lại đúng icon")]
    public Sprite icon;
    [Tooltip("Chữ hiện cạnh icon (ví dụ tier: I, II, III). Mặc định \"0\". Để trống = không hiện chữ")]
    public string displayName = "0";
    [Tooltip("ID dòng trong EffectTable (Resources/Add/EffectTable) để hiện particle trên thực thể bị effect. Để trống = không có particle")]
    public string particleId = "";

    public List<Modify> effects = new List<Modify>();

    public DamageEffect(float lifeTime, float tick, List<Modify> effects)
    {
        this.lifeTime = lifeTime;
        this.tick = tick;
        this.effects = new List<Modify>();
        timer = 0f;
        foreach (Modify item in effects)
        {
            this.effects.Add(item.Clone());
        }
    }

    public DamageEffect(DamageEffect effect)
    {
        this.lifeTime = effect.lifeTime;
        this.tick = effect.tick;
        this.id = effect.id;
        this.power = effect.power;
        this.canStack = effect.canStack;
        this.canOveride = effect.canOveride;
        this.icon = effect.icon;
        this.displayName = effect.displayName;
        this.particleId = effect.particleId;
        this.effects = new List<Modify>();
        timer = 0f;
        foreach (Modify item in effect.effects)
        {
            this.effects.Add(item.Clone());
        }
    }

    /// <summary>Effect này có chứa passive modifier (key bất kỳ trừ HP/MP/AP/Cash) không.</summary>
    public bool HasPassiveModifiers => ModifyKeys.HasPassive(effects);
}


[System.Serializable]
public class AttackScript
{
    public MonoBehaviour Script;
    public Collider2D Collider;
}

[System.Serializable]
public enum ItemType
{
    Weapon,
    Armor,
    Consumable,
    QuestItem,
    Building,
    Evidence   // vật chứng vụ án (đầu mối dạng item): không stack, mang dữ liệu vụ án trong ItemInstance, có thể bán
}

[System.Serializable]
public enum WeaponType
{
    Melee,
    Shooting
}

public enum ArmorModelType
{
    Texture,
    Model
}

public enum ArmorType
{
    Head,
    Body,
    Pant
}

[System.Serializable]
public enum ValueType
{
    Int,
    Float,
    Bool,
    String
}

[CreateAssetMenu]
public class Item : ScriptableObject
{
    public string itemName;
    public string itemType;
    public ItemType _itemType;
    public Sprite icon;
    public string itemID;          
    public string itemDescription;

    public KeyCode inputKey = KeyCode.E;

    public GameObject model;

    [Header("World model offset (dịch model khi rơi ngoài thế giới / ItemObject)")]
    [Tooltip("Cộng vào localPosition của model trên ItemObject. Dùng khi root/pivot của prefab lệch khỏi tâm item")]
    public Vector2 worldModelOffset = Vector2.zero;

    // Held models (rig Animator của player): hiển thị ở ItemR / ItemL khi cầm trên tay.
    // model_R trống → tay phải dùng `model`; model_L trống → tay trái không hiển thị gì.
    public GameObject model_R;
    public GameObject model_L;
    public GameObject HeldModelR => model_R != null ? model_R : model;

    // Hand animations (chạy trên Animator của tay trong Player — không cần AnimatorController).
    // Player đọc các clip này từ Held Item Data (item đang cầm, hoặc Empty Hand nếu không cầm gì).
    [Header("Hand Animations")]
    [Tooltip("Loop liên tục khi item này đang được cầm trên tay")]
    public AnimationClip holdAnimation;
    [Tooltip("Phát 1 lần khi tấn công / bắn (trigger)")]
    public AnimationClip attackAnimation;
    [Tooltip("Phát 1 lần khi nạp đạn (trigger)")]
    public AnimationClip reloadAnimation;
    [Tooltip("Phát 1 lần khi vừa đổi sang item này (trigger)")]
    public AnimationClip equipAnimation;

    [Header("Held model offset (dịch model trong slot ItemR / ItemL)")]
    [Tooltip("Cộng vào localPosition của model cầm tay phải. Dùng khi root/handle của prefab ở (0,0,0) khiến item không nằm giữa tay")]
    public Vector2 heldModelOffset = Vector2.zero;
    [Tooltip("Như trên, cho model tay trái (model_L)")]
    public Vector2 heldModelOffset_L = Vector2.zero;

    // Storage Stats

    public float weight = 0f;

    public bool canSell = false;
    public int value = 0;
    public int amountThreshold = 1;

    public float lifeTime = 2;
    public bool haveLifeTime = true;

    public ItemAttack attack;

    // Wearable Stats

    // armor_modelType / armor_Model không còn dùng (giữ lại để không mất dữ liệu asset cũ) — mặc đồ chỉ thay armor_Sprite
    [HideInInspector] public ArmorModelType armor_modelType;
    [HideInInspector] public GameObject armor_Model;
    public Sprite armor_Sprite;

    public bool hide_Hair = false;

    public ArmorType armorType = ArmorType.Head;
    public int wearSlot = 0;
    public float armor = 0f;
    public float armor_regen = 0f;
    public float defense = 0f;

    public float range = 0f;
    public float speed = 0f;

    [Header("Passive")]
    [Tooltip("Modify dạng stat (MaxHP, MaxMP, ArmorBoost, SpeedBoost, AttackPowerBoost...) có hiệu lực suốt lúc item đang được mặc hoặc cầm trên tay")]
    public List<Modify> passiveEffects = new List<Modify>();

    [Tooltip("Damage Effect tự gán lên người mang item (y như effect của consumable/đánh trúng), gán lại mỗi Passive Refresh Time giây. " +
             "Tháo item không xoá effect: nó tự hết theo Time (lifeTime) của chính effect. Time nên lớn hơn Passive Refresh Time.")]
    public List<DamageEffect> passiveDamageEffects = new List<DamageEffect>();
    [Tooltip("Cứ mỗi bao nhiêu giây (khi item đang mặc/cầm) thì gán lại Passive Damage Effects để làm mới thời gian của chúng")]
    public float passiveRefreshTime = 1f;

    // Consuming Stats

    // Pickup Stats
    public bool useOnDelete = false;

    public bool isConsumable = false;
    public string effectDescription = "";

    public List<Modify> consumeEffect = new List<Modify>();

    [Header("Use Sound (click-use)")]
    [Tooltip("Âm thanh phát khi dùng item bằng chuột/hotkey. Mọi người chơi gần đó đều nghe (3D).")]
    public AudioClip useSound;
    [Tooltip("Số giây chờ trước khi phát useSound (vd. chờ animation uống/ăn).")]
    [Min(0f)] public float useSoundDelay = 0f;
    [Tooltip("Bật = hiệu ứng (HP/MP/AP, effects) cũng chỉ áp dụng sau useSoundDelay. Số lượng item vẫn trừ ngay khi bấm.")]
    public bool delayEffectWithSound = false;
    [Range(0f, 1f)] public float useSoundVolume = 1f;
    [Tooltip("Pitch ngẫu nhiên ± giá trị này cho đỡ lặp.")]
    [Range(0f, 0.5f)] public float useSoundPitchJitter = 0.05f;
    [Tooltip("Khoảng cách nghe tối đa (unit).")]
    [Min(1f)] public float useSoundMaxDistance = 15f;

    // Attack Stats
    public bool isWeapon = false;
    public bool canAttack = false;

    // Animation

    public float handOffset_X = 0f;
    public float handOffset_Y = 0f;

    public float swing = 0f;
    public float recoil = 0f;
    public float swingOffset = 0f;

    // Stats

    public float damage = 0f;
    public float cooldown = 0f;
    public float knockBack = 0f;
    public float knockBack_Duration = 1f;
    [Tooltip("Thời gian choáng (giây) lên mục tiêu trúng đòn. Dùng giá trị lớn hơn giữa Stun và Knock Back Duration.")]
    public float stun = 0f;
    [Tooltip("Độ gan dạ (0..1) mục tiêu mất mỗi lần trúng đòn, cộng thêm moraleDamage của ProjectileItem (nếu có).")]
    [Range(0f, 1f)] public float moraleDamage = 0f;
    public float EffectiveStun => Mathf.Max(knockBack_Duration, stun);
    public float userKnockBack = 0f;
    public float userKnockBack_Duration = 1f;
    public int durability = 100;
    public WeaponType weaponType;

    public List<DamageEffect> effects = new List<DamageEffect>(); 

    // Melee
    public bool canMelee = false;
    public GameObject hitbox;
    public AreaAttackItem hitboxData;
    public float mele_manaConsume = 0f;
    // Shooting

    public bool canShoot = false;
    public int fireAmount = 1;
    public int maxAmmo = 1;
    public float spread = 0f;
    public float bulletSpeed = 5f;
    public float bulletLifetime = 5f;
    public float shooting_manaConsume = 0f;
    public float reload_manaConsume = 0f;

    public int clipSize = 0;
    public float reload = 0f;
    public int emit = 0;

    public GameObject projectile;
    public ProjectileItem projectileDat;
    public string projectilePath = "";

    /// <summary>Item không phải vũ khí tấn công: click khi cầm = dùng (consumable) / đặt xuống đất (Building). Chỉ nhận click 1 lần, không giữ chuột.</summary>
    // Item tiêu hao (isConsumable) luôn đi đường "dùng": cả loại có canShoot / canMelee (ném, bắn một lần...) — giống khi dùng ở hotkey 1-3.
    // Trước đây chỉ item không có canShoot / canMelee mới dùng được ở slot Main / Secondary, loại còn lại bị coi là vũ khí (cần đạn) nên không dùng được.
    public bool IsClickUse => isConsumable || (!canShoot && !canMelee);

    [Header("Fuel (Petrol Can)")]
    [Tooltip("Item là bình xăng: cầm trên tay (hoặc có trong túi, tuỳ Vehicle.refuelRequiresHolding) thì xe gần đó hiện prompt Refuel; xong mất 1 can. Click không làm gì. Nên bật isConsumable để stack")]
    public bool isPetrolCan = false;
    [Tooltip("Số lít xăng mỗi can đổ vào xe (phần vượt quá bình chứa bị bỏ phí)")]
    [Min(0f)] public float fuelAmount = 2f;
    [Tooltip("Bật: mỗi can đổ ĐẦY bình xe, bỏ qua Fuel Amount")]
    public bool fillsTank = false;

    // Other
    public List<MonoBehaviour> options;
}
