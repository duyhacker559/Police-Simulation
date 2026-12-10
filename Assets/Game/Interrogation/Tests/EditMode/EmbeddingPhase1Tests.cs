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
    public class EmbeddingPhase1Tests
    {
        private sealed class FakeHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _responder;
            public int CallCount { get; private set; }
            public readonly List<string> CapturedBodies = new List<string>();

            public FakeHttpMessageHandler(Func<HttpRequestMessage, int, HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                CallCount++;
                if (request.Content != null)
                {
                    CapturedBodies.Add(await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
                return _responder(request, CallCount);
            }
        }

        [Serializable]
        private class ReqProbe
        {
            public string model = null;
            public string[] input = null;
        }

        private string _tempCachePath;
        private AISettingsSO _tempAiSettings;

        [SetUp]
        public void SetUp()
        {
            _tempCachePath = Path.Combine(Path.GetTempPath(), $"interrogation_cache_test_{Guid.NewGuid():N}.json");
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
        public void VectorMath_NormalizesAndComputesDotProduct()
        {
            float[] norm = VectorMath.NormalizeL2(new[] { 3f, 4f });
            Assert.AreEqual(0.6f, norm[0], 1e-5f);
            Assert.AreEqual(0.8f, norm[1], 1e-5f);
            Assert.AreEqual(1f, VectorMath.Dot(norm, norm), 1e-5f);
        }

        [Test]
        public void LMStudioEmbeddingProvider_BatchesSortsNormalizesAndValidatesDimensions()
        {
            var settings = new EmbeddingSettingsData
            {
                apiBaseUrl = "http://localhost:1234/v1/",
                embeddingModelId = "BGE-M3",
                expectedDimension = 3,
                batchSize = 2
            };

            var handler = new FakeHttpMessageHandler((req, call) =>
            {
                Assert.AreEqual("http://localhost:1234/v1/embeddings", req.RequestUri.ToString());
                string json = req.Content.ReadAsStringAsync().Result;
                ReqProbe parsed = JsonUtility.FromJson<ReqProbe>(json);
                Assert.AreEqual("BGE-M3", parsed.model);

                // Return out-of-order indices to verify deterministic sorting.
                string resp = parsed.input.Length == 2
                    ? "{\"data\":[{\"index\":1,\"embedding\":[0,3,4]},{\"index\":0,\"embedding\":[3,4,0]}]}"
                    : "{\"data\":[{\"index\":0,\"embedding\":[1,0,0]}]}";

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(resp, Encoding.UTF8, "application/json")
                };
            });

            using (var provider = new LMStudioEmbeddingProvider(settings, 10f, handler))
            {
                IReadOnlyList<float[]> vectors = provider.EmbedBatchAsync(
                    new[] { "safe", "camera", "warehouse" },
                    CancellationToken.None).GetAwaiter().GetResult();

                Assert.AreEqual(2, handler.CallCount);
                Assert.AreEqual(3, vectors.Count);
                Assert.AreEqual(0.6f, vectors[0][0], 1e-5f);
                Assert.AreEqual(0.8f, vectors[0][1], 1e-5f);
                Assert.AreEqual(0.6f, vectors[1][1], 1e-5f);
                Assert.AreEqual(0.8f, vectors[1][2], 1e-5f);
                Assert.AreEqual(1f, vectors[2][0], 1e-5f);
            }
        }

        [Test]
        public void LMStudioEmbeddingProvider_ThrowsOnDimensionMismatchOrHttpError()
        {
            var settings = new EmbeddingSettingsData
            {
                apiBaseUrl = "http://localhost:1234/v1",
                embeddingModelId = "BGE-M3",
                expectedDimension = 1024,
                batchSize = 16
            };

            var wrongDimHandler = new FakeHttpMessageHandler((_, __) => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"data\":[{\"index\":0,\"embedding\":[1,2,3]}]}", Encoding.UTF8, "application/json")
            });

            using (var provider = new LMStudioEmbeddingProvider(settings, 10f, wrongDimHandler))
            {
                Assert.Throws<InvalidOperationException>(() =>
                    provider.EmbedAsync("test", CancellationToken.None).GetAwaiter().GetResult());
            }

            var errorHandler = new FakeHttpMessageHandler((_, __) => new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("model not loaded", Encoding.UTF8, "text/plain")
            });

            using (var provider = new LMStudioEmbeddingProvider(settings, 10f, errorHandler))
            {
                Assert.Throws<InvalidOperationException>(() =>
                    provider.EmbedAsync("test", CancellationToken.None).GetAwaiter().GetResult());
            }
        }

        [Test]
        public void JsonEmbeddingCache_PersistsAndInvalidatesByHashModelAndVersion()
        {
            var cache = new JsonEmbeddingCache(_tempCachePath);
            cache.Upsert(new EmbeddingRecord
            {
                documentId = "DOC_1",
                contentHash = "HASH_A",
                modelId = "BGE-M3",
                indexVersion = 1,
                vector = new[] { 0.6f, 0.8f }
            });
            cache.Save();

            var reloaded = new JsonEmbeddingCache(_tempCachePath);
            reloaded.Load();
            Assert.AreEqual(1, reloaded.Count);
            Assert.IsTrue(reloaded.TryGet("DOC_1", "HASH_A", "BGE-M3", 1, out float[] vec));
            Assert.AreEqual(0.6f, vec[0], 1e-5f);

            // Invalidations
            Assert.IsFalse(reloaded.TryGet("DOC_1", "HASH_B", "BGE-M3", 1, out _));
            Assert.IsFalse(reloaded.TryGet("DOC_1", "HASH_A", "OTHER-MODEL", 1, out _));
            Assert.IsFalse(reloaded.TryGet("DOC_1", "HASH_A", "BGE-M3", 2, out _));
        }

        [Test]
        public void CaseEmbeddingIndexer_CachesCase001AndIgnoresRuntimePsychologyChanges()
        {
            GenerationReport gen = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            CaseDefinitionSO case001 = gen.CaseAsset;

            int dim = 4;
            var testSettings = new EmbeddingSettingsData
            {
                apiBaseUrl = "http://localhost:1234/v1",
                embeddingModelId = "BGE-M3",
                expectedDimension = dim,
                batchSize = 10,
                enableCache = true
            };
            _tempAiSettings = ScriptableObject.CreateInstance<AISettingsSO>();
            _tempAiSettings.embedding = testSettings;

            var handler = new FakeHttpMessageHandler((req, _) =>
            {
                string json = req.Content.ReadAsStringAsync().Result;
                ReqProbe parsed = JsonUtility.FromJson<ReqProbe>(json);
                var items = new List<string>(parsed.input.Length);
                for (int i = 0; i < parsed.input.Length; i++)
                {
                    items.Add($"{{\"index\":{i},\"embedding\":[1,{(i + 1) % 3},0.5,0.25]}}");
                }
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"data\":[" + string.Join(",", items) + "]}", Encoding.UTF8, "application/json")
                };
            });

            var cache = new JsonEmbeddingCache(_tempCachePath);
            using (var provider = new LMStudioEmbeddingProvider(testSettings, 10f, handler))
            {
                var indexer = new CaseEmbeddingIndexer(new RAGDocumentBuilder(), provider, cache, _tempAiSettings);
                EmbeddingIndexResult firstRun = indexer.BuildOrUpdateIndexAsync(case001, CancellationToken.None).GetAwaiter().GetResult();

                Assert.Greater(firstRun.TotalDocuments, 0);
                Assert.AreEqual(0, firstRun.CacheHits);
                Assert.AreEqual(firstRun.TotalDocuments, firstRun.NewlyEmbedded);
                int callsAfterFirst = handler.CallCount;
                Assert.Greater(callsAfterFirst, 0);

                // Runtime Fear/Trust mutation must not trigger re-embedding.
                CaseState runtimeCase = CaseState.CreateFromCase(case001);
                runtimeCase.NPCStates["NPC_ACCOUNTANT"].SetFear(100f);
                runtimeCase.NPCStates["NPC_ACCOUNTANT"].SetTrust(100f);

                EmbeddingIndexResult secondRun = indexer.BuildOrUpdateIndexAsync(case001, CancellationToken.None).GetAwaiter().GetResult();
                Assert.AreEqual(firstRun.TotalDocuments, secondRun.TotalDocuments);
                Assert.AreEqual(firstRun.TotalDocuments, secondRun.CacheHits);
                Assert.AreEqual(0, secondRun.NewlyEmbedded);
                Assert.AreEqual(callsAfterFirst, handler.CallCount);
            }
        }
    }
}
