using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Fusion;
using UnityEngine;

namespace GameInterrogation
{
    [Serializable]
    public class DemoEvidenceEntry
    {
        public string id = "E001";
        public string displayName = "Bản ghi camera kho";
        public string presentText = "Tôi trình bản ghi camera này, anh giải thích thế nào?";
        public string targetNpcKey = "minh";
    }

    public sealed class InterrogationController : MonoBehaviour
    {
        public static InterrogationController Instance { get; private set; }

        [Header("LM Studio")]
        [SerializeField] private LmStudioSettings lmSettings = new LmStudioSettings();

        [Header("Demo Case Data")]
        [SerializeField] private List<NpcInterrogationProfile> profiles = new List<NpcInterrogationProfile>();
        [SerializeField] private List<DemoEvidenceEntry> evidenceCatalog = new List<DemoEvidenceEntry>
        {
            new DemoEvidenceEntry
            {
                id = "E001",
                displayName = "Bản ghi camera kho",
                presentText = "Tôi trình bản ghi camera này, anh giải thích thế nào?",
                targetNpcKey = "minh"
            },
            new DemoEvidenceEntry
            {
                id = "E002",
                displayName = "Ảnh xe tải ở cổng 22:15",
                presentText = "Đây là ảnh xe tải ở cổng lúc 22:15, anh giải thích sao?",
                targetNpcKey = "hung"
            }
        };

        private LmStudioClient _client;
        private bool _initialized;

        private readonly Dictionary<NetworkId, InterrogationState> _npcStates = new Dictionary<NetworkId, InterrogationState>();
        private readonly Dictionary<NetworkId, List<string>> _npcTranscripts = new Dictionary<NetworkId, List<string>>();
        private readonly HashSet<string> _collectedEvidenceIds = new HashSet<string>();

        private bool _isBusy;
        private int _sessionId;
        private int _turnCounter;
        private int _activeTurnId;
        private int _stateRevision;
        private bool _disabledAfterMigration;

        private Npc _activeNpc;
        private Player _activePlayer;
        private CancellationTokenSource _activeCts;

        private int _lastCompletedSessionId = -1;
        private string _lastCompletedInput = "";
        private string _lastCompletedEvidenceId = "";
        private string _lastCompletedReply = "";

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                Initialize();
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void OnEnable()
        {
            HostMigrationManager.Migrated += OnHostMigrated;
        }

        private void OnDisable()
        {
            HostMigrationManager.Migrated -= OnHostMigrated;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            CancelInFlightTurn();
        }

        public void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            _client = new LmStudioClient(lmSettings);
            ValidateProfiles();
        }

        public void SetLmClientOverride(LmStudioClient customClient)
        {
            _client = customClient ?? new LmStudioClient(lmSettings);
        }

        public void ResetMatch()
        {
            CancelInFlightTurn();
            _npcStates.Clear();
            _npcTranscripts.Clear();
            _collectedEvidenceIds.Clear();
            _isBusy = false;
            _activeNpc = null;
            _activePlayer = null;
            _sessionId++;
            _turnCounter = 0;
            _stateRevision++;
            _disabledAfterMigration = false;
            _lastCompletedSessionId = -1;
            _lastCompletedInput = "";
            _lastCompletedEvidenceId = "";
            _lastCompletedReply = "";
        }

        private void OnHostMigrated(NetworkRunner runner)
        {
            CancelActiveSession("Hỏi cung LLM tạm ngưng sau host migration đến khi bắt đầu ván mới.");
            _disabledAfterMigration = true;
        }

        private void ValidateProfiles()
        {
            for (int i = 0; i < profiles.Count; i++)
            {
                var p = profiles[i];
                if (p == null) continue;
                if (!p.ValidateConfig(out string err))
                    Debug.LogError($"[Interrogation] Profile '{p.name}' invalid: {err}");
            }
        }

        public bool CollectDemoEvidence(string evidenceId)
        {
            if (string.IsNullOrEmpty(evidenceId) || FindEvidenceEntry(evidenceId) == null)
                return false;

            if (_collectedEvidenceIds.Add(evidenceId))
            {
                _stateRevision++;
                SyncCollectedEvidenceToAllPlayers();
            }
            return true;
        }

