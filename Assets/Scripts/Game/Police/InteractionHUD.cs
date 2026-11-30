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
    public struct EvidenceOption
    {
        public string id;
        public string displayName;
    }

    private const int LogLines = 8;

    // Thẩm vấn
    public static bool InterrogationOpen { get; private set; }
    public static bool IsLlmMode { get; private set; }
    public static bool IsLlmBusy { get; private set; }
    public static string LlmStatus { get; private set; } = "";
    public static string StatementLogText { get; private set; } = "";
    public static string DebugSummary { get; private set; } = "";
    public static readonly List<EvidenceOption> AvailableEvidence = new List<EvidenceOption>();
    public static readonly List<EvidenceOption> TeamCollectedEvidence = new List<EvidenceOption>();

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
        IsLlmMode = false;
        IsLlmBusy = false;
        LlmStatus = "";
        StatementLogText = "";
        DebugSummary = "";
        AvailableEvidence.Clear();
        _log.Clear();
        _log.Add($"You start questioning {npcName}.");
        InterrogationOpen = true;
    }

    public static void OpenLlmInterrogation(
        NetworkId npcId,
        string npcName,
        string historyPayload,
        string statementsPayload,
        string evidencePayload,
        string debugPayload)
    {
        _npcId = npcId;
        _npcName = npcName;
        IsLlmMode = true;
        IsLlmBusy = false;
        LlmStatus = "";
        StatementLogText = statementsPayload ?? "";
        DebugSummary = debugPayload ?? "";
        ParseEvidenceList(evidencePayload, AvailableEvidence);

        _log.Clear();
        if (!string.IsNullOrEmpty(historyPayload))
        {
            string[] lines = historyPayload.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                if (!string.IsNullOrEmpty(lines[i])) _log.Add(lines[i]);
        }
        if (_log.Count == 0)
            _log.Add($"Bắt đầu thẩm vấn {npcName}.");

        InterrogationOpen = true;
    }

    public static void SetLlmStatus(string statusText, bool isBusy)
    {
        LlmStatus = statusText ?? "";
        IsLlmBusy = isBusy;
    }

    public static void ApplyLlmTurnResult(
        string npcReply,
        string statementsPayload,
        string evidencePayload,
        string debugPayload,
        bool isError)
    {
        IsLlmBusy = false;
        LlmStatus = "";
        if (!string.IsNullOrEmpty(npcReply))
        {
            _log.Add(isError ? npcReply : $"{_npcName}: {npcReply}");
            if (isError) ShowToast(npcReply);
        }

        StatementLogText = statementsPayload ?? "";
        DebugSummary = debugPayload ?? "";
        ParseEvidenceList(evidencePayload, AvailableEvidence);
    }

    public static void SyncCollectedEvidence(string evidencePayload)
    {
        ParseEvidenceList(evidencePayload, TeamCollectedEvidence);
    }

    public static void InterrogationMessage(string text, bool end)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _log.Add(text);
            if (end) ShowToast(text);
        }
        if (end) CloseLocalOnly();
    }

    public static void Close()
    {
        if (InterrogationOpen && Game.localPlayer != null)
        {
            Player me = Game.localPlayer.GetComponent<Player>();
            if (me != null)
            {
                if (IsLlmMode) me.RequestCloseInterrogation(_npcId);
                else me.RequestInterrogationChoice(_npcId, 3);
            }
        }
        CloseLocalOnly();
    }

    private static void CloseLocalOnly()
    {
        InterrogationOpen = false;
        IsLlmMode = false;
        IsLlmBusy = false;
        LlmStatus = "";
    }

    /// <summary>Gọi từ nút lựa chọn trên PlayerUI.</summary>
    public static void Choose(int choice)
    {
        if (!InterrogationOpen || Game.localPlayer == null) return;
        if (IsLlmMode)
        {
            if (choice != 0 && choice != 1 && choice != 2)
                Close();
            return;
        }
        Player me = Game.localPlayer.GetComponent<Player>();
        if (me != null) me.RequestInterrogationChoice(_npcId, choice);
    }

    /// <summary>Gửi một câu chat tới NPC đang thẩm vấn. Câu phải có ít nhất 2 từ.</summary>
    public static bool SendChat(string text)
    {
        if (!InterrogationOpen || Game.localPlayer == null) return false;
        if (IsLlmMode && IsLlmBusy)
        {
            ShowToast("Đang chờ NPC trả lời...");
            return false;
        }

        text = (text ?? "").Trim();
        if (text.Length > Npc.MaxChatLength)
        {
            ShowToast($"Câu hỏi không được vượt quá {Npc.MaxChatLength} ký tự.");
            return false;
        }

        if (ClueData.WordCount(ClueData.Fold(text)) < 2)
        {
            ShowToast(IsLlmMode ? "Hãy nhập ít nhất 2 từ." : "Say at least two words.");
            return false;
        }

        _log.Add((IsLlmMode ? "Bạn: " : "You: ") + text);
        Player me = Game.localPlayer.GetComponent<Player>();
        if (me != null) me.RequestInterrogationChat(_npcId, text);
        return true;
    }

    public static bool PresentEvidence(string evidenceId, string customQuestion = null)
    {
        if (!InterrogationOpen || !IsLlmMode || IsLlmBusy || Game.localPlayer == null) return false;
        if (string.IsNullOrEmpty(evidenceId)) return false;

        string label = evidenceId;
        for (int i = 0; i < AvailableEvidence.Count; i++)
        {
            if (AvailableEvidence[i].id == evidenceId)
            {
                label = AvailableEvidence[i].displayName;
                break;
            }
        }

        string text = (customQuestion ?? "").Trim();
        if (string.IsNullOrEmpty(text))
            text = $"Tôi trình {label} này, anh giải thích thế nào?";

        if (text.Length > Npc.MaxChatLength)
        {
            ShowToast($"Câu hỏi không được vượt quá {Npc.MaxChatLength} ký tự.");
            return false;
        }

        _log.Add($"Bạn [Trình {evidenceId}]: {text}");
        Player me = Game.localPlayer.GetComponent<Player>();
        if (me != null) me.RequestPresentEvidence(_npcId, evidenceId, text);
        return true;
    }

    private static void ParseEvidenceList(string payload, List<EvidenceOption> target)
    {
        target.Clear();
        if (string.IsNullOrEmpty(payload)) return;

        string[] lines = payload.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            string[] parts = lines[i].Split('|');
            target.Add(new EvidenceOption
            {
                id = parts[0].Trim(),
                displayName = parts.Length > 1 ? parts[1].Trim() : parts[0].Trim()
            });
        }
    }

    /// <summary>Gọi mỗi frame từ PlayerUI.Update: cập nhật toàn bộ HUD police.</summary>
    public static void Tick(PlayerUI ui)
    {
        // Tự đóng nếu NPC biến mất
        if (InterrogationOpen)
        {
            var runner = Object.FindFirstObjectByType<NetworkRunner>();
            if (runner == null || !runner.TryFindObject(_npcId, out NetworkObject _))
                CloseLocalOnly();
        }

        string title = "", log = "";
        if (InterrogationOpen)
        {
            title = IsLlmMode ? $"Thẩm vấn — {_npcName}" : $"Interrogation — {_npcName}";
            log = string.Join("\n", _log.GetRange(Mathf.Max(0, _log.Count - LogLines), Mathf.Min(LogLines, _log.Count)));
        }

        ui.SetPoliceHUD(
            $"Reputation: {ReputationSystem.Value}\nDaily income: ${ReputationSystem.DailyIncome}",
            InterrogationOpen ? null : InteractionSystem.CurrentPrompt,
            InterrogationOpen, title, log);
    }
}
