using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace PoliceSimulation.Interrogation
{
    public class TurnCoordinator
    {
        private readonly IConversationStateStore _store;
        private readonly IInterrogationRules _rules;
        private readonly ILlmClient _llm;
        private readonly StructuredLogger _logger;
        private readonly bool _skipAuthoredLlmSelector;
        private readonly SemaphoreSlim _inferenceGate = new SemaphoreSlim(1, 1);

        public event Action<TurnStage, string> StageChanged;

        public TurnCoordinator(
            IConversationStateStore store,
            IInterrogationRules rules,
            ILlmClient llm,
            StructuredLogger logger = null,
            bool skipAuthoredLlmSelector = false)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _llm = llm;
            _logger = logger ?? new StructuredLogger();
            _skipAuthoredLlmSelector = skipAuthoredLlmSelector;
        }

        public async Task<TurnResult> ExecuteTurnAsync(
            TurnRequest request,
            int sessionGeneration,
            Func<bool> isSessionValid,
            CancellationToken ct)
        {
            var swTotal = Stopwatch.StartNew();
            var trace = new TurnTrace
            {
                timestampUtc = DateTime.UtcNow.ToString("O"),
                sessionId = request.session.sessionId,
                turnId = request.turnId,
                caseInstanceId = request.session.caseInstanceId,
                npcPersistentId = request.session.npcPersistentId,
                playerPersistentId = request.session.playerPersistentId,
                modelId = _llm != null ? _llm.ModelId : "none"
            };

            // 1. Dedupe check before running anything
            if (_store.TryGetCommittedTurn(request.turnId, out var existing))
                return existing;

            // 2. Validate input length
            string normalized = NormalizeInput(request.inputText);
            int maxChars = _store.Tuning != null ? _store.Tuning.maxInputChars : 800;
            if (request.commandType == TurnCommandType.Chat && normalized.Length > maxChars)
            {
                return new TurnResult
                {
                    turnId = request.turnId,
                    isError = true,
                    errorMessage = $"Nội dung vượt quá giới hạn {maxChars} ký tự."
                };
            }

            if (isSessionValid != null && !isSessionValid())
            {
                trace.cancelled = true;
                _logger.Record(trace);
                return new TurnResult { turnId = request.turnId, isError = true, errorMessage = "Phiên thẩm vấn đã đóng." };
            }

            StageChanged?.Invoke(TurnStage.Queued, request.turnId);

            bool acquired = false;
            try
            {
                await _inferenceGate.WaitAsync(ct);
                acquired = true;

                if (ct.IsCancellationRequested || (isSessionValid != null && !isSessionValid()))
                {
                    trace.cancelled = true;
                    return CancelledResult(request.turnId);
                }

                // 3. Read snapshot
                var snapshot = _store.ReadSnapshot(request.session, sessionGeneration, request.gameTime);
                int defaultTrust = snapshot.npcProfile != null ? snapshot.npcProfile.initialTrust : 40;
                trace.fearBefore = snapshot.npcStateClone.fear;
                trace.trustBefore = snapshot.npcStateClone.GetTrust(request.session.playerPersistentId, defaultTrust);
                trace.angerBefore = snapshot.npcStateClone.anger;

                // 4. Stage 1: Intent Analyzer (for Chat)
                StageChanged?.Invoke(TurnStage.Analyzing, request.turnId);
                var analyzerCtx = ContextBuilder.BuildAnalyzerContext(snapshot, normalized);
                IntentAnalysisResult rawIntent = null;
                bool analyzerFailed = false;
                var swAnalyzer = Stopwatch.StartNew();

                if (request.commandType == TurnCommandType.Chat)
                {
                    if (_llm == null)
                    {
                        analyzerFailed = true;
                    }
                    else
                    {
                        var intentResp = await _llm.AnalyzeIntentAsync(analyzerCtx, ct);
                        if (!intentResp.success && intentResp.isTransientError && !ct.IsCancellationRequested)
                        {
                            intentResp = await _llm.AnalyzeIntentAsync(analyzerCtx, ct);
                        }

                        if (intentResp.success && intentResp.result != null)
                        {
                            rawIntent = intentResp.result;
                        }
                        else
                        {
                            analyzerFailed = true;
                            trace.error = intentResp.errorMessage;
                        }
                    }
                }
                swAnalyzer.Stop();
                trace.analyzerMs = swAnalyzer.ElapsedMilliseconds;
                trace.rawIntent = rawIntent != null ? rawIntent.primaryIntent.ToString() : "none";

                if (ct.IsCancellationRequested || (isSessionValid != null && !isSessionValid()))
                {
                    trace.cancelled = true;
                    return CancelledResult(request.turnId);
                }

                // 5. Validate Intent & Evaluate Director Rules
                ValidatedPlayerAction validatedAction;
                if (analyzerFailed)
                {
                    validatedAction = new ValidatedPlayerAction
                    {
                        commandType = TurnCommandType.Chat,
                        intent = PlayerIntent.unknown,
                        needsClarification = true,
                        validationNote = "Analyzer failed or unavailable; using clarification fallback."
                    };
                }
                else
                {
                    validatedAction = ResponseValidator.ValidateIntentAnalysis(rawIntent, analyzerCtx, request);
                }

                trace.validatedIntent = validatedAction.intent.ToString();
                trace.validationNote = validatedAction.validationNote;

                StageChanged?.Invoke(TurnStage.Planned, request.turnId);
                var plan = _rules.Evaluate(snapshot, validatedAction, request.turnId);
                trace.strategy = plan.strategy;
                trace.outputPolicy = plan.outputPolicy;
                trace.selectedClaimId = plan.selectedClaimId;
                trace.repeatMultiplier = plan.stateDelta.repeatMultiplierUsed;

                // 6. Stage 2: Actor (Authored or Guided)
                StageChanged?.Invoke(TurnStage.Generating, request.turnId);
                var actorCtx = ContextBuilder.BuildActorContext(snapshot, plan, normalized);
                var swActor = Stopwatch.StartNew();

                string finalDialogue = null;
                NpcEmotion finalEmotion = NpcEmotion.guarded;
                NpcAnimation finalAnimation = NpcAnimation.none;
                string selectedVariantId = null;
                string fallbackReason = analyzerFailed ? "analyzer_fallback" : null;

                if (plan.outputPolicy == OutputPolicy.Authored && plan.selectedClaim != null && plan.selectedClaim.authoredVariants.Count > 0)
                {
                    if (_skipAuthoredLlmSelector || _llm == null || plan.selectedClaim.authoredVariants.Count == 1)
                    {
                        var v = plan.selectedClaim.authoredVariants[0];
                        finalDialogue = v.text;
                        finalEmotion = v.emotion;
                        finalAnimation = v.animation;
                        selectedVariantId = v.variantId;
                    }
                    else
                    {
                        var authResp = await _llm.SelectAuthoredAsync(actorCtx, ct);
                        if (authResp.success &&
                            ResponseValidator.TryValidateAuthoredSelection(authResp.variantId, plan, out var chosenVariant, out _))
                        {
                            finalDialogue = chosenVariant.text;
                            finalEmotion = chosenVariant.emotion;
                            finalAnimation = chosenVariant.animation;
                            selectedVariantId = chosenVariant.variantId;
                        }
                        else
                        {
                            var fb = FallbackLibrary.GetFallback(plan, snapshot.npcProfile);
                            finalDialogue = fb.dialogue;
                            finalEmotion = fb.emotion;
                            finalAnimation = fb.animation;
                            selectedVariantId = plan.selectedClaim.authoredVariants[0].variantId;
                            fallbackReason = authResp.errorMessage ?? "authored_selector_fallback";
                        }
                    }
                }
                else
                {
                    // Guided policy (or Authored without claim, e.g. Negotiate/Refuse)
                    if (plan.outputPolicy == OutputPolicy.Authored || _llm == null || analyzerFailed)
                    {
                        var fb = FallbackLibrary.GetFallback(plan, snapshot.npcProfile);
                        finalDialogue = fb.dialogue;
                        finalEmotion = fb.emotion;
                        finalAnimation = fb.animation;
                        fallbackReason = fallbackReason ?? (_llm == null ? "no_llm" : "authored_template");
                    }
                    else
                    {
                        var guidedResp = await _llm.GenerateGuidedAsync(actorCtx, ct);
                        if (!guidedResp.success && guidedResp.isTransientError && !ct.IsCancellationRequested)
                        {
                            guidedResp = await _llm.GenerateGuidedAsync(actorCtx, ct);
                        }

                        if (guidedResp.success &&
                            ResponseValidator.TryValidateGuidedOutput(guidedResp.dialogue, guidedResp.emotion, guidedResp.animation, actorCtx, out string valErr))
                        {
                            finalDialogue = guidedResp.dialogue.Trim();
                            finalEmotion = guidedResp.emotion;
                            finalAnimation = guidedResp.animation;
                        }
                        else
                        {
                            var fb = FallbackLibrary.GetFallback(plan, snapshot.npcProfile);
                            finalDialogue = fb.dialogue;
                            finalEmotion = fb.emotion;
                            finalAnimation = fb.animation;
                            fallbackReason = guidedResp.errorMessage ?? "guided_validation_fallback";
                        }
                    }
                }

                swActor.Stop();
                trace.actorMs = swActor.ElapsedMilliseconds;
                trace.selectedVariantId = selectedVariantId;
                trace.fallbackReason = fallbackReason;

                if (ct.IsCancellationRequested || (isSessionValid != null && !isSessionValid()))
                {
                    trace.cancelled = true;
                    return CancelledResult(request.turnId);
                }

                // 7. Build TurnResult
                StageChanged?.Invoke(TurnStage.Checked, request.turnId);
                var result = new TurnResult
                {
                    turnId = request.turnId,
                    decisionId = plan.decisionId,
                    finalDialogue = finalDialogue,
                    emotion = finalEmotion,
                    animation = finalAnimation,
                    validatedStateDelta = plan.stateDelta,
                    outputPolicy = plan.outputPolicy,
                    selectedVariantId = selectedVariantId,
                    fallbackReason = fallbackReason
                };

                if (plan.selectedClaim != null && plan.outputPolicy == OutputPolicy.Authored)
                {
                    result.authoredTestimonyEntries.Add(new TestimonyEntry
                    {
                        testimonyId = $"test_{request.turnId}_{plan.selectedClaim.claimId}",
                        npcPersistentId = request.session.npcPersistentId,
                        speakerPlayerContext = request.session.playerPersistentId,
                        claimId = plan.selectedClaim.claimId,
                        turnId = request.turnId,
                        deliveredText = finalDialogue,
                        createdAtGameTime = request.gameTime,
                        retractsTestimonyIds = new List<string>(plan.retractsTestimonyIds)
                    });
                }

                // 8. Commit once
                var commit = _store.TryCommit(request.session, snapshot.versions, request, plan, result);
                if (!commit.success)
                {
                    trace.versionConflict = commit.versionConflict;
                    trace.error = commit.failureReason;
                    return new TurnResult
                    {
                        turnId = request.turnId,
                        isError = true,
                        errorMessage = commit.failureReason ?? "State conflict while committing turn."
                    };
                }

                trace.committed = true;
                trace.fearAfter = Math.Clamp(trace.fearBefore + plan.stateDelta.fearDelta, 0, 100);
                trace.trustAfter = Math.Clamp(trace.trustBefore + plan.stateDelta.trustDelta, 0, 100);
                trace.angerAfter = Math.Clamp(trace.angerBefore + plan.stateDelta.angerDelta, 0, 100);

                StageChanged?.Invoke(TurnStage.Committed, request.turnId);
                return commit.committedResult;
            }
            catch (OperationCanceledException)
            {
                trace.cancelled = true;
                StageChanged?.Invoke(TurnStage.Cancelled, request.turnId);
                return CancelledResult(request.turnId);
            }
            catch (Exception ex)
            {
                trace.error = ex.Message;
                StageChanged?.Invoke(TurnStage.Failed, request.turnId);
                return new TurnResult
                {
                    turnId = request.turnId,
                    isError = true,
                    errorMessage = ex.Message
                };
            }
            finally
            {
                swTotal.Stop();
                trace.totalMs = swTotal.ElapsedMilliseconds;
                _logger.Record(trace);
                if (acquired) _inferenceGate.Release();
            }
        }

        private static TurnResult CancelledResult(string turnId) =>
            new TurnResult { turnId = turnId, isError = true, errorMessage = "Lượt đã bị hủy." };

        private static string NormalizeInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            return string.Join(" ", input.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
