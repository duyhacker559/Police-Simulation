using System;
using UnityEngine;

/// <summary>
/// Điểm uy tín của cả đội. Chỉ host được thay đổi (Add); giá trị được broadcast qua
/// GameManager nên mọi máy (kể cả host mới sau migration) đều giữ bản sao.
/// </summary>
public static class ReputationSystem
{
    public static int Value { get; private set; }

    /// <summary>(giá trị mới, thay đổi, lý do)</summary>
    public static event Action<int, int, string> Changed;

    private static ReputationConfig _config;
    public static ReputationConfig Config
    {
        get
        {
            if (_config == null)
            {
                _config = Resources.Load<ReputationConfig>("Add/ReputationConfig");
                if (_config == null)
                {
                    Debug.LogWarning("[Reputation] Không tìm thấy asset Resources/Add/ReputationConfig -> đang dùng giá trị MẶC ĐỊNH (gameOverReputation = -1, hễ âm là thua). Đặt asset đúng đường dẫn Assets/**/Resources/Add/ReputationConfig.asset");
                    _config = ScriptableObject.CreateInstance<ReputationConfig>();
                }
            }
            return _config;
        }
    }

    private static bool IsHost =>
        GameManager.Instance != null && GameManager.Instance.Runner != null && GameManager.Instance.Runner.IsServer;

    public static void Reset()
    {
        Value = Config.startReputation;
        Debug.Log($"[Reputation] Config '{Config.name}': start={Config.startReputation}, min={Config.minReputation}, gameOver={Config.gameOverReputation} (bật={Config.reputationGameOver}), max={Config.maxReputation}");
        Changed?.Invoke(Value, 0, "reset");
    }

    /// <summary>
    /// Host: cộng/trừ uy tín rồi đồng bộ cho mọi máy.
    /// source (Player/HealthSystem/...) = người gây ra hành động: nếu là Player thì áp hệ số uy tín của class.
    /// </summary>
    public static void Add(int delta, string reason = null, Component source = null)
    {
        if (delta == 0 || !IsHost) return;

        Player actor = source != null ? source.GetComponentInParent<Player>() : null;
        if (actor != null) delta = actor.ScaleReputation(delta);
        if (delta == 0) return;

        // Sàn uy tín không được cao hơn ngưỡng thua, nếu không sẽ không bao giờ chạm tới ngưỡng
        int floor = Config.reputationGameOver ? Mathf.Min(Config.minReputation, Config.gameOverReputation) : Config.minReputation;
        int next = Mathf.Clamp(Value + delta, floor, Config.maxReputation);
        int applied = next - Value;
        if (applied == 0) return;

        Value = next;
        Changed?.Invoke(Value, applied, reason);
        GameManager.Instance.BroadcastReputation(Value, applied, reason ?? "");

        // THUA khi uy tín xuống ngưỡng
        CheckGameOver();
    }

    /// <summary>Uy tín đang ở/ dưới ngưỡng thua (gameOverReputation) và luật thua theo uy tín đang bật.</summary>
    public static bool IsGameOverValue => Config.reputationGameOver && Value <= Config.gameOverReputation;

    /// <summary>Host: nếu uy tín đã ở ngưỡng thua thì kết thúc ván. An toàn khi gọi nhiều lần (GameManager.TriggerGameOver chỉ chạy một lần).</summary>
    public static void CheckGameOver()
    {
        if (!IsHost || !IsGameOverValue) return;
        GameManager.Instance.TriggerGameOver("Your reputation has collapsed. The department is shutting you down.");
    }

    /// <summary>Client: nhận giá trị từ host.</summary>
    public static void ApplyFromHost(int value, int delta, string reason)
    {
        Value = value;
        Changed?.Invoke(Value, delta, reason);
    }

    public static int DailyIncome =>
        Mathf.Max(0, Mathf.RoundToInt(Config.baseIncome + Mathf.Max(0, Value) * Config.incomePerReputation));

    /// <summary>Host gọi khi sang ngày mới: phát tiền cho mọi người chơi.</summary>
    public static void PayDailyIncome(int day)
    {
        if (!IsHost || Game.g_players == null) return;

        int income = DailyIncome;
        foreach (Transform t in Game.g_players.transform)
        {
            Player p = t.GetComponent<Player>();
            if (p != null) p.UpdateCash(p.cash + income);
        }

        GameManager.Instance.NotifyAll($"Day {day}: daily income ${income} (Reputation {Value})");
    }
}
