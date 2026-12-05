using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "PlayerClass", menuName = "Items/PlayerClass")]
public class PlayerClass : ScriptableObject
{
    [Header("Info")]
    public int id = 0;
    public string class_Name = "";
    public string des = "";

    [Space]

    public Sprite icon;

    [Space]

    [Header("Stats")]

    public int cash = 25;

    [Space]

    public float health = 100f;
    public float mana = 100f;
    public int defense = 0;
    public float armor = 0f;
    public float armorStart = 0f;
    public float regenArmor = 0f;

    [Space]

    public float speed = 2f;
    public float maxSpeed = 3f;
    public float feetStep = 2f;

    [Space]
    public float range = 5f;

    [Space]

    [Header("Sprint & Mana Regen")]
    [Tooltip("Hệ số nhân tốc độ tối đa khi giữ Shift")]
    public float sprintSpeedMultiplier = 1.5f;
    [Tooltip("Mana tiêu hao mỗi giây khi đang sprint")]
    public float sprintManaPerSecond = 10f;
    [Tooltip("Mana tối thiểu để BẮT ĐẦU sprint (tránh nhấp nháy khi mana gần cạn). Đã sprint thì chạy tới khi hết mana")]
    public float sprintMinMana = 10f;
    [Tooltip("Mana hồi mỗi giây (cộng dồn theo từng network tick)")]
    public float manaRegenPerSecond = 5f;
    [Tooltip("Sau khi tiêu mana (sprint, dash, bắn, đánh...) phải chờ bao nhiêu giây mới bắt đầu hồi")]
    public float manaRegenDelay = 1f;

    [Space]

    [Header("Police Simulation")]
    [Tooltip("Mức thu hút sự chú ý của đòn đánh/đạn từ class này. <1: ít bị nhắm & ít kích động (Medic, Scout); >1: gây chú ý mạnh (Tank)")]
    public float aggroMultiplier = 1f;
    [Tooltip("Nhân với moraleDamage của vũ khí. >1: vũ khí làm kẻ địch mất gan nhanh hơn (Tank, Suppress)")]
    public float moraleDamageMultiplier = 1f;
    [Tooltip("Nhân với uy tín CỘNG thêm do hành động của người chơi này")]
    public float reputationGainMultiplier = 1f;
    [Tooltip("Nhân với uy tín bị TRỪ do hành động của người chơi này (đánh nhầm dân, đe doạ...)")]
    public float reputationLossMultiplier = 1f;

    [Space]

    [Header("Model")]

    [Tooltip("AnimatorController của class (skin do Animation đảm nhiệm). Trống = giữ controller của prefab Player")]
    public RuntimeAnimatorController animatorController;

    public Sprite Hair;
    public Sprite Body;
    public Sprite Leg;
    public Sprite Hand;

    [Space]

    [Header("Starter Inventory")]

    public List<ItemInstance> loadout;
}
