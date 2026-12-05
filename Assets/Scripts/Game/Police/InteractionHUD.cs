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
        InterrogationOpen = true;
    }

    public static void InterrogationMessage(string text, bool end)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _log.Add(text);
            if (end) ShowToast(text);
        }
        if (end) InterrogationOpen = false;
    }

    public static void Close()
    {
        if (InterrogationOpen && Game.localPlayer != null)
        {
            Player me = Game.localPlayer.GetComponent<Player>();
            if (me != null) me.RequestInterrogationChoice(_npcId, 3);
        }
        InterrogationOpen = false;
    }

    /// <summary>Gọi từ nút lựa chọn trên PlayerUI.</summary>
    public static void Choose(int choice)
    {
        if (!InterrogationOpen || Game.localPlayer == null) return;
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

    /// <summary>Gọi mỗi frame từ PlayerUI.Update: cập nhật toàn bộ HUD police.</summary>
    public static void Tick(PlayerUI ui)
    {
        // Tự đóng nếu NPC biến mất
        if (InterrogationOpen)
        {
            var runner = Object.FindFirstObjectByType<NetworkRunner>();
            if (runner == null || !runner.TryFindObject(_npcId, out NetworkObject _))
                InterrogationOpen = false;
        }

        string title = "", log = "";
        if (InterrogationOpen)
        {
            title = $"Interrogation — {_npcName}";
            log = string.Join("\n", _log.GetRange(Mathf.Max(0, _log.Count - LogLines), Mathf.Min(LogLines, _log.Count)));
        }

        ui.SetPoliceHUD(
            $"Reputation: {ReputationSystem.Value}\nDaily income: ${ReputationSystem.DailyIncome}",
            InterrogationOpen ? null : InteractionSystem.CurrentPrompt,
            InterrogationOpen, title, log);
    }
}