        public bool HasCollectedEvidence(string evidenceId)
        {
            return !string.IsNullOrEmpty(evidenceId) && _collectedEvidenceIds.Contains(evidenceId);
        }

        public bool TryOpenSession(Npc npc, Player player, out string rejectReason)
        {
            Initialize();

            if (_disabledAfterMigration || HostMigrationManager.IsResuming)
            {
                rejectReason = "Hỏi cung LLM không khả dụng sau host migration.";
                return false;
            }

            if (npc == null || player == null || npc.interrogationProfile == null)
            {
                rejectReason = "Không thể mở phiên thẩm vấn.";
                return false;
            }

            if (!npc.interrogationProfile.ValidateConfig(out string err))
            {
                Debug.LogError($"[Interrogation] Profile '{npc.interrogationProfile.name}' invalid: {err}");
                rejectReason = "Cấu hình NPC thẩm vấn không hợp lệ.";
                return false;
            }

            if (_activeNpc != null && _activePlayer != null && (_activeNpc != npc || _activePlayer != player))
            {
                rejectReason = "Đang có người thẩm vấn.";
                return false;
            }

            _sessionId++;
            _activeNpc = npc;
            _activePlayer = player;
            _isBusy = false;
            _lastCompletedSessionId = -1;

            var state = GetOrCreateState(npc);
            var transcript = GetOrCreateTranscript(npc);
            if (transcript.Count == 0)
                transcript.Add($"Bắt đầu thẩm vấn {npc.interrogationProfile.displayName}.");

            player.Rpc_OpenLlmInterrogation(
                npc.Object.Id,
                npc.interrogationProfile.displayName,
                SerializeTranscriptTail(transcript),
                BuildStatementsPayload(npc.interrogationProfile, state),
                BuildEvidencePayload(npc.interrogationProfile),
                BuildDebugPayload(npc.interrogationProfile, state));

            rejectReason = null;
            return true;
        }

        public void CloseSessionByPlayer(Player player, Npc npc)
        {
            if (_activePlayer != player || (_activeNpc != null && npc != null && _activeNpc != npc))
                return;

            CancelActiveSession(null);
        }

        public void OnNpcInterrupted(Npc npc, string reason = null)
        {
            if (_activeNpc != null && _activeNpc == npc)
                CancelActiveSession(reason);
        }

        public void CancelActiveSession(string toastMessage)
        {
            CancelInFlightTurn();

            Npc prevNpc = _activeNpc;
            Player prevPlayer = _activePlayer;

            _sessionId++;
            _isBusy = false;
            _activeNpc = null;
            _activePlayer = null;

            if (prevNpc != null && prevNpc.Object != null && prevNpc.Object.IsValid && prevNpc.State == NpcState.Talking)
                prevNpc.ForceEndTalkingFromController();

            if (prevPlayer != null && prevPlayer.Object != null && prevPlayer.Object.IsValid)
            {
                prevPlayer.Rpc_LlmInterrogationStatus("", false);
                prevPlayer.Rpc_InterrogationMessage(toastMessage ?? "", true);
            }
        }

