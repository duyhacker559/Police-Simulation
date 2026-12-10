using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// Standalone runtime controller for interactive LLM + Hybrid RAG interrogation testing.
    /// Decoupled from UI presentation (handled under Scripts/UI/).
    /// </summary>
    public sealed class InterrogationChatTestHarness : MonoBehaviour
    {
        [Header("Authoring Assets")]
        public CaseDefinitionSO caseDefinition;
        public AISettingsSO aiSettings;

        [Header("Mode")]
        public bool useLiveLlm = true;
        public bool useLiveEmbeddings = true;
        public bool fallbackToKeywordIfOffline = true;

        private InMemoryVectorStore _vectorStore;
        private IEmbeddingProvider _embeddingProvider;
        private ILlmChatClient _llmClient;
        private HybridRAGService _ragService;
        private DisclosureEngine _disclosureEngine;
        private InterrogationTurnCoordinator _coordinator;
        private CaseSaveRepository _saveRepository;

        private readonly List<NPCProfileSO> _npcs = new List<NPCProfileSO>();
        private int _selectedNpcIndex;
        private string _selectedEvidenceId = string.Empty;
        private string _saveGameId = "SAVE_A";

        public CaseDefinitionSO CaseDefinition => caseDefinition;
        public CaseState CaseState => _coordinator?.CaseState;
        public InterrogationTurnCoordinator Coordinator => _coordinator;
        public IReadOnlyList<NPCProfileSO> NPCs => _npcs;
        public int SelectedNpcIndex => _selectedNpcIndex;
        public NPCProfileSO SelectedNPC => _selectedNpcIndex >= 0 && _selectedNpcIndex < _npcs.Count ? _npcs[_selectedNpcIndex] : null;
        public string SelectedEvidenceId => _selectedEvidenceId;
        public string SaveGameId => _saveGameId;
        public string StatusText { get; private set; } = "Not initialized";
        public string LastNote { get; private set; } = string.Empty;
        public bool IsBusy { get; private set; }

        public event Action StateChanged;
        public event Action StatusChanged;
        public event Action<InterrogationTurnResult> TurnCompleted;
        public event Action<string> TurnFailed;

        private async void Start()
        {
            await InitializeAsync();
        }

        private void OnDestroy()
        {
            DisposeClients();
        }

        public async Task InitializeAsync()
        {
            if (caseDefinition == null)
            {
                StatusText = "Error: CaseDefinitionSO is not assigned.";
                StatusChanged?.Invoke();
                return;
            }

            IsBusy = true;
            LastNote = string.Empty;
            StatusText = "Initializing Interrogation LLM + RAG...";
            StatusChanged?.Invoke();

            try
            {
                DisposeClients();

                _npcs.Clear();
                if (caseDefinition.npcs != null)
                {
                    _npcs.AddRange(caseDefinition.npcs);
                }
                _selectedNpcIndex = 0;

                _vectorStore = new InMemoryVectorStore();
                _saveRepository = new CaseSaveRepository();
                var repository = new CaseDataRepository(caseDefinition);
                RAGSettingsData ragSettings = aiSettings != null ? aiSettings.rag : new RAGSettingsData();
                _disclosureEngine = new DisclosureEngine(repository, ragSettings);

                await BuildRagIndexAsync();
                RebuildCoordinator(CaseState.CreateFromCase(caseDefinition, _saveGameId));

                StatusText = useLiveLlm
                    ? $"Ready | LLM: {aiSettings?.llm?.chatModelId ?? "qwen2.5-7b-instruct"} | Save: {_saveGameId}"
                    : $"Ready (Offline Mock LLM) | Save: {_saveGameId}";
            }
            catch (Exception ex)
            {
                LastNote = ex.Message;
                StatusText = "Initialization failed.";
            }
            finally
            {
                IsBusy = false;
                StatusChanged?.Invoke();
                StateChanged?.Invoke();
            }
        }

        public void SetUseLiveLlm(bool live)
        {
            if (useLiveLlm == live) return;
            useLiveLlm = live;
            RebuildCoordinator(_coordinator?.CaseState ?? CaseState.CreateFromCase(caseDefinition, _saveGameId));
            StatusText = useLiveLlm
                ? $"Live LLM Enabled ({aiSettings?.llm?.chatModelId ?? "qwen2.5-7b-instruct"})"
                : "Offline Mock LLM Enabled (for offline UI testing)";
            StatusChanged?.Invoke();
        }

        public void SelectNpc(int index)
        {
            if (index < 0 || index >= _npcs.Count) return;
            _selectedNpcIndex = index;
            StateChanged?.Invoke();
        }

        public void SelectEvidenceForTurn(string evidenceId)
        {
            _selectedEvidenceId = evidenceId ?? string.Empty;
            StateChanged?.Invoke();
        }

        public void CollectEvidence(string evidenceId, bool collected)
        {
            if (CaseState == null || string.IsNullOrWhiteSpace(evidenceId)) return;
            EvidenceState ev = CaseState.GetOrCreateEvidenceState(evidenceId);
            ev.IsCollected = collected;
            if (!collected)
            {
                ev.PresentedToNpcIds.Clear();
                foreach (NPCState npc in CaseState.NPCStates.Values)
                {
                    npc.PresentedEvidenceIds.Remove(evidenceId);
                }
            }
            StateChanged?.Invoke();
        }

        public void AddCurrency(int delta)
        {
            if (CaseState == null) return;
            CaseState.PlayerCurrency = Mathf.Max(0, CaseState.PlayerCurrency + delta);
            StateChanged?.Invoke();
        }

        public void SwitchSaveSlot(string saveId)
        {
            if (string.IsNullOrWhiteSpace(saveId)) return;
            _saveGameId = saveId.Trim();

            if (_saveRepository != null && _saveRepository.TryLoad(
                _saveGameId,
                out CaseState loaded,
                out List<MemoryRecord> memories,
                out List<TestimonyRecord> testimonies))
            {
                _coordinator.LoadState(loaded, memories, testimonies);
                ReindexMemoriesKeywordOnly(memories);
                LastNote = $"Loaded save slot '{_saveGameId}' ({memories.Count} memories).";
            }
            else
            {
                _coordinator.LoadState(CaseState.CreateFromCase(caseDefinition, _saveGameId));
                LastNote = $"Started fresh state for '{_saveGameId}'.";
            }

            StatusText = $"Active Save: {_saveGameId}";
            StatusChanged?.Invoke();
            StateChanged?.Invoke();
        }

        public void SaveCurrentSlot()
        {
            if (_saveRepository == null || _coordinator == null) return;
            _coordinator.CaseState.SaveGameId = _saveGameId;
            _saveRepository.Save(_coordinator.CaseState, _coordinator.RuntimeMemories, _coordinator.RuntimeTestimonies);
            LastNote = $"Saved '{_saveGameId}' -> {_saveRepository.GetSaveFilePath(_saveGameId)}";
            StatusChanged?.Invoke();
        }

        public void LoadCurrentSlot()
        {
            if (_saveRepository == null || _coordinator == null) return;
            if (_saveRepository.TryLoad(
                _saveGameId,
                out CaseState loaded,
                out List<MemoryRecord> memories,
                out List<TestimonyRecord> testimonies))
            {
                _coordinator.LoadState(loaded, memories, testimonies);
                ReindexMemoriesKeywordOnly(memories);
                LastNote = $"Loaded '{_saveGameId}' ({memories.Count} memories, {testimonies.Count} testimonies).";
            }
            else
            {
                LastNote = $"No save file found for '{_saveGameId}'.";
            }

            StatusChanged?.Invoke();
            StateChanged?.Invoke();
        }

        public void ResetCaseState()
        {
            if (caseDefinition == null || _coordinator == null) return;
            _coordinator.LoadState(CaseState.CreateFromCase(caseDefinition, _saveGameId));
            _selectedEvidenceId = string.Empty;
            LastNote = $"Reset runtime state for '{_saveGameId}'.";
            StatusChanged?.Invoke();
            StateChanged?.Invoke();
        }

        public async Task SendPlayerMessageAsync(string playerMessage, int? proposedPrice = null)
        {
            if (IsBusy || _coordinator == null || SelectedNPC == null || string.IsNullOrWhiteSpace(playerMessage))
            {
                return;
            }

            IsBusy = true;
            LastNote = string.Empty;
            StatusText = $"Waiting for LLM ({SelectedNPC.DisplayName})...";
            StatusChanged?.Invoke();

            try
            {
                float timeout = aiSettings?.llm != null ? Mathf.Max(10f, aiSettings.llm.timeoutSeconds * 2f) : 60f;
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout)))
                {
                    if (!string.IsNullOrWhiteSpace(_selectedEvidenceId) && !CaseState.HasEvidence(_selectedEvidenceId))
                    {
                        CaseState.CollectEvidence(_selectedEvidenceId);
                    }

                    InterrogationTurnResult result = await _coordinator.ExecuteTurnAsync(
                        SelectedNPC.Id,
                        playerMessage.Trim(),
                        string.IsNullOrWhiteSpace(_selectedEvidenceId) ? null : _selectedEvidenceId,
                        proposedPrice,
                        cts.Token);

                    StatusText = $"Ready | Turn #{result.TurnId} | Strategy: {result.Decision.selectedStrategy}";
                    if (result.Response.usedFallback)
                    {
                        LastNote = "ResponseGuard applied safe fallback.";
                    }

                    TurnCompleted?.Invoke(result);
                    StateChanged?.Invoke();
                }
            }
            catch (Exception ex)
            {
                LastNote = $"Turn rolled back: {ex.Message}";
                StatusText = "LLM Error (State Rolled Back)";
                TurnFailed?.Invoke(ex.Message);
                StateChanged?.Invoke();
            }
            finally
            {
                IsBusy = false;
                StatusChanged?.Invoke();
            }
        }

        public async Task AcceptPendingMoneyDealAsync(string dealId)
        {
            if (IsBusy || _coordinator == null || SelectedNPC == null || string.IsNullOrWhiteSpace(dealId))
            {
                return;
            }

            IsBusy = true;
            LastNote = string.Empty;
            StatusText = $"Confirming deal {dealId} ({SelectedNPC.DisplayName})...";
            StatusChanged?.Invoke();

            try
            {
                float timeout = aiSettings?.llm != null ? Mathf.Max(10f, aiSettings.llm.timeoutSeconds * 2f) : 60f;
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout)))
                {
                    InterrogationTurnResult result = await _coordinator.AcceptPendingDealAsync(
                        SelectedNPC.Id,
                        dealId.Trim(),
                        cts.Token);

                    StatusText = $"Ready | Deal {dealId} | Strategy: {result.Decision.selectedStrategy}";
                    if (result.Response.usedFallback)
                    {
                        LastNote = "ResponseGuard applied safe fallback.";
                    }

                    TurnCompleted?.Invoke(result);
                    StateChanged?.Invoke();
                }
            }
            catch (Exception ex)
            {
                LastNote = $"Deal rolled back: {ex.Message}";
                StatusText = "Deal Error (State Rolled Back)";
                TurnFailed?.Invoke(ex.Message);
                StateChanged?.Invoke();
            }
            finally
            {
                IsBusy = false;
                StatusChanged?.Invoke();
            }
        }

        private async Task BuildRagIndexAsync()
        {
            var docBuilder = new RAGDocumentBuilder();
            IReadOnlyList<RAGDocument> docs = docBuilder.Build(caseDefinition);
            _vectorStore.Clear();

            RAGSettingsData ragSettings = aiSettings != null ? aiSettings.rag : new RAGSettingsData();
            EmbeddingSettingsData embSettings = aiSettings != null ? aiSettings.embedding : new EmbeddingSettingsData();
            float timeout = aiSettings?.llm != null ? aiSettings.llm.timeoutSeconds : 15f;

            if (useLiveEmbeddings && aiSettings != null)
            {
                try
                {
                    var liveProvider = new LMStudioEmbeddingProvider(embSettings, timeout);
                    _embeddingProvider = liveProvider;
                    IEmbeddingCache cache = embSettings.enableCache
                        ? JsonEmbeddingCache.CreateForCase(caseDefinition.Id, embSettings)
                        : null;

                    var indexer = new CaseEmbeddingIndexer(docBuilder, liveProvider, cache, aiSettings);
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Mathf.Max(15f, timeout * 2f))))
                    {
                        EmbeddingIndexResult indexResult = await indexer.BuildOrUpdateIndexAsync(caseDefinition, cts.Token);
                        _vectorStore.UpsertStaticIndex(indexResult);
                    }
                }
                catch (Exception ex)
                {
                    if (!fallbackToKeywordIfOffline) throw;
                    UpsertKeywordDocs(docs);
                    LastNote = $"Embedding offline ({ex.Message}). Using keyword RAG fallback.";
                }
            }
            else
            {
                UpsertKeywordDocs(docs);
            }

            _ragService = new HybridRAGService(
                _vectorStore,
                _embeddingProvider,
                ragSettings,
                fallbackToKeywordOnEmbeddingError: fallbackToKeywordIfOffline);
        }

        private void RebuildCoordinator(CaseState stateToUse)
        {
            if (_llmClient is IDisposable oldLlm)
            {
                oldLlm.Dispose();
                _llmClient = null;
            }

            if (useLiveLlm)
            {
                LLMSettingsData llmSettings = aiSettings?.llm ?? new LLMSettingsData();
                _llmClient = new LMStudioChatClient(llmSettings);
            }
            else
            {
                _llmClient = new OfflineDemoLlmClient();
            }

            _coordinator = new InterrogationTurnCoordinator(
                caseDefinition,
                aiSettings,
                _ragService,
                _disclosureEngine,
                _llmClient,
                _vectorStore,
                _embeddingProvider,
                stateToUse);
        }

        private void UpsertKeywordDocs(IReadOnlyList<RAGDocument> docs)
        {
            for (int i = 0; i < docs.Count; i++)
            {
                _vectorStore.Upsert(docs[i], null);
            }
        }

        private void ReindexMemoriesKeywordOnly(IReadOnlyList<MemoryRecord> memories)
        {
            if (_vectorStore == null || memories == null) return;
            for (int i = 0; i < memories.Count; i++)
            {
                _vectorStore.UpsertMemory(memories[i], null);
            }
        }

        private void DisposeClients()
        {
            if (_embeddingProvider is IDisposable embDisp)
            {
                embDisp.Dispose();
                _embeddingProvider = null;
            }
            if (_llmClient is IDisposable llmDisp)
            {
                llmDisp.Dispose();
                _llmClient = null;
            }
        }

        private sealed class OfflineDemoLlmClient : ILlmChatClient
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
                    string lower = userPrompt.ToLowerInvariant();
                    string intent = "AskInformation";
                    if (lower.Contains("pressure") || lower.Contains("confess") || lower.Contains("lying")) intent = "Pressure";
                    else if (lower.Contains("money") || lower.Contains("deal") || lower.Contains("pay") || lower.Contains("offer")) intent = "OfferRelevantBenefit";

                    return Task.FromResult($"{{\"intent\":\"{intent}\",\"matchedKeywords\":[],\"targetDealId\":\"\",\"proposedPrice\":-1,\"needsClarification\":false,\"confidence\":0.8}}");
                }

                return Task.FromResult("{\"npcReply\":\"(Offline Mock) I can only speak about what is already confirmed in the case file.\",\"citedClaimIds\":[]}");
            }
        }
    }
}
