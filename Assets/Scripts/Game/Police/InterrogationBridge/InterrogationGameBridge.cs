using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PoliceInterrogation;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Thin Fusion bridge inside InterrogationSystem.prefab.
/// Routes Npc/Player/MajorCaseSystem events on Host to InterrogationSessionRunner and pushes RPC updates back.
/// </summary>
public sealed class InterrogationGameBridge : MonoBehaviour
{
    public static InterrogationGameBridge Instance { get; private set; }

    [SerializeField] private InterrogationSessionRunner runner;
    [SerializeField] private GameObject evidencePrefab;

    [Header("Test Spawner (Debug Only)")]
    [Tooltip("Designated world point where all Case NPCs & Evidence spawn. Leave empty to use Fallback Spawn Point or near Local Player.")]
    public Transform testSpawnPoint;
    public Vector3 fallbackSpawnPoint;
    [Min(1f)] public float spawnSpacing = 2.2f;
    [Min(1f)] public float evidenceSpawnSpacing = 1.8f;
    public KeyCode spawnHotkey = KeyCode.None;
    public bool showQuickSpawnButton = false;

    private CancellationTokenSource _caseCts;
    private string _activeRunId = string.Empty;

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
        Player.AiDealAcceptRequested += HandleAcceptDealRequest;
        EvidenceItem.Collected += OnEvidenceCollected;

        MajorCaseSystem.CaseStarted += OnMajorCaseStarted;
        MajorCaseSystem.NodeCompleted += OnMajorCaseNodeCompleted;
        MajorCaseSystem.CaseEnded += OnMajorCaseEnded;

        if (MajorCaseSystem.IsActive && MajorCaseSystem.Current != null)
        {
            OnMajorCaseStarted(MajorCaseSystem.Current, MajorCaseSystem.CurrentRunId);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Npc.InterrogationStarted -= OnNpcInterrogationStarted;
        if (Npc.AsyncAiTurnHandler == HandleNpcTurn) Npc.AsyncAiTurnHandler = null;
        Player.AiDealAcceptRequested -= HandleAcceptDealRequest;
        EvidenceItem.Collected -= OnEvidenceCollected;

        MajorCaseSystem.CaseStarted -= OnMajorCaseStarted;
        MajorCaseSystem.NodeCompleted -= OnMajorCaseNodeCompleted;
        MajorCaseSystem.CaseEnded -= OnMajorCaseEnded;

        CancelActiveCaseWork();
    }

    private void CancelActiveCaseWork()
    {
        if (_caseCts != null)
        {
            try { _caseCts.Cancel(); } catch { }
            _caseCts.Dispose();
            _caseCts = null;
        }
        _activeRunId = string.Empty;
    }

    private void OnMajorCaseStarted(MajorCaseData data, string runId)
    {
        CancelActiveCaseWork();
        _activeRunId = runId ?? string.Empty;
        _caseCts = new CancellationTokenSource();

        if (runner == null) return;

        if (data != null && data.HasAiNodes && data.aiCase != null)
        {
            _ = runner.LoadCaseAsync(data.aiCase, _activeRunId);
        }
        else
        {
            runner.UnloadCase();
        }
    }

    private void OnMajorCaseNodeCompleted(string nodeId, string evidenceLabel, bool isWorldObject)
    {
        if (runner == null || string.IsNullOrWhiteSpace(nodeId)) return;

        runner.CollectEvidenceForMajorNode(nodeId);

        MajorCaseData current = MajorCaseSystem.Current;
        MajorCaseData.Node node = current != null ? current.Find(nodeId) : null;
        if (node != null && node.CompletesByAiFacts)
        {
            runner.MarkFactsDiscovered(node.completeOnFactIds);
        }
    }

    private void OnMajorCaseEnded()
    {
        CancelActiveCaseWork();
        runner?.UnloadCase();
    }