        public void SubmitChatTurn(Player player, Npc npc, string rawText, string evidenceId)
        {
            Initialize();

            if (_disabledAfterMigration || HostMigrationManager.IsResuming)
            {
                player?.Rpc_Toast("Hỏi cung LLM không khả dụng sau host migration.");
                return;
            }

            if (player == null || npc == null || npc.interrogationProfile == null || npc.Object == null || !npc.Object.IsValid)
                return;

            if (_activeNpc != npc || _activePlayer != player || npc.State != NpcState.Talking)
            {
                player.Rpc_Toast("Phiên thẩm vấn không còn hợp lệ.");
                return;
            }

            if (_isBusy)
            {
                player.Rpc_LlmInterrogationStatus("Đang xử lý lượt trước...", true);
                return;
            }

            if (Vector2.Distance(player.transform.position, npc.transform.position) > npc.interactRange + 2.5f)
            {
                CancelActiveSession("Bạn đã rời khỏi phạm vi thẩm vấn.");
                return;
            }

            string cleanText = (rawText ?? "").Trim();
            string cleanEvidenceId = string.IsNullOrWhiteSpace(evidenceId) ? null : evidenceId.Trim();

            if (!string.IsNullOrEmpty(cleanEvidenceId))
            {
                var entry = FindEvidenceEntry(cleanEvidenceId);
                if (entry == null || !_collectedEvidenceIds.Contains(cleanEvidenceId))
                {
                    player.Rpc_Toast("Đội chưa thu thập bằng chứng này.");
                    return;
                }
                if (!InterrogationRules.IsEvidenceValidForNpc(npc.interrogationProfile, cleanEvidenceId))
                {
                    player.Rpc_Toast("Bằng chứng này không liên quan tới đối tượng đang hỏi.");
                    return;
                }
                if (string.IsNullOrEmpty(cleanText))
                    cleanText = entry.presentText;
            }

            if (cleanText.Length > Npc.MaxChatLength)
            {
                player.Rpc_Toast($"Câu hỏi vượt quá {Npc.MaxChatLength} ký tự.");
                return;
            }

            if (ClueData.WordCount(ClueData.Fold(cleanText)) < 2)
            {
                player.Rpc_Toast("Hãy nhập câu đầy đủ (ít nhất 2 từ).");
                return;
            }

            // Chặn gửi trùng lặp trong cùng phiên nếu vừa hoàn tất y hệt
            if (_lastCompletedSessionId == _sessionId &&
                _lastCompletedInput == cleanText &&
                _lastCompletedEvidenceId == (cleanEvidenceId ?? ""))
            {
                var curState = GetOrCreateState(npc);
                player.Rpc_LlmInterrogationTurnResult(
                    _lastCompletedReply,
                    BuildStatementsPayload(npc.interrogationProfile, curState),
                    BuildEvidencePayload(npc.interrogationProfile),
                    BuildDebugPayload(npc.interrogationProfile, curState),
                    false);
                return;
            }

            RunTurnAsync(player, npc, cleanText, cleanEvidenceId);
        }

