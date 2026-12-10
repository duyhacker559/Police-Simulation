using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PoliceInterrogation
{
    public interface IRAGDocumentBuilder
    {
        IReadOnlyList<RAGDocument> Build(CaseDefinitionSO caseDefinition);
    }

    public interface IEmbeddingProvider
    {
        Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken);
    }

    public interface IBatchEmbeddingProvider : IEmbeddingProvider
    {
        Task<IReadOnlyList<float[]>> EmbedBatchAsync(
            IReadOnlyList<string> texts,
            CancellationToken cancellationToken);
    }

    public interface IEmbeddingCache
    {
        int Count { get; }
        bool TryGet(string documentId, string contentHash, string modelId, int indexVersion, out float[] vector);
        void Upsert(EmbeddingRecord record);
        void UpsertRange(IEnumerable<EmbeddingRecord> records);
        void Clear();
        void Load();
        void Save();
    }

    public interface IRAGService
    {
        Task<IReadOnlyList<RetrievalCandidate>> RetrieveAsync(
            RetrievalQuery query,
            CancellationToken cancellationToken);
    }

    public interface IDisclosureEngine
    {
        AuthorizedContext Authorize(
            IReadOnlyList<RetrievalCandidate> candidates,
            RuleContext context);
    }

    [Serializable]
    public struct ScoredDocument
    {
        public RAGDocument document;
        public float score;
    }

    public interface IVectorStore
    {
        int Count { get; }
        void Upsert(RAGDocument document, float[] normalizedVector);
        void UpsertStaticIndex(EmbeddingIndexResult indexResult);
        void Clear();
        void ClearDynamicMemories(string saveGameId = null);
        IReadOnlyList<RAGDocument> GetScopedDocuments(RetrievalQuery query);
        IReadOnlyList<ScoredDocument> SearchSemantic(float[] normalizedQueryVector, RetrievalQuery query, int topK);
    }

    [Serializable]
    public class RetrievalQuery
    {
        public string caseId;
        public string saveGameId;
        public string npcId;
        public string queryText;
        public string[] keywordHints;
        public int semanticTopK = 20;
        public int keywordTopK = 20;
        public bool includeMemories = true;
    }

    [Serializable]
    public class RetrievalCandidate
    {
        public RAGDocument document;
        public float semanticScore;
        public float keywordScore;
        public float combinedScore;
    }

    [Serializable]
    public class EmbeddingRecord
    {
        public string documentId;
        public string contentHash;
        public string modelId;
        public int indexVersion;
        public float[] vector;
    }

    [Serializable]
    public class AllowedClaim
    {
        public string claimId;
        public string factId;
        public DisclosureLevel disclosureLevel;
        public TruthStatus truthStatus;
        public string content;
    }

    [Serializable]
    public class AuthorizedContext
    {
        public string npcId;
        public List<AllowedClaim> allowedClaims = new List<AllowedClaim>();
        public List<string> authorizedCoverStories = new List<string>();
        public List<string> authorizedMemorySnippets = new List<string>();
        public List<string> deniedDocumentIds = new List<string>();
    }
}