    private void Update()
    {
        if (spawnHotkey != KeyCode.None &&
            !PlayerUI.isChatting &&
            !InteractionHUD.InterrogationOpen &&
            Input.GetKeyDown(spawnHotkey))
        {
            SpawnAllTestObjects();
        }
    }

    [ContextMenu("Spawn All Case NPCs + Evidence")]
    public void SpawnAllTestObjects()
    {
        Vector3 center = ResolveSpawnCenter();
        int npcs = SpawnAllInterrogationNpcsAt(center, showToast: false);
        int evs = SpawnAllCaseEvidenceAt(center + new Vector3(0f, -2.6f, 0f), showToast: false);
        InteractionHUD.ShowToast($"Spawned {npcs} Case NPCs & {evs} Evidence items.");
    }

    [ContextMenu("Spawn All Interrogation NPCs")]
    public int SpawnAllInterrogationNpcs()
    {
        return SpawnAllInterrogationNpcsAt(ResolveSpawnCenter());
    }

    [ContextMenu("Spawn All Case Evidence")]
    public int SpawnAllCaseEvidence()
    {
        return SpawnAllCaseEvidenceAt(ResolveSpawnCenter() + new Vector3(0f, -2.6f, 0f));
    }

    private Vector3 ResolveSpawnCenter()
    {
        if (testSpawnPoint != null) return testSpawnPoint.position;
        if (fallbackSpawnPoint != Vector3.zero) return fallbackSpawnPoint;
        if (Game.localPlayer != null) return Game.localPlayer.transform.position + new Vector3(0f, 3f, 0f);
        return Vector3.zero;
    }

