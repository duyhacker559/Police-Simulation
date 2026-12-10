using System.Collections.Generic;
using PoliceInterrogation.Editor;
using NUnit.Framework;
using UnityEngine;

namespace PoliceInterrogation.Tests
{
    public class InterrogationDataSystemTests
    {
        private readonly List<UnityEngine.Object> _tempObjects = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _tempObjects.Count; i++)
            {
                if (_tempObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_tempObjects[i]);
                }
            }
            _tempObjects.Clear();
        }

        private T CreateSO<T>(string id) where T : GameDataSO
        {
            T so = ScriptableObject.CreateInstance<T>();
            so.SetIdEditor(id);
            _tempObjects.Add(so);
            return so;
        }

        [Test]
        public void T01_NPCProfileKnowledgeResolution_RespectsCaseScoping()
        {
            var npc = CreateSO<NPCProfileSO>("NPC_SCOPE");
            var f1 = CreateSO<CaseFactSO>("F_CASE1");
            var f2 = CreateSO<CaseFactSO>("F_CASE2");

            npc.knowledge.Add(new KnowledgeEntry { knowledgeId = "K1", caseId = "CASE_001", fact = f1 });
            npc.knowledge.Add(new KnowledgeEntry { knowledgeId = "K2", caseId = "CASE_002", fact = f2 });

            Assert.IsNotNull(npc.FindKnowledgeForFact("F_CASE1", "CASE_001"));
            Assert.IsNull(npc.FindKnowledgeForFact("F_CASE2", "CASE_001"));
            Assert.IsNotNull(npc.FindKnowledgeForFact("F_CASE2", "CASE_002"));
        }

        [Test]
        public void T02_T03_RuntimeInitializationClampingAndIsolation()
        {
            var profile = CreateSO<NPCProfileSO>("NPC_TEST");
            profile.initialPsychology = new PsychologyStats { fear = 40f, trust = 15f };

            var state = new NPCState(profile);
            Assert.AreEqual(40f, state.Fear);
            Assert.AreEqual(15f, state.Trust);

            state.SetFear(150f);
            state.SetTrust(-10f);
            Assert.AreEqual(100f, state.Fear);
            Assert.AreEqual(0f, state.Trust);

            // Runtime isolation from ScriptableObject
            state.SetFear(90f);
            state.SetTrust(85f);
            Assert.AreEqual(40f, profile.initialPsychology.fear);
            Assert.AreEqual(15f, profile.initialPsychology.trust);
        }

        [Test]
        public void T04_T05_T06_ConditionGroupSetAndFailClosedBehavior()
        {
            var caseDef = CreateSO<CaseDefinitionSO>("CASE_COND");
            var npc = CreateSO<NPCProfileSO>("NPC_1");
            npc.initialPsychology = new PsychologyStats { fear = 60f, trust = 40f };
            caseDef.npcs.Add(npc);

            var caseState = CaseState.CreateFromCase(caseDef);
            var ctx = new RuleContext(caseState, caseState.NPCStates["NPC_1"]);

            // AND group
            var andPass = new ConditionGroup
            {
                allOf = new List<ConditionData>
                {
                    new ConditionData { type = ConditionType.MinimumFear, threshold = 50f },
                    new ConditionData { type = ConditionType.MaximumTrust, threshold = 50f }
                }
            };
            Assert.IsTrue(ConditionEvaluator.Evaluate(andPass, ctx));

            var andFail = new ConditionGroup
            {
                allOf = new List<ConditionData>
                {
                    new ConditionData { type = ConditionType.MinimumFear, threshold = 50f },
                    new ConditionData { type = ConditionType.MinimumTrust, threshold = 70f }
                }
            };
            Assert.IsFalse(ConditionEvaluator.Evaluate(andFail, ctx));

            // OR-of-ANDs ConditionSet
            var orSet = new ConditionSet { anyOf = new List<ConditionGroup> { andFail, andPass } };
            Assert.IsTrue(ConditionEvaluator.Evaluate(orSet, ctx));

            // Empty sets & missing references must fail closed (even with negate=true)
            Assert.IsFalse(ConditionEvaluator.Evaluate(new ConditionSet(), ctx));
            Assert.IsFalse(ConditionEvaluator.Evaluate((ConditionSet)null, ctx));
            Assert.IsFalse(ConditionEvaluator.Evaluate(new ConditionData { type = ConditionType.HasEvidence, evidence = null, negate = true }, ctx));
            Assert.IsFalse(ConditionEvaluator.Evaluate(new ConditionData { type = ConditionType.DealFulfilled, deal = null, negate = true }, ctx));
        }

        [Test]
        public void T07_T08_EvidenceOwnershipAndNpcSpecificPresentation()
        {
            var caseDef = CreateSO<CaseDefinitionSO>("CASE_EV");
            var npcA = CreateSO<NPCProfileSO>("NPC_A");
            var npcB = CreateSO<NPCProfileSO>("NPC_B");
            var ev = CreateSO<EvidenceSO>("E001");
            caseDef.npcs.Add(npcA);
            caseDef.npcs.Add(npcB);
            caseDef.evidence.Add(ev);

            var caseState = CaseState.CreateFromCase(caseDef);
            var ctxA = new RuleContext(caseState, caseState.NPCStates["NPC_A"]);
            var ctxB = new RuleContext(caseState, caseState.NPCStates["NPC_B"]);

            var hasEv = new ConditionData { type = ConditionType.HasEvidence, evidence = ev };
            var presentedCur = new ConditionData { type = ConditionType.EvidencePresented, evidence = ev };

            Assert.IsFalse(ConditionEvaluator.Evaluate(hasEv, ctxA));
            Assert.IsFalse(ConditionEvaluator.Evaluate(presentedCur, ctxA));
            Assert.IsFalse(caseState.PresentEvidenceToNPC("E001", "NPC_A"));

            caseState.CollectEvidence("E001");
            Assert.IsTrue(ConditionEvaluator.Evaluate(hasEv, ctxA));
            Assert.IsTrue(caseState.PresentEvidenceToNPC("E001", "NPC_A"));
            Assert.IsTrue(ConditionEvaluator.Evaluate(presentedCur, ctxA));
            Assert.IsFalse(ConditionEvaluator.Evaluate(presentedCur, ctxB));
        }

        [Test]
        public void T09_DealStatusEvaluationAndDuplicatePaymentRewardProtection()
        {
            var caseDef = CreateSO<CaseDefinitionSO>("CASE_DEAL");
            var npc = CreateSO<NPCProfileSO>("NPC_INF");
            var deal = CreateSO<DealSO>("D001");
            deal.targetNPC = npc;
            deal.initialPrice = 200;
            deal.rewards.Add(new GameplayEffect { effectType = GameplayEffectType.GrantEvidenceAccess, targetId = "BONUS_DOC" });

            caseDef.npcs.Add(npc);
            caseDef.deals.Add(deal);
            caseDef.initialPlayerResources = new PlayerResourceSetup { initialCurrency = 500 };

            var caseState = CaseState.CreateFromCase(caseDef);
            var ctx = new RuleContext(caseState, caseState.NPCStates["NPC_INF"]);

            var condAccepted = new ConditionData { type = ConditionType.DealAccepted, deal = deal };
            var condFulfilled = new ConditionData { type = ConditionType.DealFulfilled, deal = deal };
            Assert.IsFalse(ConditionEvaluator.Evaluate(condAccepted, ctx));
            Assert.IsFalse(ConditionEvaluator.Evaluate(condFulfilled, ctx));

            Assert.IsTrue(caseState.TryProcessDealPayment("D001", 200));
            Assert.AreEqual(300, caseState.PlayerCurrency);
            Assert.IsFalse(caseState.TryProcessDealPayment("D001", 200));
            Assert.AreEqual(300, caseState.PlayerCurrency);

            caseState.DealStates["D001"].Accept(200);
            Assert.IsTrue(ConditionEvaluator.Evaluate(condAccepted, ctx));
            Assert.IsFalse(ConditionEvaluator.Evaluate(condFulfilled, ctx));
            Assert.IsFalse(caseState.TrySettleDealReward("D001", deal));

            caseState.DealStates["D001"].MarkFulfilled();
            Assert.IsTrue(ConditionEvaluator.Evaluate(condFulfilled, ctx));
            Assert.IsTrue(caseState.TrySettleDealReward("D001", deal));
            Assert.AreEqual(DealStatus.Rewarded, caseState.DealStates["D001"].Status);
            Assert.IsTrue(ConditionEvaluator.Evaluate(condAccepted, ctx));
            Assert.IsTrue(ConditionEvaluator.Evaluate(condFulfilled, ctx));
            Assert.IsTrue(caseState.HasEvidence("BONUS_DOC"));
            Assert.IsFalse(caseState.TrySettleDealReward("D001", deal));
        }

        [Test]
        public void T10_T11_Case001_KnowledgeIsolationAndDisclosureProtection()
        {
            GenerationReport gen = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            CaseDefinitionSO case001 = gen.CaseAsset;
            var repo = new CaseDataRepository(case001);
            var caseState = CaseState.CreateFromCase(case001);

            // Knowledge Isolation: Accountant cannot retrieve or disclose F011 regardless of Fear and Trust
            NPCState accState = caseState.NPCStates["NPC_ACCOUNTANT"];
            accState.SetFear(100f);
            accState.SetTrust(100f);
            NPCProfileSO accountant = repo.GetNPC("NPC_ACCOUNTANT");
            Assert.IsNull(accountant.FindKnowledgeForFact("F011", case001.Id));

            // Disclosure Protection: Wife cannot disclose F011 without analyzed+presented E004 and fulfilled D005
            NPCProfileSO wife = repo.GetNPC("NPC_WIFE");
            KnowledgeEntry wifeF011 = wife.FindKnowledgeForFact("F011", case001.Id);
            Assert.IsNotNull(wifeF011);
            DisclosureEntry fullF011 = wifeF011.disclosures.Find(d => d.level == DisclosureLevel.Full);
            Assert.IsNotNull(fullF011);

            NPCState wifeState = caseState.NPCStates["NPC_WIFE"];
            wifeState.SetFear(100f);
            wifeState.SetTrust(100f);
            var wifeCtx = new RuleContext(caseState, wifeState);

            Assert.IsFalse(ConditionEvaluator.Evaluate(fullF011.conditions, wifeCtx));

            caseState.CollectEvidence("E004");
            caseState.PresentEvidenceToNPC("E004", "NPC_WIFE");
            Assert.IsFalse(ConditionEvaluator.Evaluate(fullF011.conditions, wifeCtx));

            caseState.MarkEvidenceAnalyzed("E004", "STAGE_IDENTIFIED");
            Assert.IsFalse(ConditionEvaluator.Evaluate(fullF011.conditions, wifeCtx));

            caseState.DealStates["D005"].MarkFulfilled();
            Assert.IsTrue(ConditionEvaluator.Evaluate(fullF011.conditions, wifeCtx));
        }

        [Test]
        public void T12_T13_T14_T15_RAGGenerationStabilityAndDisclosureSeparation()
        {
            GenerationReport gen = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            CaseDefinitionSO case001 = gen.CaseAsset;
            var repo = new CaseDataRepository(case001);

            var builder = new RAGDocumentBuilder();
            IReadOnlyList<RAGDocument> docs1 = builder.Build(case001);
            Assert.Greater(docs1.Count, 0);

            // Reorder knowledge entries in memory on a cloned/temporary NPC list order -> documentId must stay stable
            NPCProfileSO accountant = repo.GetNPC("NPC_ACCOUNTANT");
            var originalOrder = new List<KnowledgeEntry>(accountant.knowledge);
            try
            {
                accountant.knowledge.Reverse();
                IReadOnlyList<RAGDocument> docsReordered = builder.Build(case001);
                Assert.AreEqual(docs1.Count, docsReordered.Count);

                var idSet1 = new HashSet<string>();
                foreach (RAGDocument d in docs1) idSet1.Add(d.documentId);
                foreach (RAGDocument d in docsReordered) Assert.IsTrue(idSet1.Contains(d.documentId));
            }
            finally
            {
                accountant.knowledge.Clear();
                accountant.knowledge.AddRange(originalOrder);
            }

            // Partial vs Full disclosure separation
            RAGDocument accHint = null;
            RAGDocument accFull = null;
            bool hasFullF011 = false;
            foreach (RAGDocument d in docs1)
            {
                if (d.documentId == "CASE_001_NPC_ACCOUNTANT_F007_L1") accHint = d;
                if (d.documentId == "CASE_001_NPC_ACCOUNTANT_F007_L3") accFull = d;
                if (d.factId == "F011" && d.disclosureLevel == DisclosureLevel.Full) hasFullF011 = true;
            }
            Assert.IsNotNull(accHint);
            Assert.IsNotNull(accFull);
            Assert.AreNotEqual(accHint.content, accFull.content);
            Assert.IsFalse(accHint.content.Contains("safe", System.StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(hasFullF011, "Incomplete critical fact F011 must not index as a Full answer.");

            // Changing runtime psychology does not alter static document hashes
            var runtimeCase = CaseState.CreateFromCase(case001);
            runtimeCase.NPCStates["NPC_ACCOUNTANT"].SetFear(100f);
            runtimeCase.NPCStates["NPC_ACCOUNTANT"].SetTrust(100f);
            IReadOnlyList<RAGDocument> docsAfterRuntime = builder.Build(case001);
            Assert.AreEqual(docs1[0].contentHash, docsAfterRuntime[0].contentHash);
        }

        [Test]
        public void T16_T17_T18_MigrationIntegrityNegotiationAndEndingPriority()
        {
            GenerationReport first = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            CaseDefinitionSO case001 = first.CaseAsset;
            Assert.IsNotNull(case001);
            Assert.IsNotNull(first.AISettingsAsset);

            // Migration counts preserved (14 core facts + 18 distractor facts)
            Assert.AreEqual(6, case001.npcs.Count);
            Assert.AreEqual(32, case001.facts.Count);
            Assert.AreEqual(6, case001.evidence.Count);
            Assert.AreEqual(6, case001.deals.Count);

            // Validator passes with 0 errors and reports incomplete structured values
            ValidationReport valReport = CaseDataValidator.Validate(case001, checkProjectWideDuplicates: true);
            Assert.IsTrue(valReport.IsValid);
            Assert.IsTrue(valReport.Issues.Exists(i => i.errorCode == "INCOMPLETE_STRUCTURED_VALUE"));

            // Negotiation Behavior: Informant NPCInitiated, Guard PlayerInitiated
            var repo = new CaseDataRepository(case001);
            Assert.AreEqual(NegotiationInitiative.NPCInitiated, repo.GetNPC("NPC_INFORMANT").initiative);
            Assert.AreEqual(NegotiationInitiative.PlayerInitiated, repo.GetNPC("NPC_GUARD").initiative);

            // Ending priority
            var caseState = CaseState.CreateFromCase(case001);
            var ctx = new RuleContext(caseState);
            Assert.AreEqual(EndingCategory.InsufficientEvidence, repo.ResolveBestEnding(ctx).endingCategory);

            caseState.CollectEvidence("E005");
            Assert.AreEqual(EndingCategory.FinancialEvidenceOnly, repo.ResolveBestEnding(ctx).endingCategory);

            caseState = CaseState.CreateFromCase(case001);
            ctx = new RuleContext(caseState);
            caseState.CollectEvidence("E006");
            Assert.AreEqual(EndingCategory.PartialSuccess, repo.ResolveBestEnding(ctx).endingCategory);

            caseState.CollectEvidence("E005");
            Assert.AreEqual(EndingCategory.CompleteInvestigation, repo.ResolveBestEnding(ctx).endingCategory);

            // Idempotency
            GenerationReport second = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            Assert.AreEqual(0, second.Created);
            Assert.Greater(second.Skipped, 0);
        }
    }
}
