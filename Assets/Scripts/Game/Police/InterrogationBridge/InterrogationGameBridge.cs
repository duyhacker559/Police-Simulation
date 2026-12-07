using System;
using System.Threading.Tasks;
using PoliceInterrogation;
using UnityEngine;

/// <summary>
/// Thin Fusion bridge inside InterrogationSystem.prefab.
/// Routes Npc/Player/EvidenceItem events on Host to InterrogationSessionRunner and pushes RPC updates back.
/// </summary>
public sealed class InterrogationGameBridge : MonoBehaviour
{
    public static InterrogationGameBridge Instance { get; private set; }

    [SerializeField] private InterrogationSessionRunner runner;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (runner == null) runner = GetComponent<InterrogationSessionRunner>();

        Npc.InterrogationStarted += OnNpcInterrogationStarted;
        Npc.AsyncAiTurnHandler = HandleNpcTurn;
        EvidenceItem.Collected += OnEvidenceCollected;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Npc.InterrogationStarted -= OnNpcInterrogationStarted;
        if (Npc.AsyncAiTurnHandler == HandleNpcTurn) Npc.AsyncAiTurnHandler = null;
        EvidenceItem.Collected -= OnEvidenceCollected;
    }

    private void OnEvidenceCollected(string evidenceId)
    {
        runner?.CollectEvidence(evidenceId);
    }

    private void OnNpcInterrogationStarted(Npc npc, Player player)
    {
        if (npc == null || player == null) return;

        string profileId = npc.InterrogationProfileId;
        if (runner == null || !runner.HasNpcProfile(profileId))
        {
            player.Rpc_SyncAiInterrogation(
                profileId,
                0f, 0f, player.cash,
                "Standard", "neutral", string.Empty, string.Empty,
                isAiMode: false);
            return;
        }

        AiNpcSnapshot snap = runner.GetNpcSnapshot(profileId, player.cash);
        player.Rpc_SyncAiInterrogation(
            profileId,
            snap.Fear,
            snap.Trust,
            player.cash,
            snap.Strategy,
            snap.Emotion,
            snap.CollectedEvidenceCsv,
            string.Empty,
            isAiMode: true);
    }

    private bool HandleNpcTurn(Npc npc, Player player, string text, string activeEvidenceId, int proposedPrice)
    {
        if (runner == null || npc == null) return false;
        string profileId = npc.InterrogationProfileId;
        if (!runner.HasNpcProfile(profileId))
        {
            return false;
        }

        _ = ExecuteAiTurnAsync(npc, player, profileId, text, activeEvidenceId, proposedPrice);
        return true;
    }

    private async Task ExecuteAiTurnAsync(
        Npc npc,
        Player player,
        string profileId,
        string playerText,
        string activeEvidenceId,
        int proposedPrice)
    {
        if (runner.IsBusy)
        {
            npc.SayToTalker(player, "(Please wait a moment before asking again.)");
            return;
        }

        try
        {
            AiTurnOutcome outcome = await runner.ExecuteTurnAsync(
                profileId,
                playerText,
                activeEvidenceId,
                proposedPrice,
                player.cash);

            if (npc == null || player == null || !npc.IsTalkingTo(player))
            {
                return;
            }

            if (outcome.UpdatedCurrency != player.cash)
            {
                player.UpdateCash(outcome.UpdatedCurrency);
            }

            if (outcome.ProgressionUnlocked)
            {
                player.Rpc_Toast("New case lead unlocked!");
            }

            npc.SayToTalker(player, $"{npc.DisplayName}: {outcome.Reply}", outcome.ShouldEndConversation);

            player.Rpc_SyncAiInterrogation(
                profileId,
                outcome.Fear,
                outcome.Trust,
                player.cash,
                outcome.Strategy,
                outcome.Emotion,
                outcome.CollectedEvidenceCsv,
                outcome.DealSummary,
                isAiMode: true);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[InterrogationGameBridge] AI turn rolled back: {ex.Message}");
            if (npc != null && player != null && npc.IsTalkingTo(player))
            {
                npc.SayToTalker(player, $"{npc.DisplayName}: (...I can't answer right now. Check AI server.)");
            }
        }
    }
}
