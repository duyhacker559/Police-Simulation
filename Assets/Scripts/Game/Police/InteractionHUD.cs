using Fusion;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Logic HUD của Police Simulation (gợi ý tương tác, uy tín, thông báo, thẩm vấn).
/// Không tự tạo UI: mọi object UI là SerializeField trên PlayerUI (mục "Police UI"),
/// gắn trong Inspector; class này chỉ giữ trạng thái và đẩy dữ liệu vào PlayerUI.Instance.
/// </summary>
public static class InteractionHUD
{
    private const int LogLines = 8;

    // Thẩm vấn
    public static bool InterrogationOpen { get; private set; }
    public static bool UseExternalUI { get; set; }

    public static event System.Action<NetworkId, string> InterrogationOpened;
    public static event System.Action<string, bool> InterrogationMessageReceived;
    public static event System.Action InterrogationClosed;

    public static NetworkId CurrentNpcId => _npcId;
    public static string CurrentNpcName => _npcName;

    /// <summary>Thời gian chờ (giây) giữa 2 lần bấm nút preset khi thẩm vấn. PlayerUI ghi đè từ Inspector.</summary>
    public static float ChoiceCooldown = 5f;

    /// <summary>Nút "End conversation" luôn bấm được, không bị cooldown.</summary>
    private const int EndChoiceIndex = 3;

    private static float _choiceReadyTime;

    /// <summary>Số giây còn lại trước khi bấm được nút preset tiếp theo (0 = bấm được).</summary>
    public static float ChoiceCooldownRemaining => Mathf.Max(0f, _choiceReadyTime - Time.unscaledTime);

    private static NetworkId _npcId;
    private static string _npcName;
    private static readonly List<string> _log = new List<string>();

    /// <summary>Thông báo: dùng chung hệ thống PlayerUI.PrintNotif (Notif_UI / Notif_Prefab).</summary>
    public static void ShowToast(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (PlayerUI.Instance != null) PlayerUI.Instance.PrintNotif(text);
        else Debug.Log("[Toast] " + text);
    }

    public static void OpenInterrogation(NetworkId npcId, string npcName)
    {
        _npcId = npcId;
        _npcName = npcName;
        _log.Clear();
        _log.Add($"You start questioning {npcName}.");
        _choiceReadyTime = 0f; // mỗi lần mở thẩm vấn: lượt đầu bấm ngay
        InterrogationOpen = true;
        InterrogationOpened?.Invoke(npcId, npcName);
    }

    public static void InterrogationMessage(string text, bool end)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _log.Add(text);
            if (end) ShowToast(text);
        }
        InterrogationMessageReceived?.Invoke(text, end);
        if (end)
        {
            InterrogationOpen = false;
            InterrogationClosed?.Invoke();
        }
    }

    public static void Close()
    {
        if (InterrogationOpen && Game.localPlayer != null)
        {
            Player me = Game.localPlayer.GetComponent<Player>();
            if (me != null) me.RequestInterrogationChoice(_npcId, 3);
        }
        InterrogationOpen = false;
        InterrogationClosed?.Invoke();
    }

    /// <summary>Gọi từ nút lựa chọn trên PlayerUI.</summary>
    public static void Choose(int choice)
    {
        if (!InterrogationOpen || Game.localPlayer == null) return;

        if (choice != EndChoiceIndex)
        {
            float remaining = ChoiceCooldownRemaining;
            if (remaining > 0f)
            {
                ShowToast($"Đợi {Mathf.CeilToInt(remaining)}s nữa mới hỏi tiếp được.");
                return;
            }
            _choiceReadyTime = Time.unscaledTime + ChoiceCooldown;
        }

        Player me = Game.localPlayer.GetComponent<Player>();
        if (me != null) me.RequestInterrogationChoice(_npcId, choice);
    }

    /// <summary>Gửi một câu chat tới NPC đang thẩm vấn. Câu phải có ít nhất 2 từ.</summary>
    public static bool SendChat(string text)
    {
        if (!InterrogationOpen || Game.localPlayer == null) return false;

        text = (text ?? "").Trim();
        if (text.Length > Npc.MaxChatLength)
        {
            ShowToast($"Câu hỏi không được vượt quá {Npc.MaxChatLength} ký tự.");
            return false;
        }

        if (ClueData.WordCount(ClueData.Fold(text)) < 2)
        {
            ShowToast("Say at least two words.");
            return false;
        }

        _log.Add("You: " + text);
        Player me = Game.localPlayer.GetComponent<Player>();
        if (me != null) me.RequestInterrogationChat(_npcId, text);
        return true;
    }

    public static bool SendAiTurn(string text, string activeEvidenceId, int proposedPrice)
    {
        if (!InterrogationOpen || Game.localPlayer == null) return false;

        text = (text ?? "").Trim();
        if (string.IsNullOrEmpty(text)) return false;

        _log.Add("You: " + text);
        Player me = Game.localPlayer.GetComponent<Player>();
        if (me != null) me.RequestAiInterrogationTurn(_npcId, text, activeEvidenceId ?? "", proposedPrice);
        return true;
    }

    public static bool AcceptAiDeal(string dealId)
    {
        if (!InterrogationOpen || Game.localPlayer == null || string.IsNullOrWhiteSpace(dealId)) return false;
        Player me = Game.localPlayer.GetComponent<Player>();
        if (me == null) return false;
        me.RequestAcceptAiDeal(_npcId, dealId.Trim());
        return true;
    }

    /// <summary>Gọi mỗi frame từ PlayerUI.Update: cập nhật toàn bộ HUD police.</summary>
    public static void Tick(PlayerUI ui)
    {
        // Tự đóng nếu NPC biến mất
        if (InterrogationOpen)
        {
            var runner = Object.FindFirstObjectByType<NetworkRunner>();
            if (runner == null || !runner.TryFindObject(_npcId, out NetworkObject _))
            {
                InterrogationOpen = false;
                InterrogationClosed?.Invoke();
            }
        }

        string title = "", log = "";
        if (InterrogationOpen)
        {
            title = $"Interrogation — {_npcName}";
            log = string.Join("\n", _log.GetRange(Mathf.Max(0, _log.Count - LogLines), Mathf.Min(LogLines, _log.Count)));
        }

        bool showLegacyUi = InterrogationOpen && !UseExternalUI;
        ui.SetPoliceHUD(
            $"Reputation: {ReputationSystem.Value}",
            InterrogationOpen ? null : InteractionSystem.CurrentPrompt,
            showLegacyUi, title, log);
    }
}
