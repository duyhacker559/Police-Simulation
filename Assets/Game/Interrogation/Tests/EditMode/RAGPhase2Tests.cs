using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PoliceInterrogation.Editor;
using NUnit.Framework;
using UnityEngine;

namespace PoliceInterrogation.Tests
{
    public class RAGPhase2Tests
    {
        private sealed class DeterministicVectorHandler : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                ReqProbe parsed = JsonUtility.FromJson<ReqProbe>(body);

                var items = new List<string>(parsed.input.Length);
                for (int i = 0; i < parsed.input.Length; i++)
                {
                    string folded = VietnameseKeywordMatcher.Fold(parsed.input[i]);
                    float vSafe = folded.Contains("ket sat") || folded.Contains("mat khau") ? 1f : 0.1f;
                    float vCam = folded.Contains("camera") || folded.Contains("nha kho") ? 1f : 0.1f;
                    float vDrug = folded.Contains("ma tuy") || folded.Contains("dealer") ? 1f : 0.1f;
                    items.Add($"{{\"index\":{i},\"embedding\":[{vSafe},{vCam},{vDrug},0.2]}}");
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"data\":[" + string.Join(",", items) + "]}", Encoding.UTF8, "application/json")
                };
            }

            [Serializable]
            private class ReqProbe
            {
                public string model = null;
                public string[] input = null;
            }
        }

        private string _tempCachePath;
        private AISettingsSO _tempAiSettings;

        [SetUp]
        public void SetUp()
        {
            _tempCachePath = Path.Combine(Path.GetTempPath(), $"interrogation_p2_cache_{Guid.NewGuid():N}.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (_tempAiSettings != null)
            {
                UnityEngine.Object.DestroyImmediate(_tempAiSettings);
                _tempAiSettings = null;
            }
            if (!string.IsNullOrEmpty(_tempCachePath) && File.Exists(_tempCachePath))
            {
                File.Delete(_tempCachePath);
            }
        }

        [Test]
        public void VietnameseKeywordMatcher_FoldsDiacriticsAndRanksExactMatchesHighest()
        {
            Assert.AreEqual("dia diem ket sat o dau", VietnameseKeywordMatcher.Fold("Địa điểm KÉT SẮT ở đâu?!"));

            var docs = new List<RAGDocument>
            {
                new RAGDocument
                {
                    documentId = "DOC_CAMERA",
                    searchText = "Warehouse equipped with security camera system",
                    keywords = new[] { "camera", "warehouse" },
                    importance = 0.8f
                },
                new RAGDocument
                {
                    documentId = "DOC_SAFE",
                    searchText = "The boss keeps a private safe in his office",
                    keywords = new[] { "safe", "office" },
                    importance = 0.9f
                }
            };

            var matcher = new VietnameseKeywordMatcher();
            // Query must rank DOC_SAFE #1.
            IReadOnlyList<ScoredDocument> hits = matcher.Search(docs, "where is the safe", null, 5);
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual("DOC_SAFE", hits[0].document.documentId);
        }

        [Test]
        public void InMemoryVectorStore_EnforcesCaseNpcAndSaveIsolation()
        {
            var store = new InMemoryVectorStore();

            // Accountant doc
            store.Upsert(new RAGDocument
            {
                documentId = "CASE_001_ACC_F007",
                caseId = "CASE_001",
                npcId = "NPC_ACCOUNTANT",
                documentType = RAGDocumentType.CaseKnowledge,
                content = "Office safe",
                searchText = "office safe"
            }, VectorMath.NormalizeL2(new[] { 1f, 0f, 0f }));

            // Wife secret doc (must never appear for Accountant)
            store.Upsert(new RAGDocument
            {
                documentId = "CASE_001_WIFE_F011",
                caseId = "CASE_001",
                npcId = "NPC_WIFE",
                documentType = RAGDocumentType.CaseKnowledge,
                content = "Safe password",
                searchText = "safe password"
            }, VectorMath.NormalizeL2(new[] { 1f, 0f, 0f }));

            // Shared evidence observation (npcId = "")
            store.Upsert(new RAGDocument
            {
                documentId = "CASE_001_EV_E004",
                caseId = "CASE_001",
                npcId = string.Empty,
                documentType = RAGDocumentType.EvidenceObservation,
                content = "Intimate affair photo",
                searchText = "intimate affair photo"
            }, VectorMath.NormalizeL2(new[] { 0.8f, 0.2f, 0f }));

            // Save A and Save B memories for Accountant
            store.UpsertMemory(new MemoryRecord
            {
                MemoryId = "M_A",
                SaveGameId = "SAVE_A",
                CaseId = "CASE_001",
                NPCId = "NPC_ACCOUNTANT",
                Content = "Player promised family protection in Save A",
                TruthStatus = TruthStatus.Canonical
            }, VectorMath.NormalizeL2(new[] { 0.9f, 0.1f, 0f }));

            store.UpsertMemory(new MemoryRecord
            {
                MemoryId = "M_B",
                SaveGameId = "SAVE_B",
                CaseId = "CASE_001",
                NPCId = "NPC_ACCOUNTANT",
                Content = "Private memory from Save B",
                TruthStatus = TruthStatus.Canonical
            }, VectorMath.NormalizeL2(new[] { 0.95f, 0.05f, 0f }));

            var querySaveA = new RetrievalQuery
            {
                caseId = "CASE_001",
                saveGameId = "SAVE_A",
                npcId = "NPC_ACCOUNTANT",
                queryText = "safe",
                includeMemories = true
            };

            IReadOnlyList<ScoredDocument> semResults = store.SearchSemantic(
                VectorMath.NormalizeL2(new[] { 1f, 0f, 0f }),
                querySaveA,
                10);

            var returnedIds = new HashSet<string>();
            for (int i = 0; i < semResults.Count; i++) returnedIds.Add(semResults[i].document.documentId);

            Assert.IsTrue(returnedIds.Contains("CASE_001_ACC_F007"));
            Assert.IsTrue(returnedIds.Contains("CASE_001_EV_E004"));
            Assert.IsTrue(returnedIds.Contains("MEM_SAVE_A_CASE_001_NPC_ACCOUNTANT_M_A"));
            Assert.IsFalse(returnedIds.Contains("CASE_001_WIFE_F011"), "Wife documents must be isolated from Accountant queries.");
            Assert.IsFalse(returnedIds.Contains("MEM_SAVE_B_CASE_001_NPC_ACCOUNTANT_M_B"), "Save B memories must never leak into Save A.");

            // Disabling includeMemories hides Save A memory as well
            querySaveA.includeMemories = false;
            IReadOnlyList<ScoredDocument> noMem = store.SearchSemantic(VectorMath.NormalizeL2(new[] { 1f, 0f, 0f }), querySaveA, 10);
            Assert.AreEqual(2, noMem.Count);

            // ClearDynamicMemories("SAVE_A") removes only Save A memories, keeping static docs & Save B
            store.ClearDynamicMemories("SAVE_A");
            Assert.AreEqual(4, store.Count);
        }

        [Test]
        public void IndexerToVectorStore_EndToEndCase001SemanticAndKeywordSearch()
        {
            GenerationReport gen = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            CaseDefinitionSO case001 = gen.CaseAsset;

            var embSettings = new EmbeddingSettingsData
            {
                apiBaseUrl = "http://localhost:1234/v1",
                embeddingModelId = "BGE-M3",
                expectedDimension = 4,
                batchSize = 16,
                enableCache = true
            };
            _tempAiSettings = ScriptableObject.CreateInstance<AISettingsSO>();
            _tempAiSettings.embedding = embSettings;

            var cache = new JsonEmbeddingCache(_tempCachePath);
            using (var handler = new DeterministicVectorHandler())
            using (var provider = new LMStudioEmbeddingProvider(embSettings, 10f, handler))
            {
                var indexer = new CaseEmbeddingIndexer(new RAGDocumentBuilder(), provider, cache, _tempAiSettings);
                EmbeddingIndexResult indexed = indexer.BuildOrUpdateIndexAsync(case001, CancellationToken.None).GetAwaiter().GetResult();

                var store = new InMemoryVectorStore();
                store.UpsertStaticIndex(indexed);
                Assert.AreEqual(indexed.TotalDocuments, store.Count);

                float[] queryVec = provider.EmbedAsync("where does the boss keep the safe", CancellationToken.None).GetAwaiter().GetResult();
                var query = new RetrievalQuery
                {
                    caseId = "CASE_001",
                    npcId = "NPC_ACCOUNTANT",
                    queryText = "where does the boss keep the safe",
                    keywordHints = new[] { "safe" }
                };

                IReadOnlyList<ScoredDocument> semanticTop = store.SearchSemantic(queryVec, query, 5);
                IReadOnlyList<ScoredDocument> keywordTop = store.SearchKeyword(query, 5);

                Assert.Greater(semanticTop.Count, 0);
                Assert.Greater(keywordTop.Count, 0);
                Assert.AreEqual("NPC_ACCOUNTANT", string.IsNullOrEmpty(keywordTop[0].document.npcId) ? "NPC_ACCOUNTANT" : keywordTop[0].document.npcId);
            }
        }
    }
}
