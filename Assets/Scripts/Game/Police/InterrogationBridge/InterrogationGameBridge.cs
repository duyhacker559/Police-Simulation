using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PoliceInterrogation;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Thin Fusion bridge inside InterrogationSystem.prefab.
/// Routes Npc/Player/EvidenceItem events on Host to InterrogationSessionRunner and pushes RPC updates back.
/// </summary>
public sealed class InterrogationGameBridge : MonoBehaviour
{
    public static InterrogationGameBridge Instance { get; private set; }

    [SerializeField] private InterrogationSessionRunner runner;
    [SerializeField] private GameObject evidencePrefab;

    [Header("Test Spawner")]
    [Tooltip("Designated world point where all Case NPCs & Evidence spawn. Leave empty to use Fallback Spawn Point or near Local Player.")]
    public Transform testSpawnPoint;
    public Vector3 fallbackSpawnPoint;
    [Min(1f)] public float spawnSpacing = 2.2f;
    [Min(1f)] public float evidenceSpawnSpacing = 1.8f;
    public KeyCode spawnHotkey = KeyCode.F9;
    public bool showQuickSpawnButton = true;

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
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Npc.InterrogationStarted -= OnNpcInterrogationStarted;
        if (Npc.AsyncAiTurnHandler == HandleNpcTurn) Npc.AsyncAiTurnHandler = null;
        Player.AiDealAcceptRequested -= HandleAcceptDealRequest;
        EvidenceItem.Collected -= OnEvidenceCollected;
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

            if (outcome.HasPendingMoneyDeal)
            {
                player.Rpc_OfferAiMoneyDeal(
                    outcome.PendingDealId,
                    outcome.PendingDealTitle,
                    outcome.PendingDealDescription,
                    outcome.PendingDealPrice);
            }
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
        if (runner == null || npc == null || player == null || string.IsNullOrWhiteSpace(dealId)) return;
        string profileId = npc.InterrogationProfileId;
        if (!runner.HasNpcProfile(profileId)) return;

        _ = ExecuteAcceptMoneyDealAsync(npc, player, profileId, dealId);
    }

    private async Task ExecuteAcceptMoneyDealAsync(Npc npc, Player player, string profileId, string dealId)
    {
        if (runner.IsBusy)
        {
            npc.SayToTalker(player, "(Please wait a moment before confirming the deal.)");
            return;
        }

        try
        {
            AiTurnOutcome outcome = await runner.AcceptMoneyDealAsync(profileId, dealId, player.cash);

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
            Debug.LogWarning($"[InterrogationGameBridge] Accept money deal failed: {ex.Message}");
            if (npc != null && player != null && npc.IsTalkingTo(player))
            {
                npc.SayToTalker(player, $"{npc.DisplayName}: (...Could not process deal right now.)");
            }
        }
    }
}
