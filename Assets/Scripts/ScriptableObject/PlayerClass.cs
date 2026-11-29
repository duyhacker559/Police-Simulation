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
    public float regenArmor = 0f;

    [Space]

    public float speed = 5f;
    public float maxSpeed = 5f;

    [Space]
    public float range = 5f;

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

    public Sprite Head;
    public Sprite Hair;
    public Sprite Body;
    public Sprite Leg;
    public Sprite Hand;

    [Space]

    [Header("Starter Inventory")]

    public List<ItemInstance> loadout;
}
