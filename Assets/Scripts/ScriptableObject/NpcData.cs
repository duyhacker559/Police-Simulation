using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dữ liệu một loại NPC (giống PlayerClass + EnemyData). Đặt asset ở Resources/Add/Npc,
/// prefab model ở Resources/Add/NpcModel (tên prefab = NpcModel.name).
/// </summary>
/// 

[System.Serializable]
public class NpcChatPreset
{
    [Tooltip("Từ / cụm từ trong câu của người chơi (không phân biệt hoa thường, dấu)")]
    public string[] keywords;
    [Tooltip("NPC trả lời ngẫu nhiên một câu. Dùng {name} cho tên NPC")]
    public string[] replies;
}

[CreateAssetMenu(fileName = "NpcData", menuName = "Items/NpcData")]
public class NpcData : ScriptableObject
{
    [Header("Info")]
    public string ID;                    // tự gán = tên asset
    public string displayName = "Citizen";
    [Tooltip("TRỐNG = dùng prefab chung (GameManager.npcPrefab), chỉ đổi skin theo data. Chỉ gán khi NPC này cần prefab riêng.")]
    public GameObject NpcModel;
    [HideInInspector] public string path = "";

    [Header("Appearance (giống PlayerClass: để trống = giữ sprite của prefab)")]
    public Sprite headSprite;
    public Sprite hairSprite;
    public Sprite bodySprite;
    public Sprite legSprite;        // dùng cho cả chân trái và phải
    public Sprite handSprite;
    [Tooltip("AnimatorController Body riêng cho loại NPC này (giống PlayerClass.animatorController). Trống = giữ controller của prefab")]
    public RuntimeAnimatorController animatorController;
    [Tooltip("Số càng lớn → chân bước càng chậm so với tốc độ di chuyển (giống PlayerClass.feetStep)")]
    public float feetStep = 2f;

    [Header("Stats")]
    public float health = 80f;
    public float armor = 0f;
    public int defense = 0;
    public float speed = 2.5f;           // đi dạo
    public float runSpeed = 5f;          // chạy trốn / truy sát

    [Header("Weapon (main hand, cố định — chỉ rút ra khi bị đe doạ)")]
    public Item weapon;
    public float attackRange = 6f;

    [Header("Personality")]
    [Range(0f, 1f)] public float bravery = 0.35f;
    [Tooltip("Mỗi NPC được cộng/trừ ngẫu nhiên trong khoảng này khi spawn")]
    [Range(0f, 0.5f)] public float braveryBonusRange = 0.15f;
    public bool isDangerous = false;     // tội phạm đặc biệt nguy hiểm
    public bool targetBuildings = false; // tội phạm có thể đi phá building

    [Header("Behaviour")]
    public float wanderRadius = 10f;
    public Vector2 wanderWait = new Vector2(2f, 6f);
    [Range(0f, 1f)] public float surrenderHealthRatio = 0.25f;
    [Tooltip("Tội phạm gan hơn mức này thì máu thấp vẫn không đầu hàng")]
    [Range(0f, 1f)] public float surrenderBraveryLimit = 0.7f;
    [Tooltip("Mỗi 1.0 gan dạ bị vũ khí làm mất sẽ nâng ngưỡng máu đầu hàng thêm chừng này")]
    [Range(0f, 1f)] public float moraleSurrenderBonus = 0.5f;
    [Tooltip("Gan dạ tụt tới mức này thì tội phạm đầu hàng ngay dù máu còn nhiều")]
    [Range(0f, 1f)] public float breakBravery = 0.1f;
    public float fleeDuration = 8f;
    public float fleeDistance = 12f;
    public float aggroLoseTime = 8f;
    public float loseSightRange = 15f;

    [Header("Interrogation")]
    [Range(0f, 1f)] public float revealChance = 0.25f;
    [Tooltip("Khi lộ tội: xác suất (nhân với bravery) quay sang đánh trả")]
    [Range(0f, 1f)] public float aggroOnConfess = 0.6f;
    [Tooltip("Khi lộ tội mà không đánh trả: xác suất bỏ chạy (còn lại đầu hàng)")]
    [Range(0f, 1f)] public float fleeChanceOnConfess = 0.4f;
    public string[] denyLines = { "I haven't done anything wrong." };
    public string[] confessLines = { "...Alright. I did it." };
    public string[] refuseLines = { "Leave me alone!" };

    [Header("Chat thường (offline, chưa có AI) — dùng cho cả NPC vô tội")]
    [Tooltip("Câu NPC nói khi bắt đầu trò chuyện. Dùng {name} cho tên NPC")]
    public string[] greetLines = { "Hello, officer. Can I help you?" };
    [Tooltip("Gặp từ khoá nào thì trả lời theo preset đó (kiểm tra theo thứ tự)")]
    public List<NpcChatPreset> chatPresets = new List<NpcChatPreset>();
    [Tooltip("Không khớp preset nào")]
    public string[] smallTalkLines = { "Hmm, I see.", "Interesting. Anything else?", "I'm just minding my own business." };

    [Header("Reputation")]
    public int hitPenalty = 1;           // dân thường bị đánh trúng
    public int downPenalty = 10;         // dân thường bị hạ gục
    public int rescueReputation = 8;     // đưa dân thường bị down tới bệnh xá
    public int arrestReputation = 15;    // đưa tội phạm tới đồn
    public int wrongArrestPenalty = 10;  // đưa người vô tội bị ép đầu hàng tới đồn (bắt nhầm)
    public int dangerReputation = 10;    // hạ gục tội phạm nguy hiểm (isDangerous)

    [Header("Loot khi bị Down")]
    public bool dropLootOnDown = true;
    public List<WeightedItem<LootPackage>> Loot;
}
