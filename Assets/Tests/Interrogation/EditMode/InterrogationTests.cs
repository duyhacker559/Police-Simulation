using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace PoliceSimulation.Interrogation.Tests
{
    public class FakeLlmClient : ILlmClient
    {
        public string ModelId => "fake-qwen2.5-7b-instruct-1m";
        public Func<AnalyzerContext, CancellationToken, Task<LlmIntentResponse>> OnAnalyze;
        public Func<ActorContext, CancellationToken, Task<LlmGuidedResponse>> OnGuided;
        public Func<ActorContext, CancellationToken, Task<LlmAuthoredResponse>> OnAuthored;

        public Task<LlmHealthResult> CheckHealthAsync(CancellationToken ct) =>
            Task.FromResult(new LlmHealthResult { reachable = true, modelFound = true, message = "OK" });

        public Task<LlmIntentResponse> AnalyzeIntentAsync(AnalyzerContext ctx, CancellationToken ct) =>
            OnAnalyze != null
                ? OnAnalyze(ctx, ct)
                : Task.FromResult(new LlmIntentResponse
                {
                    success = true,
                    result = new IntentAnalysisResult { primaryIntent = PlayerIntent.ask_information, topicId = "camera_shutdown" }
                });

        public Task<LlmGuidedResponse> GenerateGuidedAsync(ActorContext ctx, CancellationToken ct) =>
            OnGuided != null
                ? OnGuided(ctx, ct)
                : Task.FromResult(new LlmGuidedResponse
                {
                    success = true,
                    dialogue = "Tôi không biết gì về chuyện đó.",
                    emotion = NpcEmotion.guarded,
                    animation = NpcAnimation.none
                });

        public Task<LlmAuthoredResponse> SelectAuthoredAsync(ActorContext ctx, CancellationToken ct) =>
            OnAuthored != null
                ? OnAuthored(ctx, ct)
                : Task.FromResult(new LlmAuthoredResponse
                {
                    success = true,
                    variantId = ctx.candidateVariants.Count > 0 ? ctx.candidateVariants[0].variantId : ""
                });
    }

    public class InterrogationTests
    {
        private CaseData _caseData;
        private TuningData _tuning;

        [SetUp]
        public void SetUp()
        {
            _caseData = WarehouseCaseFactory.CreateWarehouseCase();
            _tuning = new TuningData();
        }

        private InMemoryConversationStateStore CreateStore()
        {
            var store = new InMemoryConversationStateStore(_caseData, _tuning, "case_test_01");
            store.EnsureNpcState("minh_1", "npc_minh_01");
            store.GrantCapability("witness_protection");
            return store;
        }

        [Test]
        public void T01_UnmetPredicate_ClaimNotEligible()
        {
            var store = CreateStore();
            var snap = store.ReadSnapshot(new SessionKey { caseInstanceId = "case_test_01", npcPersistentId = "minh_1", playerPersistentId = "p1", sessionId = "s1" }, 1, 10f);
            var c003True = _caseData.claims.Find(c => c.claimId == "C003_TRUE");

            bool ok = ConditionEvaluator.IsClaimEligible(c003True, snap, 25, 45, 10, null, null, null, out _);
            Assert.IsFalse(ok);
        }

        [Test]
        public void T02_OneAndGroupMet_OrWorks()
        {
            var store = CreateStore();
            store.TryCollectEvidence("E001", "p1", "ev1", 1f);
            var snap = store.ReadSnapshot(new SessionKey { caseInstanceId = "case_test_01", npcPersistentId = "minh_1", playerPersistentId = "p1", sessionId = "s1" }, 1, 10f);
            var c003True = _caseData.claims.Find(c => c.claimId == "C003_TRUE");

            bool ok = ConditionEvaluator.IsClaimEligible(c003True, snap, 25, 75, 10, "E001", null, null, out _);
            Assert.IsTrue(ok);
        }

        [Test]
        public void T03_EmptyCondition_AuthoringError_NotUnlocked()
        {
            var store = CreateStore();
            var snap = store.ReadSnapshot(new SessionKey { caseInstanceId = "case_test_01", npcPersistentId = "minh_1", playerPersistentId = "p1", sessionId = "s1" }, 1, 10f);
            var badClaim = new ClaimData { claimId = "C_BAD", isPublic = false, anyOf = new List<ConditionGroupData>() };

            bool ok = ConditionEvaluator.IsClaimEligible(badClaim, snap, 50, 90, 0, null, null, null, out string err);
            Assert.IsFalse(ok);
            Assert.IsNotEmpty(err);
        }

        [Test]
        public void T04_AcceptedDealNotFulfilled_ClaimStillLocked()
        {
            var store = CreateStore();
            var snap = store.ReadSnapshot(new SessionKey { caseInstanceId = "case_test_01", npcPersistentId = "minh_1", playerPersistentId = "p1", sessionId = "s1" }, 1, 10f);
            var deal = new DealInstance { dealInstanceId = "d1", dealDefinitionId = "D_PROTECT_FAMILY", npcPersistentId = "minh_1", status = DealStatus.Accepted };
            var c003True = _caseData.claims.Find(c => c.claimId == "C003_TRUE");

            bool ok = ConditionEvaluator.IsClaimEligible(c003True, snap, 25, 65, 10, null, null, deal, out _);
            Assert.IsFalse(ok);
        }

        [Test]
        public void T05_FulfillmentEventReceivedTwice_RewardOnlyOnce()
        {
            var store = CreateStore();
            var ctrl = new InterrogationController(store, new FakeLlmClient());
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var proposeRes = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.ProposeDeal, "Bảo vệ gia đình", "D_PROTECT_FAMILY", 5f).Result;
            Assert.IsFalse(proposeRes.isError);

            var state = store.GetReadOnlyStateCopy();
            string dealId = state.dealInstances[0].dealInstanceId;

            Assert.IsTrue(store.TryFulfillDeal(dealId, "evt_fulfill_1", 10f, out _));
            int trustAfterFirst = store.GetReadOnlyStateCopy().npcs["minh_1"].GetTrust("p1", 45);

            Assert.IsFalse(store.TryFulfillDeal(dealId, "evt_fulfill_1", 11f, out _));
            int trustAfterSecond = store.GetReadOnlyStateCopy().npcs["minh_1"].GetTrust("p1", 45);
            Assert.AreEqual(trustAfterFirst, trustAfterSecond);
        }

        [Test]
        public void T06_RepeatedEmpathyDifferentWording_DampenedTrust()
        {
            var store = CreateStore();
            var fake = new FakeLlmClient
            {
                OnAnalyze = (ctx, ct) => Task.FromResult(new LlmIntentResponse
                {
                    success = true,
                    result = new IntentAnalysisResult { primaryIntent = PlayerIntent.empathy, topicId = "family_safety" }
                })
            };
            var ctrl = new InterrogationController(store, fake);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var r1 = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Tôi hiểu anh đang lo cho gia đình.", null, 1f).Result;
            var r2 = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Thật sự tôi rất thông cảm với hoàn cảnh của anh.", null, 2f).Result;
            var r3 = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Đừng lo, tôi chia sẻ với anh mà.", null, 3f).Result;

            Assert.Greater(r1.validatedStateDelta.trustDelta, r2.validatedStateDelta.trustDelta);
            Assert.AreEqual(0, r3.validatedStateDelta.trustDelta);
        }

        [Test]
        public void T07_T08_MentionEvidenceWithoutCollectingOrPresenting_NoOwnershipOrContradiction()
        {
            var store = CreateStore();
            var fake = new FakeLlmClient
            {
                OnAnalyze = (ctx, ct) => Task.FromResult(new LlmIntentResponse
                {
                    success = true,
                    result = new IntentAnalysisResult
                    {
                        primaryIntent = PlayerIntent.mention_evidence,
                        topicId = "camera_shutdown",
                        mentionedEvidenceIds = new List<string> { "E001" }
                    }
                })
            };
            var ctrl = new InterrogationController(store, fake);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var r1 = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Tôi có log camera đây!", null, 1f).Result;
            Assert.IsFalse(store.HasEvidence("E001"));
            Assert.AreEqual(0, store.GetReadOnlyStateCopy().evidencePresentations.Count);
            Assert.AreEqual(0, r1.authoredTestimonyEntries.Count);
        }

        [Test]
        public void T09_PresentE001AfterCoverStory_VerifiesContradictionAndUnlocksHintOnly()
        {
            var store = CreateStore();
            store.TryCollectEvidence("E001", "p1", "ev_e001", 1f);
            var fake = new FakeLlmClient();
            var ctrl = new InterrogationController(store, fake, null, skipAuthoredLlmSelector: true);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            // Turn 1: ask camera -> cover story C003_COVER
            var r1 = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Camera sao lại tắt?", null, 2f).Result;
            Assert.AreEqual("C003_COVER", r1.authoredTestimonyEntries[0].claimId);

            // Turn 2: present E001 -> contradiction + C003_HINT (not C003_TRUE)
            var r2 = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.PresentEvidence, "[Trình E001]", "E001", 3f).Result;
            Assert.IsTrue(store.GetReadOnlyStateCopy().npcs["minh_1"].verifiedContradictionClaimIds.Contains("C003_COVER"));
            Assert.AreEqual("C003_HINT", r2.authoredTestimonyEntries[0].claimId);
        }

        [Test]
        public void T10_NpcDoesNotKnowF010_AdmitsIgnorance()
        {
            var store = CreateStore();
            var fake = new FakeLlmClient
            {
                OnAnalyze = (ctx, ct) => Task.FromResult(new LlmIntentResponse
                {
                    success = true,
                    result = new IntentAnalysisResult { primaryIntent = PlayerIntent.ask_information, topicId = "final_destination" }
                })
            };
            var ctrl = new InterrogationController(store, fake);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var r = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Hàng chở đi đâu?", null, 1f).Result;
            Assert.AreEqual(0, r.authoredTestimonyEntries.Count);
            Assert.IsFalse(r.finalDialogue.Contains("bến đông"));
        }

        [Test]
        public void T11_TwoNpcsSameDefinition_IsolatedState()
        {
            var store = CreateStore();
            store.EnsureNpcState("minh_2", "npc_minh_01");
            var fake = new FakeLlmClient
            {
                OnAnalyze = (ctx, ct) => Task.FromResult(new LlmIntentResponse
                {
                    success = true,
                    result = new IntentAnalysisResult { primaryIntent = PlayerIntent.empathy, topicId = "family_safety" }
                })
            };
            var ctrl = new InterrogationController(store, fake);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);
            ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Tôi hiểu anh.", null, 1f).Wait();

            var st = store.GetReadOnlyStateCopy();
            Assert.Greater(st.npcs["minh_1"].GetTrust("p1", 45), st.npcs["minh_2"].GetTrust("p1", 45));
        }

        [Test]
        public void T12_TwoPlayersSameNpc_SessionLockAndScopedTrust()
        {
            var store = CreateStore();
            var ctrl = new InterrogationController(store, new FakeLlmClient());

            Assert.IsTrue(ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _));
            Assert.IsFalse(ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p2", out _, out string busy));
            Assert.IsNotEmpty(busy);
        }

        [Test]
        public void T13_T14_RetrySameTurnId_Deduplicated()
        {
            var store = CreateStore();
            var fake = new FakeLlmClient
            {
                OnAnalyze = (ctx, ct) => Task.FromResult(new LlmIntentResponse
                {
                    success = true,
                    result = new IntentAnalysisResult { primaryIntent = PlayerIntent.empathy, topicId = "family_safety" }
                })
            };
            var ctrl = new InterrogationController(store, fake);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var r1 = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Tôi hiểu.", null, 1f, "fixed_turn_1").Result;
            int trust1 = store.GetReadOnlyStateCopy().npcs["minh_1"].GetTrust("p1", 45);

            var r2 = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Tôi hiểu.", null, 1f, "fixed_turn_1").Result;
            int trust2 = store.GetReadOnlyStateCopy().npcs["minh_1"].GetTrust("p1", 45);

            Assert.AreEqual(trust1, trust2);
            Assert.AreEqual(r1.finalDialogue, r2.finalDialogue);
        }

        [Test]
        public void T15_SessionClosedDuringTurn_NoCommit()
        {
            var store = CreateStore();
            var fake = new FakeLlmClient
            {
                OnAnalyze = async (ctx, ct) =>
                {
                    await Task.Delay(100, ct);
                    return new LlmIntentResponse { success = true, result = new IntentAnalysisResult { primaryIntent = PlayerIntent.empathy } };
                }
            };
            var ctrl = new InterrogationController(store, fake);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var task = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Tôi hiểu.", null, 1f, "turn_cancel");
            ctrl.CloseSession("minh_1");
            var res = task.Result;

            Assert.IsTrue(res.isError);
            Assert.IsFalse(store.TryGetCommittedTurn("turn_cancel", out _));
        }

        [Test]
        public void T16_CaseVersionChangedDuringTurn_NoCommit()
        {
            var store = CreateStore();
            var fake = new FakeLlmClient
            {
                OnAnalyze = async (ctx, ct) =>
                {
                    await Task.Delay(30, ct);
                    store.TryCollectEvidence("E002", "p2", "ev_e002_concurrent", 2f);
                    return new LlmIntentResponse { success = true, result = new IntentAnalysisResult { primaryIntent = PlayerIntent.empathy } };
                }
            };
            var ctrl = new InterrogationController(store, fake);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var res = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Tôi hiểu.", null, 1f, "turn_conflict").Result;
            Assert.IsTrue(res.isError);
            Assert.IsFalse(store.TryGetCommittedTurn("turn_conflict", out _));
        }

        [Test]
        public void T17_T18_OutOfAllowlistOrLeakedId_RejectedAndFallback()
        {
            var store = CreateStore();
            var fake = new FakeLlmClient
            {
                OnAnalyze = (ctx, ct) => Task.FromResult(new LlmIntentResponse
                {
                    success = true,
                    result = new IntentAnalysisResult { primaryIntent = PlayerIntent.small_talk, topicId = "secret_topic_999" }
                }),
                OnGuided = (ctx, ct) => Task.FromResult(new LlmGuidedResponse
                {
                    success = true,
                    dialogue = "Tôi biết C003_TRUE rồi!",
                    emotion = NpcEmotion.calm,
                    animation = NpcAnimation.none
                })
            };
            var ctrl = new InterrogationController(store, fake);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var res = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Chào anh.", null, 1f).Result;
            Assert.IsFalse(res.finalDialogue.Contains("C003_TRUE"));
            Assert.AreEqual(0, res.authoredTestimonyEntries.Count);
            Assert.IsNotEmpty(res.fallbackReason);
        }

        [Test]
        public void T19_SaveLoad_PreservesStateAndRejectsOldGeneration()
        {
            var store = CreateStore();
            store.TryCollectEvidence("E001", "p1", "ev_1", 1f);
            var ctrl = new InterrogationController(store, new FakeLlmClient());
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);
            ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Camera?", null, 2f).Wait();

            string tmp = Path.Combine(Path.GetTempPath(), $"interr_save_{Guid.NewGuid():N}.json");
            try
            {
                var repo = new JsonSaveRepository();
                Assert.IsTrue(repo.TrySave(tmp, store.ExportSave(), out _));
                Assert.IsTrue(repo.TryLoad(tmp, 1, out var loaded, out _));

                var store2 = CreateStore();
                store2.ImportSave(loaded);
                Assert.IsTrue(store2.HasEvidence("E001"));
                Assert.IsTrue(store2.GetReadOnlyStateCopy().npcs["minh_1"].disclosedClaimIds.Contains("C003_COVER"));
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void T20_ContextConstruction_NeverLeaksSecrets()
        {
            string secretMarker = "SECRET_MARKER_XYZ_999";
            _caseData.facts.Find(f => f.factId == "F003").truthText = secretMarker;
            _caseData.npcProfiles[0].internalMotivation = secretMarker;

            var store = CreateStore();
            var snap = store.ReadSnapshot(new SessionKey { caseInstanceId = "case_test_01", npcPersistentId = "minh_1", playerPersistentId = "p1", sessionId = "s1" }, 1, 1f);
            var analyzerCtx = ContextBuilder.BuildAnalyzerContext(snap, "Camera sao?");
            var plan = new InterrogationDirector().Evaluate(snap, new ValidatedPlayerAction { commandType = TurnCommandType.Chat, intent = PlayerIntent.ask_information, topicId = "camera_shutdown" }, "t1");
            var actorCtx = ContextBuilder.BuildActorContext(snap, plan, "Camera sao?");

            string analyzerPrompt = PromptBuilder.BuildAnalyzerUserPrompt(analyzerCtx);
            string actorPrompt = PromptBuilder.BuildGuidedUserPrompt(actorCtx);

            Assert.IsFalse(analyzerPrompt.Contains(secretMarker));
            Assert.IsFalse(actorPrompt.Contains(secretMarker));
        }

        [Test]
        public void T21_LlmUnavailable_ReturnsFallbackCleanly()
        {
            var store = CreateStore();
            var failingLlm = new FakeLlmClient
            {
                OnAnalyze = (ctx, ct) => Task.FromResult(new LlmIntentResponse { success = false, isTransientError = false, errorMessage = "Connection refused" })
            };
            var ctrl = new InterrogationController(store, failingLlm);
            ctrl.TryOpenSession("case_test_01", "minh_1", "npc_minh_01", "p1", out _, out _);

            var res = ctrl.SubmitTurnAsync("minh_1", "p1", TurnCommandType.Chat, "Xin chào", null, 1f).Result;
            Assert.IsFalse(res.isError);
            Assert.IsNotEmpty(res.finalDialogue);
            Assert.AreEqual("analyzer_fallback", res.fallbackReason);
        }
    }
}
