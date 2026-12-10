using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace PoliceInterrogation.Tests
{
    public class LLMIntegrationTests
    {
        private sealed class FakeLlmChatClient : ILlmChatClient
        {
            private readonly Queue<Func<string>> _responses = new Queue<Func<string>>();
            public int CallCount { get; private set; }

            public void EnqueueJson(string json)
            {
                _responses.Enqueue(() => json);
            }

            public void EnqueueException(Exception ex)
            {
                _responses.Enqueue(() => throw ex);
            }

            public Task<string> CompleteJsonAsync(
                string systemPrompt,
                string userPrompt,
                float temperature,
                int maxTokens,
                CancellationToken cancellationToken = default)
            {
                CallCount++;
                if (_responses.Count == 0)
                {
                    throw new InvalidOperationException("No fake LLM response queued.");
                }

                string result = _responses.Dequeue().Invoke();
                return Task.FromResult(result);
            }
        }

        private sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly Queue<Func<HttpResponseMessage>> _handlers = new Queue<Func<HttpResponseMessage>>();
            public int RequestCount { get; private set; }

            public void Enqueue(HttpStatusCode status, string body)
            {
                _handlers.Enqueue(() => new HttpResponseMessage(status)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                if (_handlers.Count == 0)
                {
                    throw new HttpRequestException("No stubbed HTTP response.");
                }
                return Task.FromResult(_handlers.Dequeue().Invoke());
            }
        }

        private string _tempSaveDir;

        [SetUp]
        public void SetUp()
        {
            _tempSaveDir = Path.Combine(Path.GetTempPath(), "InterrogationLLMTests_" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempSaveDir) && Directory.Exists(_tempSaveDir))
            {
                Directory.Delete(_tempSaveDir, recursive: true);
            }
        }

        [Test]
        public void PsychologyEngine_AppliesToughnessRepeatDampeningAndClamping()
        {
            AISettingsSO aiSettings = ScriptableObject.CreateInstance<AISettingsSO>();
            NPCProfileSO npc = ScriptableObject.CreateInstance<NPCProfileSO>();
            npc.SetIdEditor("NPC_TEST");
            npc.personality = new PersonalityStats { toughness = 50f };
            npc.initialPsychology = new PsychologyStats { fear = 10f, trust = 20f };

            var npcState = new NPCState(npc);
            var engine = new PsychologyEngine(aiSettings);

            // First Pressure: baseFearDelta = 15 * (1 - 0.65 * 0.5) = 10.125
            engine.ApplyTurnImpact(npc, npcState, InterrogationIntent.Pressure, null, false, out float dFear1, out float dTrust1);
            Assert.AreEqual(10.125f, dFear1, 0.01f);
            Assert.AreEqual(-5f, dTrust1, 0.01f);
            Assert.AreEqual(20.125f, npcState.Fear, 0.01f);

            // Second Pressure: repeatActionMultiplier (0.5f) applies -> 10.125 * 0.5 = 5.0625
            engine.ApplyTurnImpact(npc, npcState, InterrogationIntent.Pressure, null, false, out float dFear2, out _);
            Assert.AreEqual(5.0625f, dFear2, 0.01f);

            // Clamping check
            npcState.SetFear(98f);
            engine.ApplyTurnImpact(npc, npcState, InterrogationIntent.Pressure, null, false, out _, out _);
            Assert.AreEqual(100f, npcState.Fear, 0.001f);
        }

        [Test]
        public void NegotiationEngine_HandlesCounterOfferAndSingleRewardSettlement()
        {
            CaseDefinitionSO caseDef = BuildMinimalCase(out NPCProfileSO npc, out CaseFactSO _, out DealSO deal);
            CaseState caseState = CaseState.CreateFromCase(caseDef, "SAVE_NEG");
            caseState.PlayerCurrency = 1000000;
            NPCState npcState = caseState.NPCStates[npc.Id];
            var engine = new NegotiationEngine();
            var ctx = new RuleContext(caseState, npcState);

            // Too low offer -> counter-offer at minimumPrice (500000)
            NegotiationTurnResult lowResult = engine.ProcessDealAction(deal, caseState, npcState, ctx, proposedPrice: 200000);
            Assert.IsNotNull(lowResult.Directive);
            Assert.AreEqual("counter_offer", lowResult.Directive.directiveType);
            Assert.AreEqual(500000, lowResult.Directive.counterOfferPrice);
            Assert.AreEqual(1000000, caseState.PlayerCurrency);

            // Valid offer -> accepted, paid once, fulfilled & rewarded
            NegotiationTurnResult acceptResult = engine.ProcessDealAction(deal, caseState, npcState, ctx, proposedPrice: 500000);
            Assert.AreEqual("fulfilled_and_rewarded", acceptResult.Directive.directiveType);
            Assert.AreEqual(500000, caseState.PlayerCurrency);
            Assert.IsTrue(caseState.UnlockedLocations.Contains("LOC_WAREHOUSE"));

            // Re-invoking non-repeatable deal must NOT charge currency or reward again
            NegotiationTurnResult repeatResult = engine.ProcessDealAction(deal, caseState, npcState, ctx, proposedPrice: 500000);
            Assert.AreEqual("already_completed", repeatResult.Directive.directiveType);
            Assert.AreEqual(500000, caseState.PlayerCurrency);
        }

        [Test]
        public void ProgressionEvaluator_UnlocksTargetNpcWhenFactDiscovered()
        {
            CaseDefinitionSO caseDef = BuildMinimalCase(out _, out CaseFactSO secretFact, out _);
            caseDef.progression.Add(new ProgressionRuleData
            {
                ruleId = "PR_UNLOCK_DEALER",
                executeOnce = true,
                conditions = ConditionSet.FromSingleGroup(new ConditionData
                {
                    type = ConditionType.FactDiscovered,
                    fact = secretFact,
                    minimumDisclosureLevel = DisclosureLevel.Hint
                }),
                effects = new List<GameplayEffect>
                {
                    new GameplayEffect { effectType = GameplayEffectType.UnlockNPC, targetId = "NPC_DEALER" }
                }
            });

            CaseState caseState = CaseState.CreateFromCase(caseDef, "SAVE_PROG");
            var evaluator = new ProgressionEvaluator();

            ProgressionUpdateResult resBefore = evaluator.Evaluate(caseDef, caseState);
            Assert.AreEqual(0, resBefore.TriggeredRuleIds.Count);
            Assert.IsFalse(caseState.UnlockedNPCs.Contains("NPC_DEALER"));

            caseState.PlayerKnowledge.DiscoverFact(secretFact.Id, DisclosureLevel.Full);
            ProgressionUpdateResult resAfter = evaluator.Evaluate(caseDef, caseState);
            Assert.Contains("PR_UNLOCK_DEALER", resAfter.TriggeredRuleIds);
            Assert.IsTrue(caseState.UnlockedNPCs.Contains("NPC_DEALER"));
        }

        [Test]
        public void ResponseGuard_BlocksUndisclosedStructuredPasswordAndFallsBackSafely()
        {
            CaseDefinitionSO caseDef = BuildMinimalCase(out NPCProfileSO npc, out _, out _);
            var repo = new CaseDataRepository(caseDef);
            CaseState caseState = CaseState.CreateFromCase(caseDef, "SAVE_GUARD");
            var guard = new ResponseGuard();

            var context = new ActorContext
            {
                npc = new ActorPersonaInfo { npcId = npc.Id, maxResponseSentences = 2 },
                strategy = DialogueStrategy.Evade,
                allowedClaims = new List<AllowedClaim>()
            };
            var decision = new DirectorDecision
            {
                selectedStrategy = DialogueStrategy.Evade,
                fallbackResponse = "I don't know any password."
            };

            // LLM hallucinated undisclosed exact secret "8899"
            var leakedRaw = new ActorResponse
            {
                npcReply = "Oh, I think the safe password is 8899.",
                citedClaimIds = new[] { "F_SECRET", "FAKE_ID" }
            };

            ActorResponse sanitized = guard.ValidateAndSanitize(leakedRaw, context, decision, repo, caseState);
            Assert.IsTrue(sanitized.usedFallback);
            Assert.AreEqual(decision.fallbackResponse, sanitized.npcReply);
            Assert.AreEqual(0, sanitized.citedClaimIds.Length);
        }

        [Test]
        public async Task InterrogationTurnCoordinator_ExecutesTwoCallsAndRollsBackOnHttpFailure()
        {
            CaseDefinitionSO caseDef = BuildMinimalCase(out NPCProfileSO npc, out CaseFactSO secretFact, out _);
            AISettingsSO aiSettings = ScriptableObject.CreateInstance<AISettingsSO>();
            var repo = new CaseDataRepository(caseDef);
            var vectorStore = new InMemoryVectorStore();
            var docBuilder = new RAGDocumentBuilder();
            foreach (RAGDocument doc in docBuilder.Build(caseDef))
            {
                vectorStore.Upsert(doc, null);
            }

            var ragService = new HybridRAGService(vectorStore, null, aiSettings.rag);
            var disclosureEngine = new DisclosureEngine(repo, aiSettings.rag);
            var fakeLlm = new FakeLlmChatClient();

            var coordinator = new InterrogationTurnCoordinator(
                caseDef,
                aiSettings,
                ragService,
                disclosureEngine,
                fakeLlm,
                vectorStore);

            // Make NPC cooperative via Fear=60 beforehand to unlock F_SECRET on Turn 1
            coordinator.CaseState.NPCStates[npc.Id].SetFear(60f);

            // Turn 1 succeeds (Call 1 + Call 2)
            fakeLlm.EnqueueJson("{\"intent\":\"Pressure\",\"matchedKeywords\":[\"warehouse\",\"password\"],\"targetDealId\":\"\",\"proposedPrice\":-1,\"needsClarification\":false,\"confidence\":0.9}");
            fakeLlm.EnqueueJson("{\"npcReply\":\"Alright, I'll talk. The warehouse door code is 8899.\",\"citedClaimIds\":[\"F_SECRET\"]}");

            InterrogationTurnResult turn1 = await coordinator.ExecuteTurnAsync(npc.Id, "Tell me the warehouse password right now!");
            Assert.AreEqual(2, fakeLlm.CallCount);
            Assert.AreEqual(1, turn1.TurnId);
            Assert.IsFalse(turn1.Response.usedFallback);
            Assert.AreEqual(DisclosureLevel.Full, coordinator.CaseState.PlayerKnowledge.GetDisclosureLevel(secretFact.Id));
            Assert.AreEqual(1, coordinator.RuntimeMemories.Count);
            Assert.AreEqual(1, coordinator.RuntimeTestimonies.Count);

            float fearBeforeFailure = coordinator.CaseState.NPCStates[npc.Id].Fear;
            float trustBeforeFailure = coordinator.CaseState.NPCStates[npc.Id].Trust;

            // Turn 2 fails on Call 2 -> Fear/Trust mutations from Call 1 step must roll back atomically!
            fakeLlm.EnqueueJson("{\"intent\":\"Pressure\",\"matchedKeywords\":[],\"targetDealId\":\"\",\"proposedPrice\":-1,\"needsClarification\":false,\"confidence\":0.9}");
            fakeLlm.EnqueueException(new HttpRequestException("Simulated connection reset"));

            Assert.ThrowsAsync<HttpRequestException>(async () =>
                await coordinator.ExecuteTurnAsync(npc.Id, "Apply more pressure!"));

            Assert.AreEqual(fearBeforeFailure, coordinator.CaseState.NPCStates[npc.Id].Fear, 0.001f);
            Assert.AreEqual(trustBeforeFailure, coordinator.CaseState.NPCStates[npc.Id].Trust, 0.001f);
            Assert.AreEqual(1, coordinator.RuntimeMemories.Count);
            Assert.IsFalse(coordinator.IsBusy);
        }

        [Test]
        public void CaseSaveRepository_RoundTripsStateMemoriesAndTestimoniesPerSaveId()
        {
            CaseDefinitionSO caseDef = BuildMinimalCase(out NPCProfileSO npc, out CaseFactSO secretFact, out _);
            CaseState saveA = CaseState.CreateFromCase(caseDef, "SAVE_A");
            saveA.PlayerCurrency = 750000;
            saveA.NPCStates[npc.Id].SetFear(55f);
            saveA.PlayerKnowledge.DiscoverFact(secretFact.Id, DisclosureLevel.Partial);

            var memA = new List<MemoryRecord>
            {
                new MemoryRecord { MemoryId = "MEM_A_1", SaveGameId = "SAVE_A", CaseId = caseDef.Id, NPCId = npc.Id, TurnId = 1, Content = "Save A memory" },
                new MemoryRecord { MemoryId = "MEM_B_LEAK", SaveGameId = "SAVE_B", CaseId = caseDef.Id, NPCId = npc.Id, TurnId = 1, Content = "Should not belong to A" }
            };
            var testA = new List<TestimonyRecord>
            {
                new TestimonyRecord { TestimonyId = "TEST_1", NPCId = npc.Id, TurnId = 1, ClaimText = "I don't know" }
            };

            var repo = new CaseSaveRepository(_tempSaveDir);
            repo.Save(saveA, memA, testA);

            Assert.IsTrue(repo.TryLoad("SAVE_A", out CaseState loaded, out List<MemoryRecord> loadedMem, out List<TestimonyRecord> loadedTest));
            Assert.AreEqual(750000, loaded.PlayerCurrency);
            Assert.AreEqual(55f, loaded.NPCStates[npc.Id].Fear, 0.01f);
            Assert.AreEqual(DisclosureLevel.Partial, loaded.PlayerKnowledge.GetDisclosureLevel(secretFact.Id));
            Assert.AreEqual(1, loadedMem.Count);
            Assert.AreEqual("MEM_A_1", loadedMem[0].MemoryId);
            Assert.AreEqual(1, loadedTest.Count);
        }

        [Test]
        public async Task LMStudioChatClient_Retries500AndParsesOpenAIChoice()
        {
            var handler = new StubHttpMessageHandler();
            handler.Enqueue(HttpStatusCode.InternalServerError, "{\"error\":\"busy\"}");
            handler.Enqueue(HttpStatusCode.OK, "{\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"intent\\\":\\\"Pressure\\\"}\"}}]}");

            var settings = new LLMSettingsData
            {
                baseUrl = "http://localhost:1234/v1",
                chatModelId = "qwen2.5-7b-instruct",
                maxRetries = 1,
                timeoutSeconds = 10f
            };

            using (var client = new LMStudioChatClient(settings, handler))
            {
                string response = await client.CompleteJsonAsync("sys", "usr", 0.1f, 64);
                Assert.AreEqual(2, handler.RequestCount);
                Assert.AreEqual("{\"intent\":\"Pressure\"}", response);
            }
        }

        [Test]
        public async Task Coordinator_VerbalDealConfirmsByTalkingAndMoneyDealWaitsForPopupAccept()
        {
            CaseDefinitionSO caseDef = BuildMinimalCase(out NPCProfileSO npc, out CaseFactSO secretFact, out DealSO moneyDeal);
            moneyDeal.authorizedFacts = new List<CaseFactSO> { secretFact };
            moneyDeal.triggerConditions = ConditionSet.Always();

            // Unlock secretFact on DealFulfilled of either deal
            var verbalDeal = ScriptableObject.CreateInstance<DealSO>();
            verbalDeal.SetIdEditor("D_VERBAL");
            verbalDeal.targetNPC = npc;
            verbalDeal.benefitType = DealBenefitType.SentenceReduction;
            verbalDeal.triggerKeywords = new List<string> { "giam an", "sentence" };
            verbalDeal.triggerConditions = ConditionSet.Always();
            verbalDeal.acceptanceConditions = ConditionSet.Always();
            verbalDeal.fulfillmentConditions = ConditionSet.Always();
            verbalDeal.authorizedFacts = new List<CaseFactSO> { secretFact };
            caseDef.deals.Add(verbalDeal);
            npc.availableDeals.Add(verbalDeal);

            npc.knowledge[0].disclosures[0].conditions = new ConditionSet
            {
                anyOf = new List<ConditionGroup>
                {
                    new ConditionGroup { allOf = new List<ConditionData> { new ConditionData { type = ConditionType.DealFulfilled, deal = moneyDeal } } },
                    new ConditionGroup { allOf = new List<ConditionData> { new ConditionData { type = ConditionType.DealFulfilled, deal = verbalDeal } } }
                }
            };

            AISettingsSO aiSettings = ScriptableObject.CreateInstance<AISettingsSO>();
            var repo = new CaseDataRepository(caseDef);
            var vectorStore = new InMemoryVectorStore();
            var docBuilder = new RAGDocumentBuilder();
            foreach (RAGDocument doc in docBuilder.Build(caseDef))
            {
                vectorStore.Upsert(doc, null);
            }

            var ragService = new HybridRAGService(vectorStore, null, aiSettings.rag);
            var disclosureEngine = new DisclosureEngine(repo, aiSettings.rag);
            var fakeLlm = new FakeLlmChatClient();
            var state = CaseState.CreateFromCase(caseDef, "SAVE_DEAL_TYPES");
            state.PlayerCurrency = 1000000;

            var coordinator = new InterrogationTurnCoordinator(caseDef, aiSettings, ragService, disclosureEngine, fakeLlm, vectorStore, initialCaseState: state);

            // 1. Money deal chat turn -> proposes offer, does NOT deduct cash yet
            fakeLlm.EnqueueJson("{\"intent\":\"OfferRelevantBenefit\",\"matchedKeywords\":[\"money\"],\"targetDealId\":\"D_INFO\",\"proposedPrice\":600000,\"needsClarification\":false,\"confidence\":0.95}");
            fakeLlm.EnqueueJson("{\"npcReply\":\"Give me 600000 and I will talk.\",\"citedClaimIds\":[]}");
            InterrogationTurnResult moneyOfferTurn = await coordinator.ExecuteTurnAsync(npc.Id, "Tôi trả tiền mua thông tin");

            Assert.AreEqual(DealStatus.Proposed, coordinator.CaseState.DealStates["D_INFO"].Status);
            Assert.AreEqual(1000000, coordinator.CaseState.PlayerCurrency);
            Assert.AreEqual("propose_offer", moneyOfferTurn.NegotiationResult?.Directive?.directiveType);

            // 2. Accept Money deal via popup -> deducts cash & reveals secretFact
            fakeLlm.EnqueueJson("{\"npcReply\":\"Deal accepted. The warehouse door code is 8899.\",\"citedClaimIds\":[\"F_SECRET\"]}");
            InterrogationTurnResult acceptTurn = await coordinator.AcceptPendingDealAsync(npc.Id, "D_INFO");

            Assert.AreEqual(DealStatus.Rewarded, coordinator.CaseState.DealStates["D_INFO"].Status);
            Assert.AreEqual(400000, coordinator.CaseState.PlayerCurrency);
            Assert.AreEqual("fulfilled_and_rewarded", acceptTurn.NegotiationResult?.Directive?.directiveType);
            Assert.AreEqual(DisclosureLevel.Full, coordinator.CaseState.PlayerKnowledge.GetDisclosureLevel(secretFact.Id));

            // 3. Verbal deal (SentenceReduction) -> confirms immediately on chat turn without popup
            fakeLlm.EnqueueJson("{\"intent\":\"OfferRelevantBenefit\",\"matchedKeywords\":[\"giam an\"],\"targetDealId\":\"D_VERBAL\",\"proposedPrice\":-1,\"needsClarification\":false,\"confidence\":0.95}");
            fakeLlm.EnqueueJson("{\"npcReply\":\"Agreed, the code is 8899.\",\"citedClaimIds\":[\"F_SECRET\"]}");
            InterrogationTurnResult verbalTurn = await coordinator.ExecuteTurnAsync(npc.Id, "Tôi sẽ giảm án cho anh");

            Assert.AreEqual(DealStatus.Rewarded, coordinator.CaseState.DealStates["D_VERBAL"].Status);
            Assert.AreEqual("fulfilled_and_rewarded", verbalTurn.NegotiationResult?.Directive?.directiveType);
        }

        private static CaseDefinitionSO BuildMinimalCase(
            out NPCProfileSO npc,
            out CaseFactSO secretFact,
            out DealSO deal)
        {
            secretFact = ScriptableObject.CreateInstance<CaseFactSO>();
            secretFact.SetIdEditor("F_SECRET");
            secretFact.factTitle = "Warehouse password";
            secretFact.content = "The warehouse door code is 8899.";
            secretFact.keywords = new List<string> { "warehouse", "password" };
            secretFact.structuredValue = new StructuredFactValue
            {
                valueType = StructuredValueType.Password,
                key = "door_code",
                exactValue = "8899",
                isConfigured = true
            };

            npc = ScriptableObject.CreateInstance<NPCProfileSO>();
            npc.SetIdEditor("NPC_GUARD");
            npc.displayName = "Guard";
            npc.initialPsychology = new PsychologyStats { fear = 10f, trust = 10f };
            npc.knowledge = new List<KnowledgeEntry>
            {
                new KnowledgeEntry
                {
                    knowledgeId = "K_SECRET",
                    caseId = "CASE_TEST",
                    fact = secretFact,
                    disclosures = new List<DisclosureEntry>
                    {
                        new DisclosureEntry
                        {
                            level = DisclosureLevel.Full,
                            content = "The warehouse door code is 8899.",
                            conditions = ConditionSet.FromSingleGroup(new ConditionData
                            {
                                type = ConditionType.MinimumFear,
                                threshold = 50f
                            })
                        }
                    }
                }
            };

            deal = ScriptableObject.CreateInstance<DealSO>();
            deal.SetIdEditor("D_INFO");
            deal.targetNPC = npc;
            deal.benefitType = DealBenefitType.Money;
            deal.initialPrice = 600000;
            deal.minimumPrice = 500000;
            deal.maximumPrice = 800000;
            deal.allowCounterOffer = true;
            deal.acceptanceConditions = ConditionSet.Always();
            deal.fulfillmentConditions = ConditionSet.Always();
            deal.triggerKeywords = new List<string> { "money", "deal" };
            deal.rewards = new List<GameplayEffect>
            {
                new GameplayEffect { effectType = GameplayEffectType.UnlockLocation, targetId = "LOC_WAREHOUSE" }
            };
            npc.availableDeals = new List<DealSO> { deal };

            var caseDef = ScriptableObject.CreateInstance<CaseDefinitionSO>();
            caseDef.SetIdEditor("CASE_TEST");
            caseDef.npcs = new List<NPCProfileSO> { npc };
            caseDef.facts = new List<CaseFactSO> { secretFact };
            caseDef.deals = new List<DealSO> { deal };
            caseDef.initialNPCs = new List<NPCProfileSO> { npc };
            return caseDef;
        }
    }
}
