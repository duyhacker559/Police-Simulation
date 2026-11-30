using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gói spawn enemy = một DANH SÁCH các dòng (group + amount). Mỗi Gen của DayNightCycle2D chỉ gắn 1 gói.
/// Mỗi dòng: lấy ngẫu nhiên theo trọng số từ `group`, lặp `amount` lần. Tạo: Create ▸ Items ▸ EnemyPackage.
/// </summary>
[CreateAssetMenu(menuName = "Items/EnemyPackage", fileName = "EnemyPackage")]
public class EnemyPackage : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public EnemyGroup group;
        [Min(1)] public int amount = 1;
    }

    public List<Entry> entries = new List<Entry>();
}