        private async void RunTurnAsync(Player player, Npc npc, string playerText, string evidenceId)
        {
            int capturedSession = _sessionId;
            int capturedTurn = ++_turnCounter;
            int capturedRevision = _stateRevision;
            _activeTurnId = capturedTurn;
            _isBusy = true;

            CancelInFlightTurn();
            _activeCts = new CancellationTokenSource();
            CancellationToken ct = _activeCts.Token;

            var profile = npc.interrogationProfile;
            InterrogationState baseState = GetOrCreateState(npc);
            int trustBefore = baseState.trust;
            int fearBefore = baseState.fear;

            int requestCount = 0;
            bool usedFallback = false;
            bool cancelled = false;
            long analyzeMs = 0;
            long generateMs = 0;
            string intentLabel = "none";
            string topicLabel = "none";
            string statementIdLabel = "none";

            try
            {
                player.Rpc_LlmInterrogationStatus("Đang phân tích…", true);

                requestCount++;
                var analyzeOutcome = await _client.AnalyzeAsync(profile, baseState, playerText, ct);
                analyzeMs = analyzeOutcome.elapsedMs;

                if (!IsTurnStillValid(capturedSession, capturedTurn, capturedRevision, player, npc))
                {
                    cancelled = true;
                    return;
                }

                if (!analyzeOutcome.ok)
                {
                    Debug.LogWarning($"[Interrogation] Analyzer error: {analyzeOutcome.error} (ms={analyzeMs})");
                    string errMsg = analyzeOutcome.isConnectionError
                        ? "[Lỗi kỹ thuật] Không kết nối được LM Studio hoặc model chưa sẵn sàng. Bạn có thể đóng cửa sổ và kiểm tra lại LM Studio."
                        : "Không phân tích được câu hỏi. Vui lòng thử diễn đạt lại và gửi lại.";

                    player.Rpc_LlmInterrogationTurnResult(
                        errMsg,
                        BuildStatementsPayload(profile, baseState),
                        BuildEvidencePayload(profile),
                        BuildDebugPayload(profile, baseState),
                        true);
                    return;
                }

                intentLabel = analyzeOutcome.result.intent;
                topicLabel = analyzeOutcome.result.topicId;

                InterrogationRules.Evaluate(
                    profile,
                    baseState,
                    analyzeOutcome.result,
                    evidenceId,
                    out InterrogationState nextState,
                    out ReplyPlan plan);

                statementIdLabel = string.IsNullOrEmpty(plan.selectedStatementId) ? "none" : plan.selectedStatementId;

                player.Rpc_LlmInterrogationStatus("NPC đang trả lời…", true);

                requestCount++;
                var genOutcome = await _client.GenerateReplyAsync(profile, nextState, plan, playerText, ct);
                generateMs = genOutcome.elapsedMs;

                if (!IsTurnStillValid(capturedSession, capturedTurn, capturedRevision, player, npc))
                {
                    cancelled = true;
                    return;
                }

                string finalDialogue;
                if (genOutcome.ok)
                {
                    finalDialogue = genOutcome.dialogue;
                }
                else
                {
                    usedFallback = true;
                    finalDialogue = !string.IsNullOrEmpty(plan.fallbackText) ? plan.fallbackText : "...";
                }

                // Ghi state một lần duy nhất đồng bộ trên main thread
                nextState.AppendTurn(playerText, finalDialogue);
                _npcStates[npc.Object.Id] = nextState;

                var transcript = GetOrCreateTranscript(npc);
                transcript.Add($"Bạn: {playerText}");
                transcript.Add($"{profile.displayName}: {finalDialogue}");
                TrimTranscript(transcript);

                _lastCompletedSessionId = capturedSession;
                _lastCompletedInput = playerText;
                _lastCompletedEvidenceId = evidenceId ?? "";
                _lastCompletedReply = finalDialogue;

                player.Rpc_LlmInterrogationTurnResult(
                    finalDialogue,
                    BuildStatementsPayload(profile, nextState),
                    BuildEvidencePayload(profile),
                    BuildDebugPayload(profile, nextState),
                    false);

                Debug.Log(
                    $"[Interrogation] ses={capturedSession} turn={capturedTurn} npc={profile.npcKey} " +
                    $"intent={intentLabel} topic={topicLabel} weak={nextState.weaknessSatisfied} " +
                    $"trust={trustBefore}->{nextState.trust} fear={fearBefore}->{nextState.fear} " +
                    $"stmt={statementIdLabel} reqs={requestCount} ms=({analyzeMs}/{generateMs}) fallback={usedFallback}");
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Interrogation] Unexpected error: {ex}");
                if (IsTurnStillValid(capturedSession, capturedTurn, capturedRevision, player, npc))
                {
                    player.Rpc_LlmInterrogationTurnResult(
                        "[Lỗi] Đã xảy ra sự cố khi xử lý lượt hỏi cung.",
                        BuildStatementsPayload(profile, baseState),
                        BuildEvidencePayload(profile),
                        BuildDebugPayload(profile, baseState),
                        true);
                }
            }
            finally
            {
                if (cancelled)
                {
                    Debug.Log($"[Interrogation] ses={capturedSession} turn={capturedTurn} cancelled=true reqs={requestCount}");
                }

                if (_sessionId == capturedSession && _activeTurnId == capturedTurn)
                {
                    _isBusy = false;
                    if (_activePlayer != null && _activePlayer.Object != null && _activePlayer.Object.IsValid)
                        _activePlayer.Rpc_LlmInterrogationStatus("", false);
                }
            }
        }

        private bool IsTurnStillValid(int capturedSession, int capturedTurn, int capturedRevision, Player player, Npc npc)
        {
            if (this == null || !gameObject.activeInHierarchy) return false;
            if (_disabledAfterMigration || HostMigrationManager.IsResuming) return false;
            if (_sessionId != capturedSession || _activeTurnId != capturedTurn) return false;
            if (_stateRevision != capturedRevision)
            {
                if (player != null && player.Object != null && player.Object.IsValid)
                    player.Rpc_Toast("Dữ liệu vụ án vừa thay đổi, vui lòng gửi lại câu hỏi.");
                return false;
            }
            if (player == null || player.Object == null || !player.Object.IsValid) return false;
            if (npc == null || npc.Object == null || !npc.Object.IsValid) return false;
            if (npc.State != NpcState.Talking) return false;
            if (Vector2.Distance(player.transform.position, npc.transform.position) > npc.interactRange + 2.5f) return false;
            return true;
        }

        private void CancelInFlightTurn()
        {
            if (_activeCts != null)
            {
                try { _activeCts.Cancel(); } catch { }
                _activeCts.Dispose();
                _activeCts = null;
            }
        }

        private InterrogationState GetOrCreateState(Npc npc)
        {
            NetworkId id = npc.Object.Id;
            if (!_npcStates.TryGetValue(id, out InterrogationState state))
            {
                state = InterrogationState.CreateInitial(npc.interrogationProfile);
                _npcStates[id] = state;
            }
            return state;
        }

        private List<string> GetOrCreateTranscript(Npc npc)
        {
            NetworkId id = npc.Object.Id;
            if (!_npcTranscripts.TryGetValue(id, out List<string> lines))
            {
                lines = new List<string>();
                _npcTranscripts[id] = lines;
            }
            return lines;
        }

        private static void TrimTranscript(List<string> lines)
        {
            while (lines.Count > 24)
                lines.RemoveAt(0);
        }

        private static string SerializeTranscriptTail(List<string> lines)
        {
            if (lines == null || lines.Count == 0) return "";
            int start = Mathf.Max(0, lines.Count - 10);
            var sb = new StringBuilder();
            for (int i = start; i < lines.Count; i++)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(lines[i]);
            }
            // Giới hạn an toàn cho Fusion RPC payload
            if (sb.Length > 900)
                return sb.ToString(sb.Length - 900, 900);
            return sb.ToString();
        }

        private DemoEvidenceEntry FindEvidenceEntry(string evidenceId)
        {
            for (int i = 0; i < evidenceCatalog.Count; i++)
            {
                if (evidenceCatalog[i] != null && evidenceCatalog[i].id == evidenceId)
                    return evidenceCatalog[i];
            }
            return null;
        }

        private string BuildStatementsPayload(NpcInterrogationProfile profile, InterrogationState state)
        {
            if (profile == null || state == null) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < profile.statements.Count; i++)
            {
                var st = profile.statements[i];
                if (st == null || !state.disclosedStatementIds.Contains(st.id)) continue;

                if (sb.Length > 0) sb.Append('\n');
                bool superseded = state.supersededStatementIds.Contains(st.id) ||
                                  (st.kind == StatementKind.Cover && st.topicId == "camera" && state.presentedEvidenceIds.Contains(InterrogationRules.EvidenceCameraLog));
                sb.Append($"Lời khai của {profile.displayName} [{st.id}]");
                if (superseded) sb.Append(" [đã đính chính]");
                sb.Append(": ").Append(st.text);
            }
            return sb.ToString();
        }

        private string BuildEvidencePayload(NpcInterrogationProfile profile)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < evidenceCatalog.Count; i++)
            {
                var entry = evidenceCatalog[i];
                if (entry == null || !_collectedEvidenceIds.Contains(entry.id)) continue;
                if (profile != null && !InterrogationRules.IsEvidenceValidForNpc(profile, entry.id)) continue;

                if (sb.Length > 0) sb.Append('\n');
                sb.Append(entry.id).Append('|').Append(entry.displayName);
            }
            return sb.ToString();
        }

        private string BuildDebugPayload(NpcInterrogationProfile profile, InterrogationState state)
        {
            if (profile == null || state == null) return "";
            return $"Trust: {state.trust} | Fear: {state.fear} | Weakness: {(state.weaknessSatisfied ? "Satisfied" : "Pending")}";
        }

        private void SyncCollectedEvidenceToAllPlayers()
        {
            var sb = new StringBuilder();
            foreach (string id in _collectedEvidenceIds)
            {
                var entry = FindEvidenceEntry(id);
                if (entry == null) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(entry.id).Append('|').Append(entry.displayName);
            }
            string payload = sb.ToString();

            var players = FindObjectsByType<Player>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && players[i].Object != null && players[i].Object.IsValid)
                    players[i].Rpc_SyncDemoEvidence(payload);
            }
        }
    }
}
