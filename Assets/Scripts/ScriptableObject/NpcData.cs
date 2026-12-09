using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Thông số AI của một loại NPC (độ khó + hành vi), dùng cho NPC generation (NpcSpawner). Đặt asset ở Resources/Add/Npc.
/// KHÔNG chứa ngoại hình: giới tính / tên / trang phục do NpcGenderProfile quyết định, prefab dùng chung là GameManager.npcPrefab.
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

/// <summary>Một nhiệm vụ phụ "đưa item cho NPC" (Minor Case Obtain). NPC xin khi người chơi hỏi "Need any help?".</summary>
[System.Serializable]
public class NpcItemRequest
{
    [Tooltip("Item NPC muốn có")]
    public Item item;
    [Min(1)] public int amount = 1;
    [Tooltip("NPC nói khi xin (random một câu). Token: {itemname} {amount} {name}")]
    public string[] messages = { "I need {itemname}..." };
    [Tooltip("NPC nói khi nhận được item (random). Trống = câu mặc định")]
    public string[] thanksLines;
    [Tooltip("Uy tín cộng khi đưa đủ")]
    public int rewardReputation = 10;
    [Tooltip("Uy tín bị trừ khi hết giờ mà chưa đưa (0 = không phạt)")]
    [Min(0)] public int failReputationPenalty = 0;
    [Tooltip("Số GIỜ TRONG GAME để hoàn thành. 0 = không giới hạn")]
    [Min(0f)] public float timeLimitHours = 0f;
}

[CreateAssetMenu(fileName = "NpcData", menuName = "Items/NpcData")]
public class NpcData : ScriptableObject
{
    [Header("Info")]
    public string ID;                    // tự gán = tên asset
    public string displayName = "Citizen";
    [HideInInspector] public string path = "";

    [Header("Generation weight (tăng theo loop của DayNightCycle2D)")]
    [Tooltip("Weight ở loop 1")]
    [Min(0)] public float baseWeight = 10f;
    [Tooltip("Weight CỘNG THÊM mỗi khi kết thúc một vòng kịch bản daySpawn (loop +1). Loại khó: baseWeight thấp, weightPerLoop cao. Âm = ít xuất hiện dần")]
    public float weightPerLoop = 0f;
    [Tooltip("Chỉ spawn từ loop này trở đi")]
    [Min(1)] public int minLoop = 1;
    [Tooltip("Trần weight (0 = không giới hạn)")]
    [Min(0)] public float maxWeight = 0f;

    /// <summary>Weight tại loop `loop` (1-based). 0 nếu chưa mở khoá.</summary>
    public float GetWeight(int loop)
    {
        if (loop < minLoop) return 0f;
        float w = baseWeight + weightPerLoop * Mathf.Max(0, loop - 1);
        if (maxWeight > 0f) w = Mathf.Min(w, maxWeight);
        return Mathf.Max(0f, w);
    }

    [Header("Stats")]
    public float health = 80f;
    public float armor = 0f;
    public int defense = 0;
    public float speed = 2.5f;           // đi dạo
    public float runSpeed = 5f;          // chạy trốn / truy sát

    [Header("Scale theo LoopCount (chỉ tính lúc NPC spawn, loop 1 = chỉ số gốc)")]
    [Tooltip("Máu cộng thêm cố định cho mỗi loop sau loop 1. Ví dụ 20 → loop 3 = máu gốc + 40")]
    public float healthPerLoop = 0f;
    [Tooltip("Máu cộng thêm theo % máu gốc cho mỗi loop sau loop 1. Ví dụ 0.1 → loop 3 = máu gốc × 1.2. Cộng dồn với Health Per Loop")]
    [Min(0f)] public float healthPercentPerLoop = 0f;
    [Tooltip("Giáp cộng thêm mỗi loop sau loop 1")]
    public float armorPerLoop = 0f;
    [Tooltip("Phòng thủ cộng thêm mỗi loop sau loop 1 (làm tròn)")]
    public float defensePerLoop = 0f;
    [Tooltip("Chỉ scale tối đa tới loop này (0 = không giới hạn). Tránh NPC quá trâu ở loop rất cao")]
    [Min(0)] public int maxScaleLoop = 0;

    /// <summary>Số loop được tính scale: loop 1 → 0; bị chặn bởi maxScaleLoop.</summary>
    private int ScaleSteps(int loop)
    {
        int l = Mathf.Max(1, loop);
        if (maxScaleLoop > 0) l = Mathf.Min(l, maxScaleLoop);
        return l - 1;
    }

    public int ScaledHealth(int loop)
    {
        int n = ScaleSteps(loop);
        return Mathf.Max(1, Mathf.RoundToInt(health * (1f + healthPercentPerLoop * n) + healthPerLoop * n));
    }
    public float ScaledArmor(int loop) => Mathf.Max(0f, armor + armorPerLoop * ScaleSteps(loop));
    public int ScaledDefense(int loop) => Mathf.Max(0, defense + Mathf.RoundToInt(defensePerLoop * ScaleSteps(loop)));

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

    [Header("Interrogation (RAG + LLM)")]
    [Tooltip("ID matching NPCProfileSO.Id in CaseDefinitionSO (e.g. NPC_GUARD). Leave empty for standard street NPCs.")]
    public string interrogationProfileId;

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

    [Header("Side Quest (xin item — nút \"Need any help?\" khi trò chuyện)")]
    [Tooltip("Xác suất một NPC loại này có nhiệm vụ xin item (quyết định một lần khi người chơi hỏi lần đầu)")]
    [Range(0f, 1f)] public float requestChance = 1f;
    [Tooltip("Các item NPC có thể xin; mỗi lần NPC nhờ giúp sẽ chọn ngẫu nhiên một dòng. Trống = NPC không có nhiệm vụ")]
    public List<NpcItemRequest> itemRequests = new List<NpcItemRequest>();
    [Tooltip("Khi không có gì cần giúp")]
    public string[] noRequestLines = { "I'm fine, thank you." };
    [Tooltip("Khi đã được giúp rồi")]
    public string[] fulfilledLines = { "Thanks again for the help!" };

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