    /// <summary>
    /// Host-only: spawns all Case NPCs from CaseDefinitionSO neatly around centerPos for fast testing.
    /// Skips NPCs already alive with the same InterrogationProfileId.
    /// </summary>
    public int SpawnAllInterrogationNpcsAt(Vector3 centerPos, bool skipIfAlreadyPresent = true, bool showToast = true)
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null || !gm.Runner.IsServer)
        {
            if (showToast) InteractionHUD.ShowToast("Spawn Test NPCs requires running as Host.");
            return 0;
        }

        if (runner == null)
        {
            if (showToast) InteractionHUD.ShowToast("InterrogationSessionRunner missing.");
            return 0;
        }

        List<AiNpcInfo> caseNpcs = runner.GetAllCaseNpcs();
        if (caseNpcs.Count == 0)
        {
            if (showToast) InteractionHUD.ShowToast("No NPCs configured in CaseDefinitionSO.");
            return 0;
        }

        int columns = Mathf.Min(3, caseNpcs.Count);
        int rows = Mathf.CeilToInt(caseNpcs.Count / (float)columns);
        int spawnedCount = 0;
        int alreadyCount = 0;

        for (int i = 0; i < caseNpcs.Count; i++)
        {
            AiNpcInfo info = caseNpcs[i];
            if (skipIfAlreadyPresent && IsNpcAlive(info.ProfileId))
            {
                alreadyCount++;
                continue;
            }

            if (Game.GetNpcData(info.ProfileId) == null)
            {
                Debug.LogWarning($"[InterrogationGameBridge] Missing NpcData '{info.ProfileId}' in Resources/Add/Npc. Run Tools/Interrogation/Create Case 001 NpcData Assets.");
                continue;
            }

            int col = i % columns;
            int row = i / columns;
            float offsetX = (col - (columns - 1) * 0.5f) * spawnSpacing;
            float offsetY = ((rows - 1) * 0.5f - row) * spawnSpacing;
            Vector3 desired = centerPos + new Vector3(offsetX, offsetY, 0f);

            if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                desired = new Vector3(hit.position.x, hit.position.y, 0f);
            }

            if (GameManager.SpawnNpc(info.ProfileId, desired, criminal: false, null))
            {
                if (GameManager.LastSpawnedNpc != null && !string.IsNullOrWhiteSpace(info.DisplayName))
                {
                    GameManager.LastSpawnedNpc.SetCustomName(info.DisplayName);
                }
                spawnedCount++;
            }
        }

        if (showToast)
        {
            InteractionHUD.ShowToast(alreadyCount > 0
                ? $"Spawned {spawnedCount} Case NPCs ({alreadyCount} already present)."
                : $"Spawned {spawnedCount} Case NPCs at {centerPos:F1}.");
        }
        return spawnedCount;
    }

    /// <summary>
    /// Host-only: spawns all Case Evidence items from CaseDefinitionSO neatly in front of centerPos.
    /// Skips items already collected in CaseState or already spawned in the world.
    /// </summary>
    public int SpawnAllCaseEvidenceAt(Vector3 centerPos, bool skipIfAlreadyPresent = true, bool showToast = true)
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null || !gm.Runner.IsServer)
        {
            if (showToast) InteractionHUD.ShowToast("Spawn Case Evidence requires running as Host.");
            return 0;
        }

        if (runner == null || evidencePrefab == null)
        {
            Debug.LogWarning("[InterrogationGameBridge] Missing InterrogationSessionRunner or CaseEvidenceItem prefab.");
            return 0;
        }

        List<AiEvidenceInfo> caseEvidence = runner.GetAllCaseEvidence();
        if (caseEvidence.Count == 0) return 0;

        int columns = Mathf.Min(3, caseEvidence.Count);
        int rows = Mathf.CeilToInt(caseEvidence.Count / (float)columns);
        int spawnedCount = 0;

        for (int i = 0; i < caseEvidence.Count; i++)
        {
            AiEvidenceInfo ev = caseEvidence[i];
            if (skipIfAlreadyPresent && (runner.IsEvidenceCollected(ev.EvidenceId) || IsEvidenceSpawned(ev.EvidenceId)))
            {
                continue;
            }

            int col = i % columns;
            int row = i / columns;
            float offsetX = (col - (columns - 1) * 0.5f) * evidenceSpawnSpacing;
            float offsetY = ((rows - 1) * 0.5f - row) * evidenceSpawnSpacing;
            Vector3 desired = centerPos + new Vector3(offsetX, offsetY, 0f);

            var spawnedObj = gm.Runner.Spawn(
                evidencePrefab,
                desired,
                Quaternion.identity,
                inputAuthority: null,
                (r, no) =>
                {
                    EvidenceItem item = no.GetComponent<EvidenceItem>();
                    if (item != null) item.InitOnSpawn(ev.EvidenceId, ev.Title);
                });

            if (spawnedObj != null) spawnedCount++;
        }

        if (showToast)
        {
            InteractionHUD.ShowToast($"Spawned {spawnedCount} Case Evidence items.");
        }
        return spawnedCount;
    }

    private static bool IsEvidenceSpawned(string evidenceId)
    {
        for (int i = 0; i < EvidenceItem.All.Count; i++)
        {
            EvidenceItem item = EvidenceItem.All[i];
            if (item != null && string.Equals(item.Id, evidenceId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsNpcAlive(string profileId)
    {
        for (int i = 0; i < Npc.All.Count; i++)
        {
            Npc n = Npc.All[i];
            if (n != null && string.Equals(n.InterrogationProfileId, profileId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private void OnEvidenceCollected(string evidenceId)
    {
        runner?.CollectEvidence(evidenceId);
    }

    private bool TryResolveAiTarget(
        Npc npc,
        out string profileId,
        out MajorCaseAiNodeInfo majorInfo,
        out bool isMajorNode)
    {
        profileId = string.Empty;
        majorInfo = default;
        isMajorNode = false;

        if (npc == null || runner == null) return false;

        if (MajorCaseSystem.TryGetAiNode(npc, out majorInfo))
        {
            isMajorNode = true;
            if (!majorInfo.UsesAi) return false;

            if (string.IsNullOrEmpty(runner.ActiveCaseId) && majorInfo.CaseData != null && majorInfo.CaseData.aiCase != null)
            {
                OnMajorCaseStarted(majorInfo.CaseData, majorInfo.RunId);
            }

            profileId = majorInfo.AiProfileId;
            return runner.HasNpcProfile(profileId);
        }

        profileId = npc.InterrogationProfileId;
        return runner.HasNpcProfile(profileId);
    }

    private bool TryCompleteMajorNode(Npc npc, Player player, MajorCaseAiNodeInfo majorInfo, bool isMajorNode, string aiReply)
    {
        if (!isMajorNode || majorInfo.IsLocked || majorInfo.IsDone || !majorInfo.CompletesByAiFacts || runner == null)
        {
            return false;
        }

        if (!runner.HasDiscoveredAllFacts(majorInfo.Node.completeOnFactIds))
        {
            return false;
        }

        return MajorCaseSystem.CompleteNodeFromAi(npc, player, aiReply);
    }

    private void OnNpcInterrogationStarted(Npc npc, Player player)
    {
        if (npc == null || player == null) return;

        if (!TryResolveAiTarget(npc, out string profileId, out MajorCaseAiNodeInfo majorInfo, out bool isMajorNode))
        {
            player.Rpc_SyncAiInterrogation(
                string.Empty,
                0f, 0f, player.cash,
                "Standard", "neutral", string.Empty, string.Empty,
                isAiMode: false);
            return;
        }

        AiNpcSnapshot snap = runner.GetNpcSnapshot(profileId, player.cash);
        string strategyLabel = isMajorNode && majorInfo.IsLocked
            ? "Locked (Need more leads)"
            : (isMajorNode && majorInfo.IsDone ? "Lead Obtained" : snap.Strategy);

        player.Rpc_SyncAiInterrogation(
            profileId,
            snap.Fear,
            snap.Trust,
            player.cash,
            strategyLabel,
            snap.Emotion,
            snap.CollectedEvidenceCsv,
            string.Empty,
            isAiMode: true);
    }

    private bool HandleNpcTurn(Npc npc, Player player, string text, string activeEvidenceId, int proposedPrice)
    {
        if (!TryResolveAiTarget(npc, out string profileId, out MajorCaseAiNodeInfo majorInfo, out bool isMajorNode))
        {
            return false;
        }

        _ = ExecuteAiTurnAsync(npc, player, profileId, text, activeEvidenceId, proposedPrice, majorInfo, isMajorNode);
        return true;
    }

    private async Task ExecuteAiTurnAsync(
        Npc npc,
        Player player,
        string profileId,
        string playerText,
        string activeEvidenceId,
        int proposedPrice,
        MajorCaseAiNodeInfo majorInfo,
        bool isMajorNode)
    {
        if (runner.IsNpcBusy(profileId))
        {
            npc.SayToTalker(player, "(Please wait a moment before asking again.)");
            return;
        }

        string capturedRunId = isMajorNode ? majorInfo.RunId : _activeRunId;
        CancellationToken ct = _caseCts != null ? _caseCts.Token : CancellationToken.None;

        try
        {
            AiTurnOutcome outcome = await runner.ExecuteTurnAsync(
                profileId,
                playerText,
                activeEvidenceId,
                proposedPrice,
                player.cash,
                isNodeLocked: isMajorNode && majorInfo.IsLocked,
                lockedCoverLine: isMajorNode ? majorInfo.Node?.lockedLine : null,
                runLegacyProgression: !isMajorNode,
                externalToken: ct,
                verifiedLeadFact: isMajorNode ? majorInfo.VerifiedLeadSummary : null);

            if (ct.IsCancellationRequested || npc == null || player == null || !npc.IsTalkingTo(player))
            {
                return;
            }
            if (isMajorNode && !string.Equals(capturedRunId, MajorCaseSystem.CurrentRunId, StringComparison.Ordinal))
            {
                return;
            }

            if (outcome.UpdatedCurrency != player.cash)
            {
                player.UpdateCash(outcome.UpdatedCurrency);
            }

            bool completedNow = TryCompleteMajorNode(npc, player, majorInfo, isMajorNode, outcome.Reply);
            if (!isMajorNode && outcome.ProgressionUnlocked)
            {
                player.Rpc_Toast("New case lead unlocked!");
            }

            SayChunkedToTalker(npc, player, $"{npc.DisplayName}: ", outcome.Reply, outcome.ShouldEndConversation);

            string strategyLabel = completedNow || (isMajorNode && majorInfo.IsDone)
                ? "Lead Obtained"
                : (isMajorNode && majorInfo.IsLocked ? "Locked (Need more leads)" : outcome.Strategy);

            player.Rpc_SyncAiInterrogation(
                TruncateUtf8(profileId, 64),
                outcome.Fear,
                outcome.Trust,
                player.cash,
                TruncateUtf8(strategyLabel, 64),
                TruncateUtf8(outcome.Emotion, 32),
                TruncateUtf8(outcome.CollectedEvidenceCsv, 128),
                TruncateUtf8(outcome.DealSummary, 128),
                isAiMode: true);

            if (outcome.HasPendingMoneyDeal && !(isMajorNode && majorInfo.IsLocked))
            {
                player.Rpc_OfferAiMoneyDeal(
                    TruncateUtf8(outcome.PendingDealId, 48),
                    TruncateUtf8(outcome.PendingDealTitle, 96),
                    TruncateUtf8(outcome.PendingDealDescription, 240),
                    outcome.PendingDealPrice);
            }
        }
        catch (OperationCanceledException)
        {
            // Case ended or changed while turn was in flight; silently ignore.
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

    private void HandleAcceptDealRequest(Npc npc, Player player, string dealId)
    {
        if (npc == null || player == null || string.IsNullOrWhiteSpace(dealId)) return;
        if (!TryResolveAiTarget(npc, out string profileId, out MajorCaseAiNodeInfo majorInfo, out bool isMajorNode)) return;
        if (isMajorNode && majorInfo.IsLocked) return;

        _ = ExecuteAcceptMoneyDealAsync(npc, player, profileId, dealId, majorInfo, isMajorNode);
    }

    private async Task ExecuteAcceptMoneyDealAsync(
        Npc npc,
        Player player,
        string profileId,
        string dealId,
        MajorCaseAiNodeInfo majorInfo,
        bool isMajorNode)
    {
        if (runner.IsNpcBusy(profileId))
        {
            npc.SayToTalker(player, "(Please wait a moment before confirming the deal.)");
            return;
        }

        string capturedRunId = isMajorNode ? majorInfo.RunId : _activeRunId;
        CancellationToken ct = _caseCts != null ? _caseCts.Token : CancellationToken.None;

        try
        {
            AiTurnOutcome outcome = await runner.AcceptMoneyDealAsync(
                profileId,
                dealId,
                player.cash,
                runLegacyProgression: !isMajorNode,
                externalToken: ct,
                verifiedLeadFact: isMajorNode ? majorInfo.VerifiedLeadSummary : null);

            if (ct.IsCancellationRequested || npc == null || player == null || !npc.IsTalkingTo(player))
            {
                return;
            }
            if (isMajorNode && !string.Equals(capturedRunId, MajorCaseSystem.CurrentRunId, StringComparison.Ordinal))
            {
                return;
            }

            if (outcome.UpdatedCurrency != player.cash)
            {
                player.UpdateCash(outcome.UpdatedCurrency);
            }

            bool completedNow = TryCompleteMajorNode(npc, player, majorInfo, isMajorNode, outcome.Reply);
            if (!isMajorNode && outcome.ProgressionUnlocked)
            {
                player.Rpc_Toast("New case lead unlocked!");
            }

            SayChunkedToTalker(npc, player, $"{npc.DisplayName}: ", outcome.Reply, outcome.ShouldEndConversation);

            string strategyLabel = completedNow || (isMajorNode && majorInfo.IsDone)
                ? "Lead Obtained"
                : outcome.Strategy;

            player.Rpc_SyncAiInterrogation(
                TruncateUtf8(profileId, 64),
                outcome.Fear,
                outcome.Trust,
                player.cash,
                TruncateUtf8(strategyLabel, 64),
                TruncateUtf8(outcome.Emotion, 32),
                TruncateUtf8(outcome.CollectedEvidenceCsv, 128),
                TruncateUtf8(outcome.DealSummary, 128),
                isAiMode: true);
        }
        catch (OperationCanceledException)
        {
            // Case ended or changed while deal was in flight; silently ignore.
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[InterrogationGameBridge] Accept money deal failed: {ex.Message}");
            if (npc != null && player != null && npc.IsTalkingTo(player))
            {
                npc.SayToTalker(player, $"{npc.DisplayName}: (...Could not process deal right now.)");
            }
        }
    }

    private const int MaxRpcMessageBytes = 360;

    /// <summary>
    /// Splits long AI replies (especially multi-byte Vietnamese UTF-8 text) into chunks safely below
    /// Photon Fusion's 512-byte default RPC payload limit without modifying Player.cs.
    /// </summary>
    private static void SayChunkedToTalker(Npc npc, Player player, string prefix, string reply, bool endConversation)
    {
        if (npc == null || player == null) return;
        string safePrefix = prefix ?? string.Empty;
        string body = string.IsNullOrWhiteSpace(reply) ? "..." : reply.Trim();
        string full = safePrefix + body;

        if (System.Text.Encoding.UTF8.GetByteCount(full) <= MaxRpcMessageBytes)
        {
            npc.SayToTalker(player, full, endConversation);
            return;
        }

        var chunks = SplitIntoUtf8Chunks(full, MaxRpcMessageBytes);
        for (int i = 0; i < chunks.Count; i++)
        {
            bool isLast = i == chunks.Count - 1;
            npc.SayToTalker(player, chunks[i], isLast && endConversation);
        }
    }

    private static List<string> SplitIntoUtf8Chunks(string text, int maxBytes)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text)) return result;

        char[] chars = text.ToCharArray();
        int pos = 0;
        while (pos < chars.Length)
        {
            while (pos < chars.Length && char.IsWhiteSpace(chars[pos])) pos++;
            if (pos >= chars.Length) break;

            int bytes = 0;
            int end = pos;
            int lastSpace = -1;
            int lastSentenceEnd = -1;

            while (end < chars.Length)
            {
                int charBytes = System.Text.Encoding.UTF8.GetByteCount(chars, end, 1);
                if (bytes + charBytes > maxBytes) break;

                char ch = chars[end];
                bytes += charBytes;
                if (char.IsWhiteSpace(ch)) lastSpace = end;
                if ((ch == '.' || ch == '!' || ch == '?') &&
                    (end + 1 >= chars.Length || char.IsWhiteSpace(chars[end + 1])))
                {
                    lastSentenceEnd = end + 1;
                }
                end++;
            }

            if (end < chars.Length)
            {
                if (lastSentenceEnd > pos + 20) end = lastSentenceEnd;
                else if (lastSpace > pos) end = lastSpace;
                else if (end == pos) end = pos + 1;
            }

            string piece = text.Substring(pos, end - pos).Trim();
            if (!string.IsNullOrEmpty(piece)) result.Add(piece);
            pos = end;
        }

        if (result.Count == 0) result.Add("...");
        return result;
    }

    private static string TruncateUtf8(string text, int maxBytes)
    {
        if (string.IsNullOrEmpty(text) || maxBytes <= 0) return string.Empty;
        if (System.Text.Encoding.UTF8.GetByteCount(text) <= maxBytes) return text;

        char[] chars = text.ToCharArray();
        int bytes = 0;
        int len = 0;
        while (len < chars.Length)
        {
            int charBytes = System.Text.Encoding.UTF8.GetByteCount(chars, len, 1);
            if (bytes + charBytes > maxBytes) break;
            bytes += charBytes;
            len++;
        }
        return text.Substring(0, len);
    }
}
