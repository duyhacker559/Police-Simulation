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
    public int minReputation = -500;
    [Tooltip("Uy tín xuống tới mức này (hoặc thấp hơn) là THUA cả ván. -1 = hễ uy tín âm là thua (phải thấp hơn startReputation, nếu không vừa vào ván đã thua). Tắt bằng cách bỏ tick Reputation Game Over")]
    public int gameOverReputation = -1;
    public bool reputationGameOver = true;
    public int maxReputation = 1000;

    [Header("Daily income (tiền cho mỗi người chơi mỗi ngày mới)")]
    public int baseIncome = 50;
    public float incomePerReputation = 0.5f;

    [Header("Dân thường")]
    public int civilianThreatPenalty = 2;      // đe doạ dân thường khi thẩm vấn

    [Header("Ép khai đầu mối (thẩm vấn tội phạm — tiêu uy tín để NPC khai ra một đầu mối)")]
    [Tooltip("Uy tín phải trả cho mỗi lần Đe doạ (trả dù thành công hay không; không đủ uy tín thì không dùng được)")]
    public int threatCost = 3;
    [Range(0f, 1f)] public float threatChance = 0.6f;          // tỉ lệ khai khi đe doạ (trước khi trừ độ lì lợm)
    [Tooltip("Uy tín phải trả cho mỗi lần dọa tống vào ngục")]
    public int jailThreatCost = 8;
    [Range(0f, 1f)] public float jailThreatChance = 0.95f;     // tỉ lệ khai khi dọa tống ngục (trước khi trừ độ lì lợm)
    [Tooltip("Độ lì lợm (Bravery 0..1) của NPC nhân với hệ số này rồi TRỪ vào tỉ lệ khai")]
    [Range(0f, 1f)] public float pressureBraveryResist = 0.5f;

    [Header("Nhân chứng (NPC down nằm ngoài đường)")]
    public float witnessInterval = 3f;         // nhịp kiểm tra
    public int witnessPenalty = 2;             // trừ MỘT lần duy nhất khi có người phát hiện xác (sau đó hiện marker + nhiệm vụ, không trừ lặp lại)
    public float witnessRadius = 8f;           // NPC khác nhìn thấy trong bán kính này
    public float policeSafeRadius = 10f;       // có người chơi (cảnh sát) trong bán kính này thì không bị trừ

    [Header("Đổi tiền lấy uy tín (BlackSmith.canExchangeCashForRep: tiền = BlackSmithData.cost)")]
    public int donationCashPerStep = 50;
    public int donationReputationPerStep = 5;

    [Header("Dân thường bị tấn công khi đội ở quá xa")]
    [Tooltip("Dân thường bị tấn công (bởi tội phạm / enemy) mà KHÔNG có người chơi nào trong bán kính này → bị trừ uy tín MỘT lần, rồi hiện marker + nhiệm vụ")]
    public float attackedFarRadius = 25f;
    public int attackedFarPenalty = 2;
    [Tooltip("Dân bị tấn công nhưng chưa gục: nhiệm vụ tự hết sau chừng này giờ game nếu không ai tới (không trừ thêm uy tín). Dân đã gục thì nhiệm vụ giữ tới khi được cứu")]
    public float attackedIncidentHours = 6f;

    [Header("Building (máu vô hạn: sát thương nhận vào được quy ra uy tín)")]
    [Tooltip("Cứ chừng này sát thương lên Building thì trừ 1 uy tín (tích luỹ, không bị làm tròn mất)")]
    public float buildingDamagePerReputation = 10f;
    [Tooltip("Gộp sát thương trong khoảng này (giây) rồi mới trừ uy tín một lần, tránh spam thông báo")]
    public float buildingPenaltyInterval = 1f;
    [Tooltip("Tối đa uy tín bị trừ trong MỘT lần gộp. 0 = không giới hạn")]
    public int buildingMaxPenaltyPerInterval = 0;
}
