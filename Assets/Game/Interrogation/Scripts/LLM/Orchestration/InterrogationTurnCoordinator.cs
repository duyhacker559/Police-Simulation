using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PoliceInterrogation
{
    public sealed class InterrogationTurnResult
    {
        public string NPCId;
        public int TurnId;
        public IntentResult Intent;
        public DirectorDecision Decision;
        public AuthorizedContext AuthorizedContext;
        public ActorContext ActorContext;
        public ActorResponse Response;
        public float AppliedFearDelta;
        public float AppliedTrustDelta;
        public NegotiationTurnResult NegotiationResult;
        public ProgressionUpdateResult ProgressionResult;
        public MemoryRecord RecordedMemory;
        public List<TestimonyRecord> RecordedTestimonies = new List<TestimonyRecord>();
    }

    /// <summary>
    /// Orchestrates one complete interrogation turn:
    /// Call 1 (Intent) -> C# Psychology & Negotiation -> Hybrid RAG + DisclosureEngine ->
    /// StrategyDirector -> ActorContextBuilder -> Call 2 (NPC Actor) -> ResponseGuard ->
    /// Atomic commit (PlayerKnowledge, ProgressionEvaluator, MemoryRecord, TestimonyRecord).
    /// Rolls back CaseState cleanly if an LLM call fails or is cancelled.
    /// </summary>
    public sealed class InterrogationTurnCoordinator
    {
        private readonly CaseDefinitionSO _caseDefinition;
        private readonly AISettingsSO _aiSettings;
        private readonly CaseDataRepository _repository;
        private readonly IRAGService _ragService;
        private readonly IDisclosureEngine _disclosureEngine;
        private readonly IntentAnalyzer _intentAnalyzer;
        private readonly NPCActorService _actorService;
        private readonly PsychologyEngine _psychologyEngine;
        private readonly NegotiationEngine _negotiationEngine;
        private readonly StrategyDirector _strategyDirector;
        private readonly ActorContextBuilder _contextBuilder;
        private readonly ResponseGuard _responseGuard;
        private readonly ProgressionEvaluator _progressionEvaluator;
        private readonly CaseSaveRepository _snapshotSerializer = new CaseSaveRepository();
        private readonly InMemoryVectorStore _memoryVectorStore;
        private readonly IEmbeddingProvider _embeddingProvider;

        private readonly HashSet<string> _busyNpcIds = new HashSet<string>(StringComparer.Ordinal);

        public CaseDefinitionSO CaseDefinition => _caseDefinition;
        public CaseDataRepository Repository => _repository;
        public CaseState CaseState { get; private set; }
        public Dictionary<string, InterrogationSessionState> Sessions { get; } = new Dictionary<string, InterrogationSessionState>();
        public List<MemoryRecord> RuntimeMemories { get; } = new List<MemoryRecord>();
        public List<TestimonyRecord> RuntimeTestimonies { get; } = new List<TestimonyRecord>();
        public bool IsBusy => _busyNpcIds.Count > 0;
        public bool IsNpcBusy(string npcId) => !string.IsNullOrWhiteSpace(npcId) && _busyNpcIds.Contains(npcId.Trim());

        public InterrogationTurnCoordinator(
            CaseDefinitionSO caseDefinition,
            AISettingsSO aiSettings,
            IRAGService ragService,
            IDisclosureEngine disclosureEngine,
            ILlmChatClient chatClient,
            InMemoryVectorStore memoryVectorStore = null,
            IEmbeddingProvider embeddingProvider = null,
            CaseState initialCaseState = null)
        {
            _caseDefinition = caseDefinition ?? throw new ArgumentNullException(nameof(caseDefinition));
            _aiSettings = aiSettings;
            _ragService = ragService ?? throw new ArgumentNullException(nameof(ragService));
            _disclosureEngine = disclosureEngine ?? throw new ArgumentNullException(nameof(disclosureEngine));
            if (chatClient == null) throw new ArgumentNullException(nameof(chatClient));

            _repository = new CaseDataRepository(caseDefinition);
            _intentAnalyzer = new IntentAnalyzer(chatClient, aiSettings);
            _actorService = new NPCActorService(chatClient, aiSettings);
            _psychologyEngine = new PsychologyEngine(aiSettings);
            _negotiationEngine = new NegotiationEngine();
            _strategyDirector = new StrategyDirector();
            _contextBuilder = new ActorContextBuilder(aiSettings?.rag != null ? aiSettings.rag.contextTokenBudget : 1500);
            _responseGuard = new ResponseGuard();
            _progressionEvaluator = new ProgressionEvaluator();
            _memoryVectorStore = memoryVectorStore;
            _embeddingProvider = embeddingProvider;

            CaseState = initialCaseState ?? CaseState.CreateFromCase(caseDefinition);
        }

        public InterrogationSessionState GetOrCreateSession(string npcId)
        {
            if (string.IsNullOrWhiteSpace(npcId)) throw new ArgumentException("NPC ID required.", nameof(npcId));

            if (!Sessions.TryGetValue(npcId, out InterrogationSessionState session))
            {
                session = new InterrogationSessionState
                {
                    SessionId = $"SESSION_{CaseState.SaveGameId}_{npcId}",
                    CaseId = CaseState.CaseId,
                    SaveGameId = CaseState.SaveGameId,
                    NPCId = npcId,
                    IsActive = true
                };
                Sessions[npcId] = session;
            }

            return session;
        }

        public async Task<InterrogationTurnResult> ExecuteTurnAsync(
            string npcId,
            string playerMessage,
            string activeEvidenceId = null,
            int? proposedDealPrice = null,
            CancellationToken cancellationToken = default,
            bool isNodeLocked = false,
            string lockedCoverLine = null,
            bool runLegacyProgression = true,
            string verifiedLeadFact = null)
        {
            if (IsNpcBusy(npcId))
            {
                throw new InvalidOperationException($"Another interrogation turn is already in progress for '{npcId}'.");
            }

            NPCProfileSO profile = _repository.GetNPC(npcId);
            if (profile == null)
            {
                throw new ArgumentException($"Unknown NPC '{npcId}' in case '{_caseDefinition.Id}'.", nameof(npcId));
            }

            string lockKey = npcId.Trim();
            _busyNpcIds.Add(lockKey);
            string preTurnSnapshot = _busyNpcIds.Count == 1
                ? _snapshotSerializer.SerializeToJson(CaseState, RuntimeMemories, RuntimeTestimonies)
                : null;

            try
            {
                InterrogationSessionState session = GetOrCreateSession(npcId);
                NPCState npcState = CaseState.GetOrCreateNPCState(profile);
                PromoteEligibleEvidenceStages(npcState, session);

                // Step 1: Call 1 Intent Analyzer
                var preContext = new RuleContext(CaseState, npcState, session, isNodeLocked: isNodeLocked, lockedCoverLine: lockedCoverLine, verifiedLeadFact: verifiedLeadFact);
                var intentRequest = new IntentRequest
                {
                    caseId = CaseState.CaseId,
                    npcId = npcId,
                    playerMessage = playerMessage ?? string.Empty,
                    availableKeywords = CollectKnownKeywords(profile),
                    activeEvidenceId = activeEvidenceId,
                    availableDeals = isNodeLocked ? new List<IntentDealHint>() : BuildDealHints(profile, preContext),
                    recentTurns = new List<SessionTurnSummary>(session.RecentTurns)
                };

                IntentResult intentResult = await _intentAnalyzer.AnalyzeAsync(intentRequest, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                // Normalize explicit UI evidence presentation and price input
                string resolvedEvidenceId = ResolvePresentedEvidenceId(profile, activeEvidenceId, playerMessage, intentResult);
                EvidenceSO presentedEvidence = null;
                bool isNewlyPresentedEvidence = false;
                if (!string.IsNullOrWhiteSpace(resolvedEvidenceId))
                {
                    presentedEvidence = _repository.GetEvidence(resolvedEvidenceId);
                    if (presentedEvidence != null && CaseState.HasEvidence(resolvedEvidenceId))
                    {
                        isNewlyPresentedEvidence = !CaseState.IsEvidencePresentedTo(resolvedEvidenceId, npcId);
                        if (isNewlyPresentedEvidence)
                        {
                            CaseState.PresentEvidenceToNPC(resolvedEvidenceId, npcId);
                        }

                        if (isNewlyPresentedEvidence &&
                            (intentResult.intent == InterrogationIntent.AskInformation ||
                             intentResult.intent == InterrogationIntent.Unknown))
                        {
                            intentResult.intent = InterrogationIntent.PresentRelevantEvidence;
                        }
                    }
                }

                int? effectiveProposedPrice = proposedDealPrice ?? intentResult.proposedPrice;

                // Step 2: Psychology disabled in live flow (evidence & deals govern progression directly)
                float appliedFearDelta = 0f;
                float appliedTrustDelta = 0f;

                // Step 3: Deterministic Negotiation (disabled while MajorCase node is Locked)
                var ruleContext = new RuleContext(CaseState, npcState, session, isNodeLocked: isNodeLocked, lockedCoverLine: lockedCoverLine, verifiedLeadFact: verifiedLeadFact);
                NegotiationTurnResult negotiationResult = isNodeLocked
                    ? null
                    : EvaluateNegotiation(
                        profile,
                        npcState,
                        ruleContext,
                        intentResult,
                        playerMessage,
                        effectiveProposedPrice);

                // Step 4: Hybrid RAG + DisclosureEngine
                string[] enrichedHints = BuildRagKeywordHints(
                    intentResult.matchedKeywords,
                    presentedEvidence,
                    negotiationResult?.Deal);

                var ragQuery = new RetrievalQuery
                {
                    caseId = CaseState.CaseId,
                    saveGameId = CaseState.SaveGameId,
                    npcId = npcId,
                    queryText = BuildRagQueryText(playerMessage, presentedEvidence, negotiationResult?.Deal),
                    keywordHints = enrichedHints,
                    includeMemories = true
                };

                IReadOnlyList<RetrievalCandidate> candidates = await _ragService.RetrieveAsync(ragQuery, cancellationToken);
                AuthorizedContext authorizedContext = _disclosureEngine.Authorize(candidates, ruleContext);

                // Step 5: Utility StrategyDirector + Strictly Filtered ActorContext
                DirectorDecision decision = _strategyDirector.Decide(
                    profile,
                    npcState,
                    intentResult,
                    authorizedContext,
                    negotiationResult?.Directive,
                    _aiSettings?.defaultBehavior);

                ActorContext actorContext = _contextBuilder.Build(
                    profile,
                    npcState,
                    authorizedContext,
                    decision,
                    session,
                    playerMessage);

                // Step 6: Call 2 NPC Actor + Deterministic ResponseGuard
                ActorResponse rawResponse = await _actorService.GenerateReplyAsync(actorContext, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                ActorResponse cleanResponse = _responseGuard.ValidateAndSanitize(
                    rawResponse,
                    actorContext,
                    decision,
                    _repository,
                    CaseState);

                // Step 7: Atomic Commit (only reached after Call 1 + Call 2 succeed)
                int nextTurnId = session.TurnNumber + 1;
                session.TurnNumber = nextTurnId;
                npcState.InteractionCount++;
                npcState.PreviousDialogueStrategy = decision.selectedStrategy;
                npcState.CurrentBehaviorState = decision.selectedStrategy.ToString();

                CommitDisclosedClaims(authorizedContext, npcState);
                PromoteEligibleEvidenceStages(npcState, session);
                ProgressionUpdateResult progressionResult = runLegacyProgression
                    ? _progressionEvaluator.Evaluate(_caseDefinition, CaseState, npcState)
                    : null;

                session.RecentTurns.Add(new SessionTurnSummary
                {
                    TurnId = nextTurnId,
                    PlayerMessage = playerMessage ?? string.Empty,
                    NPCReply = cleanResponse.npcReply,
                    StrategyUsed = decision.selectedStrategy
                });
                if (session.RecentTurns.Count > 10)
                {
                    session.RecentTurns.RemoveAt(0);
                }

                MemoryRecord memory = BuildMemoryRecord(npcId, nextTurnId, playerMessage, cleanResponse, authorizedContext, activeEvidenceId, negotiationResult);
                RuntimeMemories.Add(memory);
                await TryIndexDynamicMemoryAsync(memory, cancellationToken);

                List<TestimonyRecord> testimonies = BuildTestimonyRecords(npcId, nextTurnId, cleanResponse, authorizedContext, decision);
                RuntimeTestimonies.AddRange(testimonies);

                return new InterrogationTurnResult
                {
                    NPCId = npcId,
                    TurnId = nextTurnId,
                    Intent = intentResult,
                    Decision = decision,
                    AuthorizedContext = authorizedContext,
                    ActorContext = actorContext,
                    Response = cleanResponse,
                    AppliedFearDelta = appliedFearDelta,
                    AppliedTrustDelta = appliedTrustDelta,
                    NegotiationResult = negotiationResult,
                    ProgressionResult = progressionResult,
                    RecordedMemory = memory,
                    RecordedTestimonies = testimonies
                };
            }
            catch (Exception)
            {
                if (!string.IsNullOrEmpty(preTurnSnapshot) &&
                    _busyNpcIds.Count == 1 &&
                    _snapshotSerializer.TryDeserializeFromJson(
                        preTurnSnapshot,
                        out CaseState restoredCase,
                        out _,
                        out _))
                {
                    CaseState = restoredCase;
                }
                throw;
            }
            finally
            {
                _busyNpcIds.Remove(lockKey);
            }
        }

        public void LoadState(
            CaseState loadedState,
            IReadOnlyList<MemoryRecord> loadedMemories = null,
            IReadOnlyList<TestimonyRecord> loadedTestimonies = null)
        {
            CaseState = loadedState ?? throw new ArgumentNullException(nameof(loadedState));
            Sessions.Clear();
            RuntimeMemories.Clear();
            RuntimeTestimonies.Clear();

            if (loadedMemories != null)
            {
                RuntimeMemories.AddRange(loadedMemories);
            }
            if (loadedTestimonies != null)
            {
                RuntimeTestimonies.AddRange(loadedTestimonies);
            }

            if (_memoryVectorStore != null)
            {
                _memoryVectorStore.ClearDynamicMemories(CaseState.SaveGameId);
            }
        }

        private NegotiationTurnResult EvaluateNegotiation(
            NPCProfileSO profile,
            NPCState npcState,
            RuleContext ruleContext,
            IntentResult intentResult,
            string playerMessage,
            int? proposedPrice)
        {
            if (intentResult.intent == InterrogationIntent.BreakPromise)
            {
                DealSO deal = _negotiationEngine.FindPlayerTargetDeal(
                    profile,
                    CaseState,
                    intentResult.targetDealId,
                    intentResult.matchedKeywords,
                    playerMessage);
                if (deal != null)
                {
                    _negotiationEngine.ApplyBrokenPromise(deal, CaseState, npcState);
                    CaseState.DealStates.TryGetValue(deal.Id, out DealState ds);
                    return new NegotiationTurnResult
                    {
                        Deal = deal,
                        StatusChanged = true,
                        Directive = new ActorDealDirective
                        {
                            dealId = deal.Id,
                            currentStatus = ds != null ? ds.Status : DealStatus.BrokenPromise,
                            directiveType = "broken_promise",
                            offerSummary = deal.offerDescription
                        }
                    };
                }
            }

            bool hasAnyProposedMoneyDeal = false;
            if (profile?.availableDeals != null)
            {
                for (int i = 0; i < profile.availableDeals.Count; i++)
                {
                    DealSO d = profile.availableDeals[i];
                    if (d != null && d.benefitType == DealBenefitType.Money &&
                        CaseState.DealStates.TryGetValue(d.Id, out DealState st) &&
                        (st.Status == DealStatus.Proposed || st.Status == DealStatus.Negotiating))
                    {
                        hasAnyProposedMoneyDeal = true;
                        break;
                    }
                }
            }

            bool isPlayerDealIntent =
                intentResult.intent == InterrogationIntent.OfferRelevantBenefit ||
                intentResult.intent == InterrogationIntent.FulfillPromise ||
                proposedPrice.HasValue ||
                NegotiationEngine.HasExplicitMoneyEngagement(playerMessage, allowAgreementKeywords: hasAnyProposedMoneyDeal);

            if (isPlayerDealIntent)
            {
                DealSO deal = _negotiationEngine.FindPlayerTargetDeal(
                    profile,
                    CaseState,
                    intentResult.targetDealId,
                    intentResult.matchedKeywords,
                    playerMessage,
                    ruleContext,
                    intentResult.intent,
                    proposedPrice);
                if (deal != null)
                {
                    bool allowPlayerEngagement = true;
                    if (deal.benefitType == DealBenefitType.Money)
                    {
                        bool dealAlreadyProposed = CaseState.DealStates.TryGetValue(deal.Id, out DealState existingState) &&
                                                   (existingState.Status == DealStatus.Proposed ||
                                                    existingState.Status == DealStatus.Negotiating);
                        bool hasExplicitMoneyCue = proposedPrice.HasValue ||
                                                   NegotiationEngine.HasExplicitMoneyEngagement(playerMessage, allowAgreementKeywords: dealAlreadyProposed);
                        bool isConfirmIntent = intentResult.intent == InterrogationIntent.OfferRelevantBenefit ||
                                               intentResult.intent == InterrogationIntent.FulfillPromise;
                        allowPlayerEngagement = hasExplicitMoneyCue || (dealAlreadyProposed && isConfirmIntent);
                    }

                    if (allowPlayerEngagement)
                    {
                        return _negotiationEngine.ProcessDealAction(
                            deal,
                            CaseState,
                            npcState,
                            ruleContext,
                            proposedPrice,
                            deferMoneyConfirmation: true);
                    }
                }
            }

            DealSO npcOffer = _negotiationEngine.FindNpcInitiatedOffer(
                profile,
                CaseState,
                ruleContext,
                intentResult.matchedKeywords,
                playerMessage);
            if (npcOffer != null)
            {
                ActorDealDirective directive = _negotiationEngine.ProposeDeal(npcOffer, CaseState, npcState);
                if (directive != null)
                {
                    return new NegotiationTurnResult
                    {
                        Deal = npcOffer,
                        StatusChanged = true,
                        Directive = directive
                    };
                }
            }

            return null;
        }

        /// <summary>
        /// Confirms and pays for a pending Money deal after the player clicks Accept on the UI popup,
        /// then runs Call 2 (NPC Actor) so the NPC immediately discloses the paid information.
        /// </summary>
        public async Task<InterrogationTurnResult> AcceptPendingDealAsync(
            string npcId,
            string dealId,
            CancellationToken cancellationToken = default,
            bool runLegacyProgression = true,
            string verifiedLeadFact = null)
        {
            if (IsNpcBusy(npcId))
            {
                throw new InvalidOperationException($"Another interrogation turn is already in progress for '{npcId}'.");
            }

            NPCProfileSO profile = _repository.GetNPC(npcId);
            if (profile == null)
            {
                throw new ArgumentException($"Unknown NPC '{npcId}' in case '{_caseDefinition.Id}'.", nameof(npcId));
            }

            DealSO deal = FindDealOnProfile(profile, dealId) ?? _repository.GetDeal(dealId);
            if (deal == null)
            {
                throw new ArgumentException($"Unknown deal '{dealId}'.", nameof(dealId));
            }

            string lockKey = npcId.Trim();
            _busyNpcIds.Add(lockKey);
            string preTurnSnapshot = _busyNpcIds.Count == 1
                ? _snapshotSerializer.SerializeToJson(CaseState, RuntimeMemories, RuntimeTestimonies)
                : null;

            try
            {
                InterrogationSessionState session = GetOrCreateSession(npcId);
                NPCState npcState = CaseState.GetOrCreateNPCState(profile);
                PromoteEligibleEvidenceStages(npcState, session);

                var ruleContext = new RuleContext(CaseState, npcState, session, verifiedLeadFact: verifiedLeadFact);
                float prevTrust = npcState.Trust;
                NegotiationTurnResult negotiationResult = _negotiationEngine.ConfirmAndFulfillMoneyDeal(
                    deal,
                    CaseState,
                    npcState,
                    ruleContext);
                float appliedTrustDelta = npcState.Trust - prevTrust;

                string dealConfirmPrompt = $"Tôi đồng ý trả {deal.initialPrice}$ theo thỏa thuận ({deal.DisplayName}). Hãy nói cho tôi biết thông tin.";
                if (CaseState.DealStates.TryGetValue(deal.Id, out DealState ds) && ds.AgreedPrice > 0)
                {
                    dealConfirmPrompt = $"Tôi đồng ý trả {ds.AgreedPrice}$ theo thỏa thuận ({deal.DisplayName}). Hãy nói cho tôi biết thông tin.";
                }

                string[] hints = BuildRagKeywordHints(null, null, deal);
                var ragQuery = new RetrievalQuery
                {
                    caseId = CaseState.CaseId,
                    saveGameId = CaseState.SaveGameId,
                    npcId = npcId,
                    queryText = BuildRagQueryText(dealConfirmPrompt, null, deal),
                    keywordHints = hints,
                    includeMemories = true
                };

                IReadOnlyList<RetrievalCandidate> candidates = await _ragService.RetrieveAsync(ragQuery, cancellationToken);
                AuthorizedContext authorizedContext = _disclosureEngine.Authorize(candidates, ruleContext);

                var intentResult = new IntentResult
                {
                    intent = InterrogationIntent.FulfillPromise,
                    targetDealId = deal.Id,
                    matchedKeywords = hints,
                    confidence = 1f
                };

                DirectorDecision decision = _strategyDirector.Decide(
                    profile,
                    npcState,
                    intentResult,
                    authorizedContext,
                    negotiationResult?.Directive,
                    _aiSettings?.defaultBehavior);

                ActorContext actorContext = _contextBuilder.Build(
                    profile,
                    npcState,
                    authorizedContext,
                    decision,
                    session,
                    dealConfirmPrompt);

                ActorResponse rawResponse = await _actorService.GenerateReplyAsync(actorContext, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                ActorResponse cleanResponse = _responseGuard.ValidateAndSanitize(
                    rawResponse,
                    actorContext,
                    decision,
                    _repository,
                    CaseState);

                int nextTurnId = session.TurnNumber + 1;
                session.TurnNumber = nextTurnId;
                npcState.InteractionCount++;
                npcState.PreviousDialogueStrategy = decision.selectedStrategy;
                npcState.CurrentBehaviorState = decision.selectedStrategy.ToString();

                CommitDisclosedClaims(authorizedContext, npcState);
                PromoteEligibleEvidenceStages(npcState, session);
                ProgressionUpdateResult progressionResult = runLegacyProgression
                    ? _progressionEvaluator.Evaluate(_caseDefinition, CaseState, npcState)
                    : null;

                session.RecentTurns.Add(new SessionTurnSummary
                {
                    TurnId = nextTurnId,
                    PlayerMessage = dealConfirmPrompt,
                    NPCReply = cleanResponse.npcReply,
                    StrategyUsed = decision.selectedStrategy
                });
                if (session.RecentTurns.Count > 10)
                {
                    session.RecentTurns.RemoveAt(0);
                }

                MemoryRecord memory = BuildMemoryRecord(npcId, nextTurnId, dealConfirmPrompt, cleanResponse, authorizedContext, null, negotiationResult);
                RuntimeMemories.Add(memory);
                await TryIndexDynamicMemoryAsync(memory, cancellationToken);

                List<TestimonyRecord> testimonies = BuildTestimonyRecords(npcId, nextTurnId, cleanResponse, authorizedContext, decision);
                RuntimeTestimonies.AddRange(testimonies);

                return new InterrogationTurnResult
                {
                    NPCId = npcId,
                    TurnId = nextTurnId,
                    Intent = intentResult,
                    Decision = decision,
                    AuthorizedContext = authorizedContext,
                    ActorContext = actorContext,
                    Response = cleanResponse,
                    AppliedFearDelta = 0f,
                    AppliedTrustDelta = appliedTrustDelta,
                    NegotiationResult = negotiationResult,
                    ProgressionResult = progressionResult,
                    RecordedMemory = memory,
                    RecordedTestimonies = testimonies
                };
            }
            catch (Exception)
            {
                if (!string.IsNullOrEmpty(preTurnSnapshot) &&
                    _busyNpcIds.Count == 1 &&
                    _snapshotSerializer.TryDeserializeFromJson(
                        preTurnSnapshot,
                        out CaseState restoredCase,
                        out _,
                        out _))
                {
                    CaseState = restoredCase;
                }
                throw;
            }
            finally
            {
                _busyNpcIds.Remove(lockKey);
            }
        }

        private List<IntentDealHint> BuildDealHints(NPCProfileSO profile, RuleContext context)
        {
            var list = new List<IntentDealHint>();
            if (profile?.availableDeals == null) return list;

            for (int i = 0; i < profile.availableDeals.Count; i++)
            {
                DealSO deal = profile.availableDeals[i];
                if (deal == null) continue;
                DealStatus status = CaseState.DealStates.TryGetValue(deal.Id, out DealState ds) ? ds.Status : DealStatus.Available;
                if (status == DealStatus.Rewarded && !deal.repeatable) continue;

                list.Add(new IntentDealHint
                {
                    dealId = deal.Id,
                    benefitType = deal.benefitType,
                    title = deal.DisplayName,
                    description = deal.offerDescription ?? string.Empty,
                    price = ds != null && ds.AgreedPrice > 0 ? ds.AgreedPrice : deal.initialPrice,
                    status = status,
                    requirementsMet = ConditionEvaluator.Evaluate(deal.triggerConditions, context)
                });
            }
            return list;
        }

        private void PromoteEligibleEvidenceStages(NPCState npcState, InterrogationSessionState session)
        {
            if (_caseDefinition?.evidence == null || CaseState == null) return;
            var ctx = new RuleContext(CaseState, npcState, session);

            for (int i = 0; i < _caseDefinition.evidence.Count; i++)
            {
                EvidenceSO ev = _caseDefinition.evidence[i];
                if (ev == null || ev.analysisStages == null || !CaseState.HasEvidence(ev.Id)) continue;

                for (int s = 0; s < ev.analysisStages.Count; s++)
                {
                    EvidenceAnalysisStage stage = ev.analysisStages[s];
                    if (stage == null || string.IsNullOrWhiteSpace(stage.stageId)) continue;
                    if (CaseState.IsEvidenceAnalyzed(ev.Id, stage.stageId)) continue;

                    if (stage.analysisConditions != null &&
                        stage.analysisConditions.HasConditions &&
                        ConditionEvaluator.Evaluate(stage.analysisConditions, ctx))
                    {
                        CaseState.MarkEvidenceAnalyzed(ev.Id, stage.stageId);
                    }
                }
            }
        }

        private string ResolvePresentedEvidenceId(
            NPCProfileSO profile,
            string explicitEvidenceId,
            string playerMessage,
            IntentResult intentResult)
        {
            if (!string.IsNullOrWhiteSpace(explicitEvidenceId))
            {
                return explicitEvidenceId.Trim();
            }

            if (profile == null || _caseDefinition?.evidence == null) return null;

            string foldedMsg = VietnameseKeywordMatcher.Fold(playerMessage);
            if (string.IsNullOrWhiteSpace(foldedMsg)) return null;

            for (int i = 0; i < _caseDefinition.evidence.Count; i++)
            {
                EvidenceSO ev = _caseDefinition.evidence[i];
                if (ev == null || !CaseState.HasEvidence(ev.Id)) continue;
                if (CaseState.IsEvidencePresentedTo(ev.Id, profile.Id)) continue;

                bool mentioned = (" " + foldedMsg + " ").Contains(" " + VietnameseKeywordMatcher.Fold(ev.Id) + " ") ||
                                 (!string.IsNullOrWhiteSpace(ev.evidenceTitle) &&
                                  (" " + foldedMsg + " ").Contains(" " + VietnameseKeywordMatcher.Fold(ev.evidenceTitle) + " "));

                if (!mentioned && ev.keywords != null)
                {
                    for (int k = 0; k < ev.keywords.Count; k++)
                    {
                        string kw = VietnameseKeywordMatcher.Fold(ev.keywords[k]);
                        if (!string.IsNullOrWhiteSpace(kw) && (" " + foldedMsg + " ").Contains(" " + kw + " "))
                        {
                            mentioned = true;
                            break;
                        }
                    }
                }

                if (mentioned)
                {
                    return ev.Id;
                }
            }

            return null;
        }

        private static string[] BuildRagKeywordHints(string[] baseHints, EvidenceSO presentedEvidence, DealSO deal)
        {
            var list = new List<string>();
            void AddUnique(string s)
            {
                if (!string.IsNullOrWhiteSpace(s) && !list.Contains(s.Trim()))
                    list.Add(s.Trim());
            }

            if (baseHints != null)
            {
                for (int i = 0; i < baseHints.Length; i++) AddUnique(baseHints[i]);
            }

            if (presentedEvidence != null)
            {
                if (presentedEvidence.keywords != null)
                {
                    for (int i = 0; i < presentedEvidence.keywords.Count; i++) AddUnique(presentedEvidence.keywords[i]);
                }
                if (presentedEvidence.relatedFacts != null)
                {
                    for (int i = 0; i < presentedEvidence.relatedFacts.Count; i++)
                    {
                        CaseFactSO f = presentedEvidence.relatedFacts[i];
                        if (f?.keywords != null)
                        {
                            for (int k = 0; k < f.keywords.Count; k++) AddUnique(f.keywords[k]);
                        }
                    }
                }
            }

            if (deal?.authorizedFacts != null)
            {
                for (int i = 0; i < deal.authorizedFacts.Count; i++)
                {
                    CaseFactSO f = deal.authorizedFacts[i];
                    if (f?.keywords != null)
                    {
                        for (int k = 0; k < f.keywords.Count; k++) AddUnique(f.keywords[k]);
                    }
                }
            }

            return list.ToArray();
        }

        private static string BuildRagQueryText(string playerMessage, EvidenceSO presentedEvidence, DealSO deal)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(playerMessage)) parts.Add(playerMessage.Trim());

            if (presentedEvidence?.relatedFacts != null)
            {
                for (int i = 0; i < presentedEvidence.relatedFacts.Count; i++)
                {
                    CaseFactSO f = presentedEvidence.relatedFacts[i];
                    if (f != null && !string.IsNullOrWhiteSpace(f.factTitle)) parts.Add(f.factTitle);
                }
            }

            if (deal?.authorizedFacts != null)
            {
                for (int i = 0; i < deal.authorizedFacts.Count; i++)
                {
                    CaseFactSO f = deal.authorizedFacts[i];
                    if (f != null && !string.IsNullOrWhiteSpace(f.factTitle)) parts.Add(f.factTitle);
                }
            }

            return string.Join(" ", parts);
        }

        private static DealSO FindDealOnProfile(NPCProfileSO profile, string dealId)
        {
            if (profile?.availableDeals == null || string.IsNullOrWhiteSpace(dealId)) return null;
            for (int i = 0; i < profile.availableDeals.Count; i++)
            {
                DealSO d = profile.availableDeals[i];
                if (d != null && string.Equals(d.Id, dealId.Trim(), StringComparison.Ordinal))
                    return d;
            }
            return null;
        }

        private void CommitDisclosedClaims(AuthorizedContext authorizedContext, NPCState npcState)
        {
            if (authorizedContext?.allowedClaims == null) return;

            for (int i = 0; i < authorizedContext.allowedClaims.Count; i++)
            {
                AllowedClaim claim = authorizedContext.allowedClaims[i];
                if (claim == null || string.IsNullOrWhiteSpace(claim.factId)) continue;
                if (claim.disclosureLevel == DisclosureLevel.None) continue;

                npcState.RecordDisclosedFact(claim.factId, claim.disclosureLevel);
                CaseState.PlayerKnowledge.DiscoverFact(claim.factId, claim.disclosureLevel);
            }
        }

        private MemoryRecord BuildMemoryRecord(
            string npcId,
            int turnId,
            string playerMessage,
            ActorResponse response,
            AuthorizedContext authorizedContext,
            string activeEvidenceId,
            NegotiationTurnResult negotiationResult)
        {
            var record = new MemoryRecord
            {
                MemoryId = $"MEM_{CaseState.SaveGameId}_{npcId}_{turnId}",
                SaveGameId = CaseState.SaveGameId,
                CaseId = CaseState.CaseId,
                NPCId = npcId,
                TurnId = turnId,
                MemoryType = MemoryType.ConversationTurn,
                Content = $"Detective: \"{playerMessage}\" | {npcId}: \"{response.npcReply}\"",
                Importance = authorizedContext?.allowedClaims != null && authorizedContext.allowedClaims.Count > 0 ? 0.8f : 0.4f,
                TruthStatus = TruthStatus.Canonical,
                Provenance = response.usedFallback ? "FallbackGuard" : "NPCActorService"
            };

            if (!string.IsNullOrWhiteSpace(activeEvidenceId))
            {
                record.RelatedEvidenceIds.Add(activeEvidenceId);
            }
            if (negotiationResult?.Deal != null)
            {
                record.RelatedDealIds.Add(negotiationResult.Deal.Id);
            }
            if (authorizedContext?.allowedClaims != null)
            {
                for (int i = 0; i < authorizedContext.allowedClaims.Count; i++)
                {
                    string fid = authorizedContext.allowedClaims[i]?.factId;
                    if (!string.IsNullOrWhiteSpace(fid) && !record.RelatedFactIds.Contains(fid))
                    {
                        record.RelatedFactIds.Add(fid);
                    }
                }
            }

            return record;
        }

        private static List<TestimonyRecord> BuildTestimonyRecords(
            string npcId,
            int turnId,
            ActorResponse response,
            AuthorizedContext authorizedContext,
            DirectorDecision decision)
        {
            var list = new List<TestimonyRecord>();
            if (response == null || string.IsNullOrWhiteSpace(response.npcReply)) return list;

            var relatedFacts = new List<string>();
            if (authorizedContext?.allowedClaims != null)
            {
                for (int i = 0; i < authorizedContext.allowedClaims.Count; i++)
                {
                    string fid = authorizedContext.allowedClaims[i]?.factId;
                    if (!string.IsNullOrWhiteSpace(fid) && !relatedFacts.Contains(fid))
                    {
                        relatedFacts.Add(fid);
                    }
                }
            }

            if (relatedFacts.Count > 0 || !string.IsNullOrWhiteSpace(decision?.authorizedCoverStory))
            {
                list.Add(new TestimonyRecord
                {
                    TestimonyId = $"TEST_{npcId}_{turnId}",
                    NPCId = npcId,
                    TurnId = turnId,
                    ClaimText = response.npcReply,
                    RelatedFactIds = relatedFacts,
                    InternalTruthStatus = !string.IsNullOrWhiteSpace(decision?.authorizedCoverStory) && relatedFacts.Count == 0
                        ? TruthStatus.CoverStory
                        : TruthStatus.Canonical,
                    PlayerVerificationStatus = VerificationStatus.Unverified
                });
            }

            return list;
        }

        private async Task TryIndexDynamicMemoryAsync(MemoryRecord memory, CancellationToken cancellationToken)
        {
            if (_memoryVectorStore == null || memory == null) return;

            try
            {
                float[] vector = null;
                if (_embeddingProvider != null && !string.IsNullOrWhiteSpace(memory.Content))
                {
                    float[] raw = await _embeddingProvider.EmbedAsync(memory.Content, cancellationToken);
                    if (raw != null && raw.Length > 0)
                    {
                        vector = VectorMath.NormalizeL2(raw);
                    }
                }

                _memoryVectorStore.UpsertMemory(memory, vector);
            }
            catch (Exception)
            {
                // Upsert keyword-only document even if embedding server is temporarily offline
                _memoryVectorStore.UpsertMemory(memory, null);
            }
        }

        private static string[] CollectKnownKeywords(NPCProfileSO profile)
        {
            var keywords = new List<string>();
            if (profile?.knowledge == null) return Array.Empty<string>();

            for (int i = 0; i < profile.knowledge.Count; i++)
            {
                CaseFactSO fact = profile.knowledge[i]?.fact;
                if (fact?.keywords == null) continue;
                for (int k = 0; k < fact.keywords.Count; k++)
                {
                    string kw = fact.keywords[k];
                    if (!string.IsNullOrWhiteSpace(kw) && !keywords.Contains(kw))
                    {
                        keywords.Add(kw);
                    }
                }
            }

            return keywords.ToArray();
        }
    }
}
