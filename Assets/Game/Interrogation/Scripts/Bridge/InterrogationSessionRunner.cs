using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PoliceInterrogation
{
    public struct AiNpcInfo
    {
        public string ProfileId;
        public string DisplayName;
    }

    public struct AiEvidenceInfo
    {
        public string EvidenceId;
        public string Title;
    }

    public struct AiTurnOutcome
    {
        public string Reply;
        public float Fear;
        public float Trust;
        public int UpdatedCurrency;
        public string Strategy;
        public string Emotion;
        public string CollectedEvidenceCsv;
        public string DealSummary;
        public bool ProgressionUnlocked;
        public bool ShouldEndConversation;
        public bool HasPendingMoneyDeal;
        public string PendingDealId;
        public string PendingDealTitle;
        public string PendingDealDescription;
        public int PendingDealPrice;
    }

    public struct AiNpcSnapshot
    {
        public float Fear;
        public float Trust;
        public string Strategy;
        public string Emotion;
        public string CollectedEvidenceCsv;
    }

    /// <summary>
    /// Self-contained host-side RAG + LLM runner living inside PoliceInterrogation.
    /// Exposes a clean namespace (PoliceInterrogation) so Assembly-CSharp avoids any collision with class Game.
    /// </summary>
    public sealed class InterrogationSessionRunner : MonoBehaviour
    {
        [Header("Interrogation Case & AI Assets")]
        public CaseDefinitionSO caseDefinition;
        public AISettingsSO aiSettings;

        [Header("Runtime Options")]
        public bool useLiveLlm = true;
        public bool useLiveEmbeddings = true;
        public bool fallbackToKeywordIfOffline = true;
        public string saveGameId = "GAME_DEFAULT";

        private CaseDataRepository _repository;
        private InMemoryVectorStore _vectorStore;
        private IEmbeddingProvider _embeddingProvider;
        private ILlmChatClient _llmClient;
        private HybridRAGService _ragService;
        private DisclosureEngine _disclosureEngine;
        private InterrogationTurnCoordinator _coordinator;
        private CaseSaveRepository _saveRepository;
        private Task _initTask;

        public bool IsBusy => _coordinator != null && _coordinator.IsBusy;
        public bool IsNpcBusy(string npcProfileId) => _coordinator != null && _coordinator.IsNpcBusy(npcProfileId);
        public string ActiveCaseId => caseDefinition != null ? caseDefinition.Id : string.Empty;

        private void Awake()
        {
            if (caseDefinition != null)
            {
                _repository = new CaseDataRepository(caseDefinition);
            }
        }

        private void Start()
        {
            if (caseDefinition != null && _initTask == null)
            {
                _initTask = InitializeAsync();
            }
        }

        private void OnDestroy()
        {
            DisposeProviders();
        }

        private void DisposeProviders()
        {
            if (_embeddingProvider is IDisposable embDisp) embDisp.Dispose();
            if (_llmClient is IDisposable llmDisp) llmDisp.Dispose();
            _embeddingProvider = null;
            _llmClient = null;
        }

        public Task LoadCaseAsync(CaseDefinitionSO newCase, string runId = null)
        {
            caseDefinition = newCase;
            saveGameId = string.IsNullOrWhiteSpace(runId) ? "GAME_DEFAULT" : runId.Trim();
            _repository = newCase != null ? new CaseDataRepository(newCase) : null;
            _coordinator = null;
            _vectorStore?.Clear();
            DisposeProviders();

            if (newCase == null)
            {
                _initTask = Task.CompletedTask;
                return _initTask;
            }

            _initTask = InitializeAsync();
            return _initTask;
        }

        public void UnloadCase()
        {
            caseDefinition = null;
            _repository = null;
            _coordinator = null;
            _vectorStore?.Clear();
            DisposeProviders();
            _initTask = null;
        }

        public async Task InitializeAsync()
        {
            if (caseDefinition == null)
            {
                Debug.LogWarning("[InterrogationSessionRunner] CaseDefinitionSO is not assigned.");
                return;
            }

            try
            {
                _vectorStore = new InMemoryVectorStore();
                _saveRepository = new CaseSaveRepository();
                _repository ??= new CaseDataRepository(caseDefinition);
                RAGSettingsData ragSettings = aiSettings != null ? aiSettings.rag : new RAGSettingsData();
                _disclosureEngine = new DisclosureEngine(_repository, ragSettings);

                await BuildRagIndexAsync(ragSettings);

                _llmClient = useLiveLlm
                    ? new LMStudioChatClient(aiSettings?.llm ?? new LLMSettingsData())
                    : new OfflineFallbackLlmClient();

                CaseState initialState = CaseState.CreateFromCase(caseDefinition, saveGameId);
                _coordinator = new InterrogationTurnCoordinator(
                    caseDefinition,
                    aiSettings,
                    _ragService,
                    _disclosureEngine,
                    _llmClient,
                    _vectorStore,
                    _embeddingProvider,
                    initialState);

                Debug.Log($"[InterrogationSessionRunner] Ready for '{caseDefinition.Id}' (Docs: {_vectorStore.Count}).");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[InterrogationSessionRunner] Init failed: {ex.Message}");
            }
        }

        public bool HasNpcProfile(string npcProfileId)
        {
            if (_repository == null || string.IsNullOrWhiteSpace(npcProfileId)) return false;
            return _repository.GetNPC(npcProfileId.Trim()) != null;
        }

        public List<AiNpcInfo> GetAllCaseNpcs()
        {
            var list = new List<AiNpcInfo>();
            if (caseDefinition?.npcs == null) return list;

            for (int i = 0; i < caseDefinition.npcs.Count; i++)
            {
                NPCProfileSO p = caseDefinition.npcs[i];
                if (p == null || string.IsNullOrWhiteSpace(p.Id)) continue;
                list.Add(new AiNpcInfo
                {
                    ProfileId = p.Id,
                    DisplayName = p.DisplayName
                });
            }
            return list;
        }

        public List<AiEvidenceInfo> GetAllCaseEvidence()
        {
            var list = new List<AiEvidenceInfo>();
            if (caseDefinition?.evidence == null) return list;

            for (int i = 0; i < caseDefinition.evidence.Count; i++)
            {
                EvidenceSO ev = caseDefinition.evidence[i];
                if (ev == null || string.IsNullOrWhiteSpace(ev.Id)) continue;
                list.Add(new AiEvidenceInfo
                {
                    EvidenceId = ev.Id,
                    Title = ev.DisplayName
                });
            }
            return list;
        }

        public bool IsEvidenceCollected(string evidenceId)
        {
            return _coordinator?.CaseState != null && _coordinator.CaseState.HasEvidence(evidenceId);
        }

        public void CollectEvidence(string evidenceId)
        {
            if (_coordinator?.CaseState == null || string.IsNullOrWhiteSpace(evidenceId)) return;
            _coordinator.CaseState.CollectEvidence(evidenceId.Trim());
        }

        public void CollectEvidenceForMajorNode(string nodeId)
        {
            if (_coordinator?.CaseState == null || caseDefinition?.evidence == null || string.IsNullOrWhiteSpace(nodeId)) return;
            string key = nodeId.Trim();
            for (int i = 0; i < caseDefinition.evidence.Count; i++)
            {
                EvidenceSO ev = caseDefinition.evidence[i];
                if (ev == null || string.IsNullOrWhiteSpace(ev.Id)) continue;
                if (string.Equals(ev.Id, key, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ev.sourceLocationId, key, StringComparison.OrdinalIgnoreCase))
                {
                    _coordinator.CaseState.CollectEvidence(ev.Id);
                }
            }
        }

        public bool HasDiscoveredAllFacts(IReadOnlyList<string> factIds, DisclosureLevel minimumLevel = DisclosureLevel.Full)
        {
            if (_coordinator?.CaseState?.PlayerKnowledge == null || factIds == null || factIds.Count == 0) return false;
            bool anyChecked = false;
            for (int i = 0; i < factIds.Count; i++)
            {
                string id = factIds[i];
                if (string.IsNullOrWhiteSpace(id)) continue;
                anyChecked = true;
                if (!_coordinator.CaseState.PlayerKnowledge.IsFactDiscovered(id.Trim(), minimumLevel))
                {
                    return false;
                }
            }
            return anyChecked;
        }

        public void MarkFactsDiscovered(IReadOnlyList<string> factIds, DisclosureLevel level = DisclosureLevel.Full)
        {
            if (_coordinator?.CaseState?.PlayerKnowledge == null || factIds == null) return;
            for (int i = 0; i < factIds.Count; i++)
            {
                string id = factIds[i];
                if (!string.IsNullOrWhiteSpace(id))
                {
                    _coordinator.CaseState.PlayerKnowledge.DiscoverFact(id.Trim(), level);
                }
            }
        }

        public void SaveProgress()
        {
            if (_saveRepository == null || _coordinator == null) return;
            _saveRepository.Save(_coordinator.CaseState, _coordinator.RuntimeMemories, _coordinator.RuntimeTestimonies);
        }

        public AiNpcSnapshot GetNpcSnapshot(string npcProfileId, int playerCash)
        {
            if (_coordinator == null || _repository == null) return default;
            NPCProfileSO profile = _repository.GetNPC(npcProfileId);
            if (profile == null) return default;

            _coordinator.CaseState.PlayerCurrency = playerCash;
            NPCState npcState = _coordinator.CaseState.GetOrCreateNPCState(profile);

            return new AiNpcSnapshot
            {
                Fear = npcState != null ? npcState.Fear : 0f,
                Trust = npcState != null ? npcState.Trust : 0f,
                Strategy = npcState != null ? npcState.PreviousDialogueStrategy.ToString() : string.Empty,
                Emotion = npcState != null ? ActorContextBuilder.DeriveEmotion(profile, npcState.Fear, npcState.Trust) : "guarded",
                CollectedEvidenceCsv = GetCollectedEvidenceCsv()
            };
        }

        public async Task<AiTurnOutcome> ExecuteTurnAsync(
            string npcProfileId,
            string playerText,
            string activeEvidenceId,
            int proposedPrice,
            int playerCash,
            bool isNodeLocked = false,
            string lockedCoverLine = null,
            bool runLegacyProgression = true,
            CancellationToken externalToken = default,
            string verifiedLeadFact = null)
        {
            if (_initTask != null && !_initTask.IsCompleted)
            {
                await _initTask;
            }

            if (_coordinator == null)
            {
                throw new InvalidOperationException("InterrogationSessionRunner failed to initialize.");
            }

            _coordinator.CaseState.PlayerCurrency = playerCash;

            float timeout = aiSettings?.llm != null ? Mathf.Max(15f, aiSettings.llm.timeoutSeconds * 2f) : 60f;
            using (var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout)))
            using (var linked = externalToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token, externalToken)
                : null)
            {
                CancellationToken ct = linked != null ? linked.Token : timeoutCts.Token;
                InterrogationTurnResult result = await _coordinator.ExecuteTurnAsync(
                    npcProfileId,
                    playerText,
                    string.IsNullOrWhiteSpace(activeEvidenceId) ? null : activeEvidenceId.Trim(),
                    proposedPrice >= 0 ? (int?)proposedPrice : null,
                    ct,
                    isNodeLocked,
                    lockedCoverLine,
                    runLegacyProgression,
                    verifiedLeadFact);

                return BuildOutcome(npcProfileId, result);
            }
        }

        public async Task<AiTurnOutcome> AcceptMoneyDealAsync(
            string npcProfileId,
            string dealId,
            int playerCash,
            bool runLegacyProgression = true,
            CancellationToken externalToken = default,
            string verifiedLeadFact = null)
        {
            if (_initTask != null && !_initTask.IsCompleted)
            {
                await _initTask;
            }

            if (_coordinator == null)
            {
                throw new InvalidOperationException("InterrogationSessionRunner failed to initialize.");
            }

            _coordinator.CaseState.PlayerCurrency = playerCash;

            float timeout = aiSettings?.llm != null ? Mathf.Max(15f, aiSettings.llm.timeoutSeconds * 2f) : 60f;
            using (var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout)))
            using (var linked = externalToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token, externalToken)
                : null)
            {
                CancellationToken ct = linked != null ? linked.Token : timeoutCts.Token;
                InterrogationTurnResult result = await _coordinator.AcceptPendingDealAsync(
                    npcProfileId,
                    dealId,
                    ct,
                    runLegacyProgression,
                    verifiedLeadFact);

                return BuildOutcome(npcProfileId, result);
            }
        }

        private AiTurnOutcome BuildOutcome(string npcProfileId, InterrogationTurnResult result)
        {
            NPCProfileSO profile = _repository.GetNPC(npcProfileId);
            NPCState npcState = profile != null ? _coordinator.CaseState.GetOrCreateNPCState(profile) : null;
            ActorDealDirective directive = result.NegotiationResult?.Directive;
            DealSO deal = result.NegotiationResult?.Deal;

            string dealInfo = directive != null
                ? $"{directive.dealId}: {directive.currentStatus} ({directive.directiveType})"
                : string.Empty;

            bool playerEngagedDeal = result.NegotiationResult != null && result.NegotiationResult.PlayerEngagedDeal;
            bool hasPendingMoney = deal != null &&
                                   deal.benefitType == DealBenefitType.Money &&
                                   directive != null &&
                                   playerEngagedDeal &&
                                   (directive.currentStatus == DealStatus.Proposed ||
                                    directive.currentStatus == DealStatus.Negotiating) &&
                                   (directive.directiveType == "propose_offer" ||
                                    directive.directiveType == "counter_offer");

            int pendingPrice = 0;
            if (hasPendingMoney)
            {
                pendingPrice = directive.counterOfferPrice ??
                               (directive.proposedPrice > 0 ? directive.proposedPrice : deal.initialPrice);
            }

            return new AiTurnOutcome
            {
                Reply = result.Response.npcReply,
                Fear = npcState != null ? npcState.Fear : 0f,
                Trust = npcState != null ? npcState.Trust : 0f,
                UpdatedCurrency = _coordinator.CaseState.PlayerCurrency,
                Strategy = result.Decision.selectedStrategy.ToString(),
                Emotion = result.Decision.derivedEmotion,
                CollectedEvidenceCsv = GetCollectedEvidenceCsv(),
                DealSummary = dealInfo,
                ProgressionUnlocked = result.ProgressionResult != null && result.ProgressionResult.TriggeredRuleIds.Count > 0,
                ShouldEndConversation = result.Decision.selectedStrategy == DialogueStrategy.EndConversation,
                HasPendingMoneyDeal = hasPendingMoney,
                PendingDealId = hasPendingMoney ? deal.Id : string.Empty,
                PendingDealTitle = hasPendingMoney ? deal.DisplayName : string.Empty,
                PendingDealDescription = hasPendingMoney ? (deal.offerDescription ?? string.Empty) : string.Empty,
                PendingDealPrice = pendingPrice
            };
        }

        private string GetCollectedEvidenceCsv()
        {
            if (_coordinator?.CaseState?.EvidenceStates == null) return string.Empty;
            var ids = new List<string>();
            foreach (KeyValuePair<string, EvidenceState> kvp in _coordinator.CaseState.EvidenceStates)
            {
                if (kvp.Value != null && kvp.Value.IsCollected)
                {
                    ids.Add(kvp.Key);
                }
            }
            return string.Join(",", ids);
        }

        private async Task BuildRagIndexAsync(RAGSettingsData ragSettings)
        {
            var docBuilder = new RAGDocumentBuilder();
            IReadOnlyList<RAGDocument> docs = docBuilder.Build(caseDefinition);
            _vectorStore.Clear();

            EmbeddingSettingsData embSettings = aiSettings != null ? aiSettings.embedding : new EmbeddingSettingsData();
            float timeout = aiSettings?.llm != null ? aiSettings.llm.timeoutSeconds : 15f;

            if (useLiveEmbeddings && aiSettings != null)
            {
                try
                {
                    var provider = new LMStudioEmbeddingProvider(embSettings, timeout);
                    _embeddingProvider = provider;
                    IEmbeddingCache cache = embSettings.enableCache
                        ? JsonEmbeddingCache.CreateForCase(caseDefinition.Id, embSettings)
                        : null;

                    var indexer = new CaseEmbeddingIndexer(docBuilder, provider, cache, aiSettings);
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Mathf.Max(15f, timeout * 2f))))
                    {
                        EmbeddingIndexResult indexed = await indexer.BuildOrUpdateIndexAsync(caseDefinition, cts.Token);
                        _vectorStore.UpsertStaticIndex(indexed);
                    }
                }
                catch (Exception ex)
                {
                    if (!fallbackToKeywordIfOffline) throw;
                    Debug.LogWarning($"[InterrogationSessionRunner] Embedding offline ({ex.Message}). Using keyword RAG fallback.");
                    LoadKeywordOnly(docs);
                }
            }
            else
            {
                LoadKeywordOnly(docs);
            }

            _ragService = new HybridRAGService(
                _vectorStore,
                _embeddingProvider,
                ragSettings,
                fallbackToKeywordOnEmbeddingError: fallbackToKeywordIfOffline);
        }

        private void LoadKeywordOnly(IReadOnlyList<RAGDocument> docs)
        {
            for (int i = 0; i < docs.Count; i++)
            {
                _vectorStore.Upsert(docs[i], null);
            }
        }

        private sealed class OfflineFallbackLlmClient : ILlmChatClient
        {
            public Task<string> CompleteJsonAsync(
                string systemPrompt,
                string userPrompt,
                float temperature,
                int maxTokens,
                CancellationToken cancellationToken = default)
            {
                if (userPrompt != null && userPrompt.Contains("PlayerMessage:"))
                {
                    return Task.FromResult("{\"intent\":\"AskInformation\",\"matchedKeywords\":[],\"targetDealId\":\"\",\"proposedPrice\":-1,\"needsClarification\":false,\"confidence\":0.8}");
                }
                return Task.FromResult("{\"npcReply\":\"(Offline Fallback) Enable Use Live LLM and LM Studio to get full AI responses.\",\"citedClaimIds\":[]}");
            }
        }
    }
}
