using System;
using System.Collections.Generic;
using UnityEngine;

public enum DailyTaskType
{
    Enemy,      // spawn enemy theo EnemyPackage (giống Gen cũ)
    Item,       // spawn item theo ItemPackage (giống Gen cũ)
    SpawnNPC,   // spawn NPC tội phạm + kịch bản tội (CriminalPackage)
    MinorCase   // vụ án nhỏ: chọn subType (MinorCaseSubType), data riêng theo subType nằm trong minorCase
}

/// <summary>
/// Kịch bản của MỘT ngày cho DayNightCycle2D: danh sách task, mỗi task có mốc giờ + loại + dữ liệu riêng của loại đó.
/// DayNightCycle2D.dailyTasks[n] = kịch bản của ngày n (phần tử 0 bỏ trống, giống daySpawn cũ).
/// Tạo: Create ▸ Items ▸ DailyTask. Inspector có Editor riêng (chỉ hiện field của loại task đang chọn).
/// </summary>
[CreateAssetMenu(menuName = "Items/DailyTask", fileName = "DailyTask")]
public class DailyTask : ScriptableObject
{
    [Serializable]
    public class Task
    {
        public string tag = "";

        [Tooltip("Giờ trong ngày (0–24) tại đó task chạy")]
        [Range(0f, 24f)] public float time = 6f;

        public DailyTaskType type = DailyTaskType.Enemy;

        // ── Enemy / Item ─────────────────────────────────────────────
        [Tooltip("Chỉ số trong DayNightCycle2D.zoneGroups (vùng spawn enemy / item)")]
        public int zoneGroup = 0;
        public EnemyPackage enemyPackage;
        public ItemPackage itemPackage;

        // ── SpawnNPC ─────────────────────────────────────────────────
        [Tooltip("Có NpcData: spawn đúng loại NPC này (override). Trống: random theo weight của NpcSpawner (theo loop hiện tại)")]
        public NpcData npcData;

        [Tooltip("Kịch bản tội: đầu mối, điểm phát hiện, độ lì lợm. Trống: dùng CriminalSystem.defaultPackage")]
        public CriminalPackage crime;

        [Min(1)] public int amount = 1;

        [Tooltip("Chỉ số zone trong NpcSpawner.zones nơi NPC xuất hiện (-1 = ngẫu nhiên)")]
        public int npcZone = -1;

        // ── MinorCase ────────────────────────────────────────────────
        public MinorCaseData minorCase = new MinorCaseData();
    }

    public List<Task> tasks = new List<Task>();

    /// <summary>Sắp xếp theo giờ (Editor có nút gọi hàm này).</summary>
    public void SortByTime()
    {
        // Sắp xếp ổn định: task cùng giờ giữ nguyên thứ tự
        var sorted = new List<Task>(tasks);
        for (int i = 1; i < sorted.Count; i++)
        {
            Task key = sorted[i];
            int j = i - 1;
            while (j >= 0 && sorted[j].time > key.time) { sorted[j + 1] = sorted[j]; j--; }
            sorted[j + 1] = key;
        }
        tasks = sorted;
    }

    public static string FormatTime(float t)
    {
        int h = Mathf.FloorToInt(t);
        int m = Mathf.Clamp(Mathf.RoundToInt((t - h) * 60f), 0, 59);
        return $"{h:00}:{m:00}";
    }
}
