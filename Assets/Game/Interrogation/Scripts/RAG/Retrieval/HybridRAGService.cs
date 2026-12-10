using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PoliceInterrogation
{
    /// <summary>
    /// State-aware Hybrid RAG service combining dense semantic retrieval (BGE-M3)
    /// and Vietnamese-normalized keyword retrieval (BM25 + exact phrase boost) via Reciprocal Rank Fusion (RRF).
    /// Returns RetrievalCandidate items that MUST pass through IDisclosureEngine before reaching the LLM.
    /// </summary>
    public sealed class HybridRAGService : IRAGService
    {
        private sealed class FusionAccumulator
        {
            public RAGDocument Document;
            public float SemanticScore;
            public float KeywordScore;
            public float CombinedScore;
        }

        private readonly IVectorStore _vectorStore;
        private readonly IEmbeddingProvider _embeddingProvider;
        private readonly VietnameseKeywordMatcher _keywordMatcher;
        private readonly RAGSettingsData _settings;
        private readonly bool _fallbackToKeywordOnEmbeddingError;

        public HybridRAGService(
            IVectorStore vectorStore,
            IEmbeddingProvider embeddingProvider,
            RAGSettingsData settings = null,
            VietnameseKeywordMatcher keywordMatcher = null,
            bool fallbackToKeywordOnEmbeddingError = true)
        {
            _vectorStore = vectorStore ?? throw new ArgumentNullException(nameof(vectorStore));
            _embeddingProvider = embeddingProvider;
            _settings = settings ?? new RAGSettingsData();
            _keywordMatcher = keywordMatcher ?? new VietnameseKeywordMatcher();
            _fallbackToKeywordOnEmbeddingError = fallbackToKeywordOnEmbeddingError;
        }

        public async Task<IReadOnlyList<RetrievalCandidate>> RetrieveAsync(
            RetrievalQuery query,
            CancellationToken cancellationToken)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));

            int semTopK = query.semanticTopK > 0 ? query.semanticTopK : Math.Max(1, _settings.semanticTopK);
            int kwTopK = query.keywordTopK > 0 ? query.keywordTopK : Math.Max(1, _settings.keywordTopK);

            string expandedQuery = BuildExpandedQuery(query.queryText, query.keywordHints);
            IReadOnlyList<ScoredDocument> semanticHits = Array.Empty<ScoredDocument>();

            if (_embeddingProvider != null && !string.IsNullOrWhiteSpace(expandedQuery))
            {
                try
                {
                    float[] rawQueryVec = await _embeddingProvider
                        .EmbedAsync(expandedQuery, cancellationToken)
                        .ConfigureAwait(false);

                    if (rawQueryVec != null && rawQueryVec.Length > 0)
                    {
                        float[] normQueryVec = VectorMath.NormalizeL2(rawQueryVec);
                        semanticHits = _vectorStore.SearchSemantic(normQueryVec, query, semTopK);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch when (_fallbackToKeywordOnEmbeddingError)
                {
                    semanticHits = Array.Empty<ScoredDocument>();
                }
            }

            IReadOnlyList<RAGDocument> scopedDocs = _vectorStore.GetScopedDocuments(query);
            IReadOnlyList<ScoredDocument> keywordHits = _keywordMatcher.Search(
                scopedDocs,
                query.queryText,
                query.keywordHints,
                kwTopK);

            return FuseWithRrf(semanticHits, keywordHits);
        }

        private IReadOnlyList<RetrievalCandidate> FuseWithRrf(
            IReadOnlyList<ScoredDocument> semanticHits,
            IReadOnlyList<ScoredDocument> keywordHits)
        {
            int k = Math.Max(1, _settings.rrfK);
            float wSem = Math.Max(0f, _settings.semanticWeight);
            float wKw = Math.Max(0f, _settings.keywordWeight);

            var merged = new Dictionary<string, FusionAccumulator>(StringComparer.Ordinal);

            if (semanticHits != null)
            {
                for (int i = 0; i < semanticHits.Count; i++)
                {
                    RAGDocument doc = semanticHits[i].document;
                    if (doc == null || string.IsNullOrWhiteSpace(doc.documentId)) continue;

                    if (!merged.TryGetValue(doc.documentId, out FusionAccumulator acc))
                    {
                        acc = new FusionAccumulator { Document = doc };
                        merged[doc.documentId] = acc;
                    }

                    int rank = i + 1;
                    acc.SemanticScore = semanticHits[i].score;
                    acc.CombinedScore += wSem * (1f / (k + rank));
                }
            }

            if (keywordHits != null)
            {
                for (int i = 0; i < keywordHits.Count; i++)
                {
                    RAGDocument doc = keywordHits[i].document;
                    if (doc == null || string.IsNullOrWhiteSpace(doc.documentId)) continue;

                    if (!merged.TryGetValue(doc.documentId, out FusionAccumulator acc))
                    {
                        acc = new FusionAccumulator { Document = doc };
                        merged[doc.documentId] = acc;
                    }

                    int rank = i + 1;
                    acc.KeywordScore = keywordHits[i].score;
                    acc.CombinedScore += wKw * (1f / (k + rank));
                }
            }

            var candidates = new List<RetrievalCandidate>(merged.Count);
            foreach (FusionAccumulator acc in merged.Values)
            {
                candidates.Add(new RetrievalCandidate
                {
                    document = acc.Document,
                    semanticScore = acc.SemanticScore,
                    keywordScore = acc.KeywordScore,
                    combinedScore = acc.CombinedScore
                });
            }

            candidates.Sort((a, b) =>
            {
                int cmp = b.combinedScore.CompareTo(a.combinedScore);
                if (cmp != 0) return cmp;
                cmp = b.document.importance.CompareTo(a.document.importance);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.document.documentId, b.document.documentId);
            });

            // Keep an expanded pre-authorization candidate pool per bucket so locked secrets
            // never displace authorized hints/cover stories before IDisclosureEngine evaluates them.
            int casePoolLimit = Math.Max(15, _settings.maxCaseDocuments * 3);
            int memoryPoolLimit = Math.Max(8, _settings.maxMemoryDocuments * 2);

            var bounded = new List<RetrievalCandidate>(candidates.Count);
            int caseCount = 0;
            int memoryCount = 0;

            for (int i = 0; i < candidates.Count; i++)
            {
                RetrievalCandidate c = candidates[i];
                bool isMemory = c.document.documentType == RAGDocumentType.Memory ||
                                c.document.documentType == RAGDocumentType.Testimony;

                if (isMemory)
                {
                    if (memoryCount >= memoryPoolLimit) continue;
                    memoryCount++;
                }
                else
                {
                    if (caseCount >= casePoolLimit) continue;
                    caseCount++;
                }

                bounded.Add(c);
            }

            return bounded;
        }

        private static string BuildExpandedQuery(string queryText, string[] keywordHints)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(queryText)) parts.Add(queryText.Trim());

            if (keywordHints != null)
            {
                for (int i = 0; i < keywordHints.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(keywordHints[i]))
                    {
                        parts.Add(keywordHints[i].Trim());
                    }
                }
            }

            return string.Join(" ", parts);
        }
    }
}
