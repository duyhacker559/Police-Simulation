using UnityEngine;

/// <summary>
/// Cấu hình hệ thống uy tín. Tạo asset tại Resources/Add/ReputationConfig
/// (Create → Items → ReputationConfig). Không có asset thì dùng giá trị mặc định.
/// </summary>
[CreateAssetMenu(fileName = "ReputationConfig", menuName = "Items/ReputationConfig")]
public class ReputationConfig : ScriptableObject
{
    [Header("Range")]
    public int startReputation = 0;
    public int minReputation = -100;
    public int maxReputation = 1000;

    [Header("Daily income (tiền cho mỗi người chơi mỗi ngày mới)")]
    public int baseIncome = 50;
    public float incomePerReputation = 0.5f;

    [Header("Dân thường")]
    public int civilianThreatPenalty = 2;      // đe doạ dân thường khi thẩm vấn

    [Header("Nhân chứng (NPC down nằm ngoài đường)")]
    public float witnessInterval = 3f;         // nhịp kiểm tra
    public int witnessPenalty = 2;             // trừ mỗi nhịp có người thấy
    public float witnessRadius = 8f;           // NPC khác nhìn thấy trong bán kính này
    public float policeSafeRadius = 10f;       // có người chơi (cảnh sát) trong bán kính này thì không bị trừ

    [Header("Đổi tiền lấy uy tín (BlackSmith.canExchangeCashForRep: tiền = BlackSmithData.cost)")]
    public int donationCashPerStep = 50;
    public int donationReputationPerStep = 5;
}
