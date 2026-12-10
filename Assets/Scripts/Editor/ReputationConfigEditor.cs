#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Inspector cho ReputationConfig: giữ inspector mặc định + kiểm tra các mốc uy tín / xác suất.</summary>
[CustomEditor(typeof(ReputationConfig))]
public class ReputationConfigEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var c = (ReputationConfig)target;

        EditorGUILayout.Space();
        if (c.minReputation > c.maxReputation)
            EditorGUILayout.HelpBox("Min Reputation lớn hơn Max Reputation.", MessageType.Error);
        if (c.startReputation < c.minReputation || c.startReputation > c.maxReputation)
            EditorGUILayout.HelpBox("Start Reputation nằm ngoài [Min, Max].", MessageType.Warning);
        if (c.reputationGameOver)
        {
            if (c.gameOverReputation >= c.startReputation)
                EditorGUILayout.HelpBox("Game Over Reputation ≥ Start Reputation: thua ngay từ đầu ván.", MessageType.Error);
            if (c.minReputation > c.gameOverReputation)
                EditorGUILayout.HelpBox("Min Reputation cao hơn Game Over Reputation: uy tín bị chặn ở Min nên không bao giờ chạm mốc thua " +
                    "(hệ thống vẫn hạ sàn xuống mốc thua, nhưng nên đặt Min ≤ Game Over).", MessageType.Warning);
        }
        if (c.threatCost < 0 || c.jailThreatCost < 0)
            EditorGUILayout.HelpBox("Chi phí đe doạ âm sẽ CỘNG uy tín.", MessageType.Warning);
        if (c.jailThreatChance < c.threatChance)
            EditorGUILayout.HelpBox("Dọa tống ngục có tỉ lệ thấp hơn đe doạ thường, nên kiểm tra lại.", MessageType.Info);
        if (c.donationCashPerStep <= 0 || c.donationReputationPerStep <= 0)
            EditorGUILayout.HelpBox("Donation step phải > 0, nếu không đổi tiền lấy uy tín sẽ hỏng.", MessageType.Warning);
        if (c.buildingDamagePerReputation <= 0f)
            EditorGUILayout.HelpBox("Building Damage Per Reputation phải > 0 (chia cho 0).", MessageType.Error);
        if (c.buildingPenaltyInterval <= 0f)
            EditorGUILayout.HelpBox("Building Penalty Interval nên > 0.", MessageType.Warning);
    }
}
#endif
