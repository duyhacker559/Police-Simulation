using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gói tội phạm (giống ItemPackage / EnemyPackage của DayNightCycle2D): CriminalSystem dùng gói này để
/// biến một NPC vô tội thành tội phạm và rải đầu mối quanh zone của NPC đó.
/// </summary>
[CreateAssetMenu(fileName = "CriminalPackage", menuName = "Items/CriminalPackage")]
public class CriminalPackage : ScriptableObject
{
    [System.Serializable]
    public class ClueEntry
    {
        public ClueData clue;
        [Min(1)] public int amount = 1;
    }

    public enum DeadlineEnd
    {
        Detected,   // hết giờ nếu NPC chưa bị phát hiện (đủ điểm đầu mối)
        Arrested    // hết giờ nếu NPC chưa bị bắt giữ (nộp ở đồn)
    }

    [Header("Vụ án")]
    [Tooltip("Tên vụ án, ghi trong vật chứng (đầu mối) — KHÔNG ghi tên nghi phạm. Trống = tên asset")]
    public string caseName = "";

    [Header("Giới hạn thời gian")]
    [Tooltip("Số GIỜ TRONG GAME để tìm ra tội phạm (24 giờ = 1 ngày). 0 = không giới hạn")]
    [Min(0f)] public float timeLimitHours = 0f;
    [Tooltip("Thế nào là 'tìm ra': bị phát hiện hay bị bắt")]
    public DeadlineEnd deadlineEnd = DeadlineEnd.Detected;
    [Tooltip("Uy tín bị trừ khi hết giờ mà chưa tìm ra")]
    [Min(0)] public int failReputationPenalty = 10;
    [Tooltip("Hết giờ: tội phạm trốn thoát (NPC biến mất cùng đầu mối còn trên đất). Tắt = NPC vẫn ở lại nhưng không còn đồng hồ")]
    public bool escapeOnTimeout = true;

    public string CaseName => string.IsNullOrEmpty(caseName) ? name : caseName;

    [Header("Đầu mối")]
    [Tooltip("Mỗi phần tử: loại đầu mối và số lượng sẽ được tạo cho NPC")]
    public List<ClueEntry> clues = new List<ClueEntry>();

    [Header("Phát hiện")]
    [Tooltip("Tổng điểm đầu mối tối thiểu để NPC bị phát hiện: lúc đó NPC sẵn sàng chạy trốn, đầu hàng hoặc đánh trả, " +
             "và các đầu mối còn lại bị xoá")]
    public int detectionPoints = 50;

    [Header("Tính cách")]
    [Tooltip("Độ lì lợm (0..1) gán vào Bravery của NPC: càng cao càng khó đầu hàng / khai báo, dễ đánh trả")]
    [Range(0f, 1f)] public float stubbornness = 0.5f;

    [Tooltip("Người chơi có uy tín >= giá trị này thì NPC bị phát hiện sẽ đầu hàng ngay (0 = tắt)")]
    public int reputationThreshold = 100;

    public int TotalPoints
    {
        get
        {
            int sum = 0;
            foreach (ClueEntry e in clues)
                if (e != null && e.clue != null) sum += e.clue.points * Mathf.Max(1, e.amount);
            return sum;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (clues.Count > 0 && TotalPoints < detectionPoints)
            Debug.LogWarning($"[CriminalPackage] '{name}': tổng điểm đầu mối ({TotalPoints}) nhỏ hơn detectionPoints ({detectionPoints}) — NPC sẽ không bao giờ bị phát hiện.", this);
    }
#endif
}
