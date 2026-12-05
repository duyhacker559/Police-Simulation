using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Game.Interrogation.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Game.Interrogation.Tests
{
    public class RAGPhase3And4Tests
    {
        private sealed class FakeEmbeddingProvider : IEmbeddingProvider
        {
            private readonly Func<string, float[]> _embedFn;
            private readonly bool _shouldThrow;

            public FakeEmbeddingProvider(Func<string, float[]> embedFn, bool shouldThrow = false)
            {
                _embedFn = embedFn;
                _shouldThrow = shouldThrow;
            }

            public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken)
            {
                if (_shouldThrow) throw new InvalidOperationException("LM Studio offline");
                return Task.FromResult(_embedFn(text));
            }
        }

        [Test]
        public void HybridRAGService_FusesSemanticAndKeywordWithRrfAndRespectsFallback()
        {
            var store = new InMemoryVectorStore();

            // Doc A: moderate semantic, strong keyword match ("safe")
            store.Upsert(new RAGDocument
            {
                documentId = "DOC_BOTH",
                caseId = "CASE_001",
                npcId = "NPC_ACCOUNTANT",
                documentType = RAGDocumentType.CaseKnowledge,
                content = "The safe is inside the office.",
                searchText = "safe office documents",
                keywords = new[] { "safe", "office" },
                importance = 0.8f
            }, VectorMath.NormalizeL2(new[] { 0.85f, 0.5f, 0f }));

            // Doc B: slightly higher semantic alone, zero keyword overlap
            store.Upsert(new RAGDocument
            {
                documentId = "DOC_SEM_ONLY",
                caseId = "CASE_001",
                npcId = "NPC_ACCOUNTANT",
                documentType = RAGDocumentType.CaseKnowledge,
                content = "Place where confidential files are stored.",
                searchText = "confidential files hidden",
                keywords = new[] { "files" },
                importance = 0.8f
            }, VectorMath.NormalizeL2(new[] { 0.9f, 0.4f, 0f }));

            var query = new RetrievalQuery
            {
                caseId = "CASE_001",
                npcId = "NPC_ACCOUNTANT",
                queryText = "where is the safe",
                keywordHints = new[] { "safe" }
            };

            // Hybrid RRF: DOC_BOTH appears in both semantic (#2) and keyword (#1), beating DOC_SEM_ONLY (#1 semantic only)
            var provider = new FakeEmbeddingProvider(_ => new[] { 1f, 0.4f, 0f });
            var hybrid = new HybridRAGService(store, provider, new RAGSettingsData { rrfK = 60, semanticWeight = 0.6f, keywordWeight = 0.4f });
            IReadOnlyList<RetrievalCandidate> fused = hybrid.RetrieveAsync(query, CancellationToken.None).GetAwaiter().GetResult();

            Assert.AreEqual(2, fused.Count);
            Assert.AreEqual("DOC_BOTH", fused[0].document.documentId);
            Assert.Greater(fused[0].semanticScore, 0f);
            Assert.Greater(fused[0].keywordScore, 0f);
            Assert.Greater(fused[0].combinedScore, fused[1].combinedScore);

            // Offline fallback: when embedding provider fails, keyword branch still works
            var failingProvider = new FakeEmbeddingProvider(null, shouldThrow: true);
            var fallbackService = new HybridRAGService(store, failingProvider, new RAGSettingsData(), fallbackToKeywordOnEmbeddingError: true);
            IReadOnlyList<RetrievalCandidate> kwFallback = fallbackService.RetrieveAsync(query, CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(1, kwFallback.Count);
            Assert.AreEqual("DOC_BOTH", kwFallback[0].document.documentId);
        }

        [Test]
        public void DisclosureEngine_EnforcesConditionsCoverStorySupersedingAndMemorySaveIsolation()
        {
            GenerationReport gen = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            CaseDefinitionSO case001 = gen.CaseAsset;
            var repo = new CaseDataRepository(case001);
            var builder = new RAGDocumentBuilder();
            IReadOnlyList<RAGDocument> staticDocs = builder.Build(case001);

            var candidates = new List<RetrievalCandidate>();
            for (int i = 0; i < staticDocs.Count; i++)
            {
                if (staticDocs[i].npcId == "NPC_ACCOUNTANT" || staticDocs[i].sourceId == "E004")
                {
                    candidates.Add(new RetrievalCandidate { document = staticDocs[i], combinedScore = 1f });
                }
            }

            // Inject a cross-save memory (SAVE_B) and an authorized memory (SAVE_A)
            candidates.Add(new RetrievalCandidate
            {
                document = new RAGDocument
                {
                    documentId = "MEM_SAVE_A",
                    caseId = case001.Id,
                    saveGameId = "SAVE_A",
                    npcId = "NPC_ACCOUNTANT",
                    documentType = RAGDocumentType.Memory,
                    content = "Player asked about family in SAVE_A."
                }
            });
            candidates.Add(new RetrievalCandidate
            {
                document = new RAGDocument
                {
                    documentId = "MEM_SAVE_B",
                    caseId = case001.Id,
                    saveGameId = "SAVE_B",
                    npcId = "NPC_ACCOUNTANT",
                    documentType = RAGDocumentType.Memory,
                    content = "Secret from SAVE_B."
                }
            });

            // Inject forged F011 candidate for Accountant (must NEVER pass)
            candidates.Add(new RetrievalCandidate
            {
                document = new RAGDocument
                {
                    documentId = "FORGED_ACC_F011",
                    caseId = case001.Id,
                    npcId = "NPC_ACCOUNTANT",
                    factId = "F011",
                    knowledgeEntryId = "F011",
                    disclosureEntryId = "FORGED",
                    documentType = RAGDocumentType.CaseKnowledge,
                    disclosureLevel = DisclosureLevel.Full,
                    content = "Password is 123456"
                }
            });

            var caseState = CaseState.CreateFromCase(case001, "SAVE_A");
            NPCState accState = caseState.NPCStates["NPC_ACCOUNTANT"];
            var gate = new DisclosureEngine(repo);

            // Stage 1: Initial Trust=15, D004 not accepted, E004 not collected -> CoverStory authorized, F007 locked, E004 denied, SAVE_B denied
            var ctx1 = new RuleContext(caseState, accState);
            AuthorizedContext auth1 = gate.Authorize(candidates, ctx1);

            Assert.IsTrue(auth1.authorizedCoverStories.Contains("I only handle standard routine bookkeeping."));
            Assert.IsFalse(auth1.allowedClaims.Exists(c => c.factId == "F007"));
            Assert.IsFalse(auth1.allowedClaims.Exists(c => c.factId == "F011"));
            Assert.IsFalse(auth1.allowedClaims.Exists(c => c.claimId.Contains("E004")));
            Assert.IsTrue(auth1.authorizedMemorySnippets.Contains("Player asked about family in SAVE_A."));
            Assert.IsFalse(auth1.authorizedMemorySnippets.Contains("Secret from SAVE_B."));
            Assert.IsTrue(auth1.deniedDocumentIds.Contains("FORGED_ACC_F011"));
            Assert.IsTrue(auth1.deniedDocumentIds.Contains("MEM_SAVE_B"));

            // Stage 2: Trust=40 -> F007 Hint unlocked, Full still locked
            accState.SetTrust(40f);
            AuthorizedContext auth2 = gate.Authorize(candidates, new RuleContext(caseState, accState));
            AllowedClaim f007Hint = auth2.allowedClaims.Find(c => c.factId == "F007");
            Assert.IsNotNull(f007Hint);
            Assert.AreEqual(DisclosureLevel.Hint, f007Hint.disclosureLevel);

            // Stage 3: Trust=60 + D004 Accepted + E004 collected (not yet F010 discovered)
            accState.SetTrust(60f);
            caseState.DealStates["D004"].Accept(0);
            caseState.CollectEvidence("E004");
            AuthorizedContext auth3 = gate.Authorize(candidates, new RuleContext(caseState, accState));

            // F007 must supersede Hint with Full (single claim for F007)
            List<AllowedClaim> f007Claims = auth3.allowedClaims.FindAll(c => c.factId == "F007");
            Assert.AreEqual(1, f007Claims.Count);
            Assert.AreEqual(DisclosureLevel.Full, f007Claims[0].disclosureLevel);

            // E004 STAGE_UNIDENTIFIED allowed, STAGE_IDENTIFIED denied until F010 discovered
            Assert.IsTrue(auth3.allowedClaims.Exists(c => c.claimId == "CASE_001_EVIDENCE_E004_STAGE_UNIDENTIFIED"));
            Assert.IsFalse(auth3.allowedClaims.Exists(c => c.claimId == "CASE_001_EVIDENCE_E004_STAGE_IDENTIFIED"));

            // Forged F011 still denied even at Fear=100, Trust=100
            accState.SetFear(100f);
            accState.SetTrust(100f);
            AuthorizedContext authMax = gate.Authorize(candidates, new RuleContext(caseState, accState));
            Assert.IsFalse(authMax.allowedClaims.Exists(c => c.factId == "F011"));
        }

        [Test]
        public void ActorContextBuilder_AssemblesAuthorizedContextWithinBudgetWithoutLeakingPrivateFields()
        {
            GenerationReport gen = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            var repo = new CaseDataRepository(gen.CaseAsset);
            NPCProfileSO bodyguard = repo.GetNPC("NPC_BODYGUARD");
            var caseState = CaseState.CreateFromCase(gen.CaseAsset);
            NPCState bgState = caseState.NPCStates["NPC_BODYGUARD"];
            bgState.SetFear(55f);
            bgState.SetTrust(10f);

            var auth = new AuthorizedContext
            {
                npcId = bodyguard.Id,
                authorizedCoverStories = new List<string> { "I have nothing to do with the boss's business." },
                authorizedMemorySnippets = new List<string> { "Last turn the detective mentioned the photograph." }
            };

            var decision = new DirectorDecision
            {
                selectedStrategy = DialogueStrategy.Deny,
                derivedEmotion = "nervous"
            };

            var session = new InterrogationSessionState
            {
                NPCId = bodyguard.Id,
                RecentTurns = new List<SessionTurnSummary>
                {
                    new SessionTurnSummary { TurnId = 1, PlayerMessage = "What were you doing at the warehouse?", NPCReply = "I wasn't involved." }
                }
            };

            var builder = new ActorContextBuilder(contextTokenBudget: 512);
            ActorContext ctx = builder.Build(bodyguard, bgState, auth, decision, session, "Where is the next transaction?");

            Assert.AreEqual("NPC_BODYGUARD", ctx.npc.npcId);
            Assert.AreEqual(55f, ctx.psychology.fear);
            Assert.AreEqual(10f, ctx.psychology.trust);
            Assert.AreEqual(DialogueStrategy.Deny, ctx.strategy);
            Assert.AreEqual("nervous", ctx.emotion);
            Assert.AreEqual("I have nothing to do with the boss's business.", ctx.authorizedCoverStory);
            Assert.AreEqual(1, ctx.relevantMemories.Count);
            Assert.AreEqual(1, ctx.recentConversation.Count);

            // Private background and vulnerabilities must not be leaked into ActorContext JSON
            string serialized = JsonUtility.ToJson(ctx);
            Assert.IsFalse(serialized.Contains("VUL_BODYGUARD_AFFAIR"));
            Assert.IsFalse(serialized.Contains("Trusted bodyguard"));
        }
    }
}
