using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Game.Interrogation
{
    public sealed class RAGQueryTestSnapshot
    {
        public string QueryText;
        public IReadOnlyList<RetrievalCandidate> Candidates = Array.Empty<RetrievalCandidate>();
        public AuthorizedContext AuthorizedContext;
        public ActorContext ActorContext;
        public string ActorContextJson = string.Empty;
    }

    /// <summary>
    /// Pure runtime controller for testing State-Aware Hybrid RAG + DisclosureEngine in a scene.
    /// UI presentation is decoupled and handled by components under Scripts/UI/.
    /// </summary>
    public sealed class RAGQueryTestHarness : MonoBehaviour
    {
        [Header("Authoring Assets")]
        public CaseDefinitionSO caseDefinition;
        public AISettingsSO aiSettings;

        [Header("Mode")]
        public bool useLiveEmbeddings = true;
        public bool fallbackToKeywordIfOffline = true;

        private CaseDataRepository _repository;
        private CaseState _caseState;
        private InMemoryVectorStore _vectorStore;
        private IEmbeddingProvider _embeddingProvider;
        private HybridRAGService _ragService;
        private DisclosureEngine _disclosureEngine;
        private ActorContextBuilder _actorContextBuilder;

        private readonly List<NPCProfileSO> _npcs = new List<NPCProfileSO>();
        private int _selectedNpcIndex;
        private string _saveGameId = "SAVE_A";

        public CaseDefinitionSO CaseDefinition => caseDefinition;
        public CaseState CaseState => _caseState;
        public IReadOnlyList<NPCProfileSO> NPCs => _npcs;
        public int SelectedNpcIndex => _selectedNpcIndex;
        public NPCProfileSO SelectedNPC => _selectedNpcIndex >= 0 && _selectedNpcIndex < _npcs.Count ? _npcs[_selectedNpcIndex] : null;
        public string SaveGameId => _saveGameId;
        public string IndexStatus { get; private set; } = "Not initialized";
        public string LastNote { get; private set; } = string.Empty;
        public bool IsBusy { get; private set; }

        public event Action StateChanged;
        public event Action StatusChanged;
        public event Action<RAGQueryTestSnapshot> QueryCompleted;

        private async void Start()
        {
            await InitializeAsync();
        }

        private void OnDestroy()
        {
            if (_embeddingProvider is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        public async Task InitializeAsync()
        {
            if (caseDefinition == null)
            {
                IndexStatus = "Error: CaseDefinitionSO is not assigned.";
                StatusChanged?.Invoke();
                return;
            }

            LastNote = string.Empty;
            _repository = new CaseDataRepository(caseDefinition);
            _caseState = CaseState.CreateFromCase(caseDefinition, _saveGameId);
            _vectorStore = new InMemoryVectorStore();
            _npcs.Clear();
            if (caseDefinition.npcs != null) _npcs.AddRange(caseDefinition.npcs);
            _selectedNpcIndex = 0;

            RAGSettingsData ragSettings = aiSettings != null ? aiSettings.rag : new RAGSettingsData();
            _disclosureEngine = new DisclosureEngine(_repository, ragSettings);
            _actorContextBuilder = new ActorContextBuilder(ragSettings.contextTokenBudget);

            StateChanged?.Invoke();
            await RebuildIndexAsync();
        }

        public async Task RebuildIndexAsync()
        {
            if (IsBusy || caseDefinition == null) return;
            IsBusy = true;
            LastNote = string.Empty;
            StatusChanged?.Invoke();

            try
            {
                if (_embeddingProvider is IDisposable oldDisp)
                {
                    oldDisp.Dispose();
                    _embeddingProvider = null;
                }

                var docBuilder = new RAGDocumentBuilder();
                IReadOnlyList<RAGDocument> docs = docBuilder.Build(caseDefinition);
                _vectorStore.Clear();

                RAGSettingsData ragSettings = aiSettings != null ? aiSettings.rag : new RAGSettingsData();
                EmbeddingSettingsData embSettings = aiSettings != null ? aiSettings.embedding : new EmbeddingSettingsData();
                float timeout = aiSettings != null && aiSettings.llm != null ? aiSettings.llm.timeoutSeconds : 15f;

                if (useLiveEmbeddings && aiSettings != null)
                {
                    IndexStatus = $"Indexing {docs.Count} docs via LM Studio ({embSettings.embeddingModelId})...";
                    StatusChanged?.Invoke();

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
                            EmbeddingIndexResult res = await indexer.BuildOrUpdateIndexAsync(caseDefinition, cts.Token);
                            _vectorStore.UpsertStaticIndex(res);
                            IndexStatus = $"Live BGE-M3 Ready | Docs: {res.TotalDocuments} | Cache Hits: {res.CacheHits} | Embedded: {res.NewlyEmbedded}";
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!fallbackToKeywordIfOffline) throw;

                        LoadKeywordOnlyDocs(docs);
                        LastNote = $"LM Studio unavailable ({ex.Message}). Using Keyword-Only fallback.";
                        IndexStatus = $"Keyword-Only Fallback Ready | Docs: {docs.Count}";
                    }
                }
                else
                {
                    LoadKeywordOnlyDocs(docs);
                    IndexStatus = $"Keyword-Only Mode Ready | Docs: {docs.Count}";
                }

                _ragService = new HybridRAGService(_vectorStore, _embeddingProvider, ragSettings, fallbackToKeywordOnEmbeddingError: fallbackToKeywordIfOffline);
            }
            catch (Exception ex)
            {
                LastNote = ex.Message;
                IndexStatus = "Initialization failed.";
            }
            finally
            {
                IsBusy = false;
                StatusChanged?.Invoke();
            }
        }

        public async Task RunQueryAsync(string queryText, string keywordHintsCsv)
        {
            if (IsBusy || _ragService == null || _caseState == null || SelectedNPC == null) return;
            IsBusy = true;
            LastNote = string.Empty;
            StatusChanged?.Invoke();

            try
            {
                NPCProfileSO npc = SelectedNPC;
                NPCState npcState = _caseState.GetOrCreateNPCState(npc);

                string[] hints = string.IsNullOrWhiteSpace(keywordHintsCsv)
                    ? Array.Empty<string>()
                    : keywordHintsCsv.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < hints.Length; i++) hints[i] = hints[i].Trim();

                var query = new RetrievalQuery
                {
                    caseId = caseDefinition.Id,
                    saveGameId = _caseState.SaveGameId,
                    npcId = npc.Id,
                    queryText = queryText ?? string.Empty,
                    keywordHints = hints,
                    includeMemories = true
                };

                IReadOnlyList<RetrievalCandidate> candidates;
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                {
                    candidates = await _ragService.RetrieveAsync(query, cts.Token);
                }

                var ruleCtx = new RuleContext(_caseState, npcState);
                AuthorizedContext authorized = _disclosureEngine.Authorize(candidates, ruleCtx);

                var decision = new DirectorDecision
                {
                    selectedStrategy = authorized.allowedClaims.Count > 0
                        ? DialogueStrategy.PartialDisclosure
                        : DialogueStrategy.Deny,
                    derivedEmotion = ActorContextBuilder.DeriveEmotion(npc, npcState.Fear, npcState.Trust),
                    authorizedClaims = authorized.allowedClaims,
                    authorizedCoverStory = authorized.authorizedCoverStories.Count > 0
                        ? authorized.authorizedCoverStories[0]
                        : string.Empty
                };

                ActorContext actorCtx = _actorContextBuilder.Build(
                    npc,
                    npcState,
                    authorized,
                    decision,
                    new InterrogationSessionState { NPCId = npc.Id },
                    queryText);

                var snapshot = new RAGQueryTestSnapshot
                {
                    QueryText = queryText ?? string.Empty,
                    Candidates = candidates,
                    AuthorizedContext = authorized,
                    ActorContext = actorCtx,
                    ActorContextJson = JsonUtility.ToJson(actorCtx, true)
                };

                QueryCompleted?.Invoke(snapshot);
            }
            catch (Exception ex)
            {
                LastNote = ex.Message;
            }
            finally
            {
                IsBusy = false;
                StatusChanged?.Invoke();
            }
        }

        public async Task AddTestMemoryAsync(string memoryContent)
        {
            if (_vectorStore == null || _caseState == null || SelectedNPC == null || string.IsNullOrWhiteSpace(memoryContent))
            {
                return;
            }

            NPCProfileSO npc = SelectedNPC;
            var memory = new MemoryRecord
            {
                MemoryId = $"MEM_{DateTime.UtcNow.Ticks}",
                SaveGameId = _caseState.SaveGameId,
                CaseId = caseDefinition.Id,
                NPCId = npc.Id,
                Content = memoryContent.Trim(),
                Importance = 0.7f,
                TruthStatus = TruthStatus.Canonical
            };

            float[] vec = null;
            if (_embeddingProvider != null)
            {
                try
                {
                    vec = await _embeddingProvider.EmbedAsync(memory.Content, CancellationToken.None);
                }
                catch
                {
                    vec = null;
                }
            }

            _vectorStore.UpsertMemory(memory, vec);
            IndexStatus = $"Added memory to {_caseState.SaveGameId} for {npc.Id} (Store: {_vectorStore.Count})";
            StatusChanged?.Invoke();
        }

        public NPCState GetSelectedNPCState()
        {
            if (_caseState == null || SelectedNPC == null) return null;
            return _caseState.GetOrCreateNPCState(SelectedNPC);
        }

        public void SelectNpc(int index)
        {
            if (index < 0 || index >= _npcs.Count) return;
            _selectedNpcIndex = index;
            StateChanged?.Invoke();
        }

        public void SetFear(float value)
        {
            GetSelectedNPCState()?.SetFear(value);
            StateChanged?.Invoke();
        }

        public void SetTrust(float value)
        {
            GetSelectedNPCState()?.SetTrust(value);
            StateChanged?.Invoke();
        }

        public void SetSaveGameId(string saveId)
        {
            _saveGameId = string.IsNullOrWhiteSpace(saveId) ? "SAVE_A" : saveId.Trim();
            if (_caseState != null) _caseState.SaveGameId = _saveGameId;
            StateChanged?.Invoke();
        }

        public void AddCurrency(int amount)
        {
            if (_caseState == null) return;
            _caseState.PlayerCurrency = Math.Max(0, _caseState.PlayerCurrency + amount);
            StateChanged?.Invoke();
        }

        public void ResetCaseState()
        {
            if (caseDefinition == null) return;
            _caseState = CaseState.CreateFromCase(caseDefinition, _saveGameId);
            StateChanged?.Invoke();
        }

        public void SetEvidenceCollected(string evidenceId, bool collected)
        {
            if (_caseState == null || string.IsNullOrWhiteSpace(evidenceId)) return;
            if (collected) _caseState.CollectEvidence(evidenceId);
            else _caseState.GetOrCreateEvidenceState(evidenceId).IsCollected = false;
            StateChanged?.Invoke();
        }

        public void PresentEvidenceToSelectedNpc(string evidenceId)
        {
            if (_caseState == null || SelectedNPC == null) return;
            _caseState.PresentEvidenceToNPC(evidenceId, SelectedNPC.Id);
            StateChanged?.Invoke();
        }

        public void AnalyzeEvidence(string evidenceId, string stageId)
        {
            if (_caseState == null) return;
            _caseState.MarkEvidenceAnalyzed(evidenceId, stageId);
            StateChanged?.Invoke();
        }

        public void AcceptDeal(DealSO deal)
        {
            if (_caseState == null || deal == null) return;
            if (_caseState.DealStates.TryGetValue(deal.Id, out DealState ds))
            {
                ds.Accept(deal.initialPrice);
                StateChanged?.Invoke();
            }
        }

        public void FulfillDeal(string dealId)
        {
            if (_caseState == null || string.IsNullOrWhiteSpace(dealId)) return;
            if (_caseState.DealStates.TryGetValue(dealId, out DealState ds))
            {
                ds.MarkFulfilled();
                StateChanged?.Invoke();
            }
        }

        public void SetFactDiscovered(string factId, bool discovered)
        {
            if (_caseState == null || string.IsNullOrWhiteSpace(factId)) return;
            if (discovered) _caseState.PlayerKnowledge.DiscoverFact(factId, DisclosureLevel.Full);
            else _caseState.PlayerKnowledge.DiscoveredFacts.Remove(factId);
            StateChanged?.Invoke();
        }

        private void LoadKeywordOnlyDocs(IReadOnlyList<RAGDocument> docs)
        {
            for (int i = 0; i < docs.Count; i++)
            {
                _vectorStore.Upsert(docs[i], null);
            }
        }
    }
}
