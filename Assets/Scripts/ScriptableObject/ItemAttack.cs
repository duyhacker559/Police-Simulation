using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ItemAttack", menuName = "Scriptable Objects/ItemAttack")]
public class ItemAttack : ScriptableObject
{
    [Tooltip("Chỉ dùng khi Item.model là model giống Player (có CharacterAnimDriver): vũ khí để tay cầm (Item.model_R/model_L). " +
             "Đạn bắn ra từ 'Muzzle' của vũ khí này. Trống = dùng khẩu súng đã đặt sẵn trong model / Empty Hand của model.")]
    public Item heldItem;
    [Space]
    [SerializeField] public List<EnemyMeleeAttack> meleeAttacks;
    [Space]
    [SerializeField] public List<EnemyRangedAttack> rangedAttacks;
}