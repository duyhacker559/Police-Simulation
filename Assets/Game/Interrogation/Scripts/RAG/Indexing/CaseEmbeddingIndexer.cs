using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PoliceInterrogation
{
    public sealed class EmbeddingIndexResult
    {
        public int TotalDocuments;
        public int CacheHits;
        public int NewlyEmbedded;
        public readonly List<RAGDocument> Documents = new List<RAGDocument>();
        public readonly Dictionary<string, float[]> VectorsByDocumentId = new Dictionary<string, float[]>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Coordinates RAGDocumentBuilder, IEmbeddingCache, and IBatchEmbeddingProvider to build
    /// or incrementally refresh embeddings for a CaseDefinitionSO.
    /// </summary>
    public sealed class CaseEmbeddingIndexer
    {
        private readonly IRAGDocumentBuilder _documentBuilder;
        private readonly IBatchEmbeddingProvider _embeddingProvider;
        private readonly IEmbeddingCache _cache;
        private readonly string _modelId;
        private readonly int _indexVersion;
        private readonly bool _useCache;

        public CaseEmbeddingIndexer(
            IRAGDocumentBuilder documentBuilder,
            IBatchEmbeddingProvider embeddingProvider,
            IEmbeddingCache cache,
            AISettingsSO aiSettings)
        {
            _documentBuilder = documentBuilder ?? throw new ArgumentNullException(nameof(documentBuilder));
            _embeddingProvider = embeddingProvider ?? throw new ArgumentNullException(nameof(embeddingProvider));
            _cache = cache;

            _modelId = aiSettings?.embedding != null ? aiSettings.embedding.embeddingModelId : string.Empty;
            _indexVersion = aiSettings?.rag != null ? aiSettings.rag.indexVersion : 1;
            _useCache = _cache != null && (aiSettings?.embedding == null || aiSettings.embedding.enableCache);
        }

        public async Task<EmbeddingIndexResult> BuildOrUpdateIndexAsync(
            CaseDefinitionSO caseDefinition,
            CancellationToken cancellationToken)
        {
            if (caseDefinition == null) throw new ArgumentNullException(nameof(caseDefinition));

            IReadOnlyList<RAGDocument> docs = _documentBuilder.Build(caseDefinition);
            var result = new EmbeddingIndexResult
            {
                TotalDocuments = docs.Count
            };
            result.Documents.AddRange(docs);

            if (_useCache)
            {
                _cache.Load();
            }

            var pendingDocs = new List<RAGDocument>();
            var pendingTexts = new List<string>();

            for (int i = 0; i < docs.Count; i++)
            {
                RAGDocument doc = docs[i];
                if (doc == null || string.IsNullOrWhiteSpace(doc.documentId)) continue;

                if (_useCache && _cache.TryGet(doc.documentId, doc.contentHash, _modelId, _indexVersion, out float[] cachedVec))
                {
                    result.VectorsByDocumentId[doc.documentId] = cachedVec;
                    result.CacheHits++;
                }
                else
                {
                    string textToEmbed = !string.IsNullOrWhiteSpace(doc.searchText) ? doc.searchText : doc.content;
                    if (string.IsNullOrWhiteSpace(textToEmbed)) continue;
                    pendingDocs.Add(doc);
                    pendingTexts.Add(textToEmbed);
                }
            }

            if (pendingTexts.Count > 0)
            {
                IReadOnlyList<float[]> vectors = await _embeddingProvider
                    .EmbedBatchAsync(pendingTexts, cancellationToken)
                    .ConfigureAwait(false);

                for (int i = 0; i < pendingDocs.Count; i++)
                {
                    RAGDocument doc = pendingDocs[i];
                    float[] vec = vectors[i];
                    result.VectorsByDocumentId[doc.documentId] = vec;
                    result.NewlyEmbedded++;

                    if (_useCache)
                    {
                        _cache.Upsert(new EmbeddingRecord
                        {
                            documentId = doc.documentId,
                            contentHash = doc.contentHash,
                            modelId = _modelId,
                            indexVersion = _indexVersion,
                            vector = vec
                        });
                    }
                }

                if (_useCache)
                {
                    _cache.Save();
                }
            }

            return result;
        }
    }
}
