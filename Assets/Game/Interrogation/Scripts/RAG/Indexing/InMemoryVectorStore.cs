using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    /// <summary>
    /// Fast in-memory vector and keyword index storing normalized embeddings for static case documents
    /// and runtime NPC memories, strictly scoped by caseId, npcId, and saveGameId.
    /// </summary>
    public sealed class InMemoryVectorStore : IVectorStore
    {
        private sealed class StoredEntry
        {
            public RAGDocument Document;
            public float[] Vector;
            public bool IsDynamicMemory;
        }

        private readonly Dictionary<string, StoredEntry> _entries = new Dictionary<string, StoredEntry>(StringComparer.Ordinal);
        private readonly VietnameseKeywordMatcher _keywordMatcher = new VietnameseKeywordMatcher();

        public int Count => _entries.Count;

        public void Upsert(RAGDocument document, float[] normalizedVector)
        {
            if (document == null || string.IsNullOrWhiteSpace(document.documentId)) return;

            bool isDynamic = document.documentType == RAGDocumentType.Memory ||
                             document.documentType == RAGDocumentType.Testimony;

            _entries[document.documentId] = new StoredEntry
            {
                Document = document,
                Vector = normalizedVector,
                IsDynamicMemory = isDynamic
            };
        }

        public void UpsertStaticIndex(EmbeddingIndexResult indexResult)
        {
            if (indexResult == null || indexResult.Documents == null) return;

            for (int i = 0; i < indexResult.Documents.Count; i++)
            {
                RAGDocument doc = indexResult.Documents[i];
                if (doc == null || string.IsNullOrWhiteSpace(doc.documentId)) continue;

                indexResult.VectorsByDocumentId.TryGetValue(doc.documentId, out float[] vec);
                Upsert(doc, vec);
            }
        }

        public void UpsertMemory(MemoryRecord memory, float[] normalizedVector)
        {
            if (memory == null || string.IsNullOrWhiteSpace(memory.MemoryId)) return;
            string[] keywords = memory.TopicIds != null ? memory.TopicIds.ToArray() : Array.Empty<string>();
            string content = memory.Content ?? string.Empty;

            var doc = new RAGDocument
            {
                documentId = $"MEM_{memory.SaveGameId}_{memory.CaseId}_{memory.NPCId}_{memory.MemoryId}",
                caseId = memory.CaseId ?? string.Empty,
                saveGameId = memory.SaveGameId ?? string.Empty,
                npcId = memory.NPCId ?? string.Empty,
                factId = memory.RelatedFactIds != null && memory.RelatedFactIds.Count > 0 ? memory.RelatedFactIds[0] : string.Empty,
                sourceType = "MEMORY",
                sourceId = memory.MemoryId,
                sourceVersion = 1,
                knowledgeEntryId = string.Empty,
                disclosureEntryId = string.Empty,
                documentType = RAGDocumentType.Memory,
                content = content,
                searchText = keywords.Length > 0 ? $"{content} {string.Join(" ", keywords)}".Trim() : content,
                keywords = keywords,
                disclosureLevel = DisclosureLevel.Full,
                truthStatus = memory.TruthStatus,
                importance = memory.Importance
            };
            doc.contentHash = RAGDocumentBuilder.ComputeContentHash(doc);
            Upsert(doc, normalizedVector);
        }

        public void Clear()
        {
            _entries.Clear();
        }

        public void ClearDynamicMemories(string saveGameId = null)
        {
            var toRemove = new List<string>();
            foreach (KeyValuePair<string, StoredEntry> kvp in _entries)
            {
                if (!kvp.Value.IsDynamicMemory) continue;
                if (string.IsNullOrWhiteSpace(saveGameId) ||
                    string.Equals(kvp.Value.Document.saveGameId, saveGameId, StringComparison.Ordinal))
                {
                    toRemove.Add(kvp.Key);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                _entries.Remove(toRemove[i]);
            }
        }

        public IReadOnlyList<RAGDocument> GetScopedDocuments(RetrievalQuery query)
        {
            if (query == null) return Array.Empty<RAGDocument>();

            var scoped = new List<RAGDocument>();
            foreach (StoredEntry entry in _entries.Values)
            {
                if (IsInScope(entry.Document, query))
                {
                    scoped.Add(entry.Document);
                }
            }
            return scoped;
        }

        public IReadOnlyList<ScoredDocument> SearchSemantic(
            float[] normalizedQueryVector,
            RetrievalQuery query,
            int topK)
        {
            if (normalizedQueryVector == null || normalizedQueryVector.Length == 0 || query == null || topK <= 0)
            {
                return Array.Empty<ScoredDocument>();
            }

            var scored = new List<ScoredDocument>();
            foreach (StoredEntry entry in _entries.Values)
            {
                if (entry.Vector == null || entry.Vector.Length != normalizedQueryVector.Length) continue;
                if (!IsInScope(entry.Document, query)) continue;

                float similarity = VectorMath.Dot(normalizedQueryVector, entry.Vector);
                scored.Add(new ScoredDocument
                {
                    document = entry.Document,
                    score = similarity
                });
            }

            scored.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                if (cmp != 0) return cmp;
                cmp = b.document.importance.CompareTo(a.document.importance);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.document.documentId, b.document.documentId);
            });

            if (scored.Count > topK)
            {
                scored.RemoveRange(topK, scored.Count - topK);
            }
            return scored;
        }

        public IReadOnlyList<ScoredDocument> SearchKeyword(RetrievalQuery query, int topK)
        {
            if (query == null || topK <= 0) return Array.Empty<ScoredDocument>();
            IReadOnlyList<RAGDocument> scoped = GetScopedDocuments(query);
            return _keywordMatcher.Search(scoped, query.queryText, query.keywordHints, topK);
        }

        public static bool IsInScope(RAGDocument doc, RetrievalQuery query)
        {
            if (doc == null || query == null) return false;

            if (!string.IsNullOrWhiteSpace(query.caseId) &&
                !string.Equals(doc.caseId ?? string.Empty, query.caseId.Trim(), StringComparison.Ordinal))
            {
                return false;
            }

            bool isMemoryOrTestimony = doc.documentType == RAGDocumentType.Memory ||
                                       doc.documentType == RAGDocumentType.Testimony;

            if (isMemoryOrTestimony)
            {
                if (!query.includeMemories) return false;

                // Enforce strict save-game isolation when saveGameId is present on either side.
                string qSave = query.saveGameId ?? string.Empty;
                string dSave = doc.saveGameId ?? string.Empty;
                if (!string.Equals(qSave, dSave, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            if (!string.IsNullOrWhiteSpace(query.npcId))
            {
                string targetNpc = query.npcId.Trim();
                if (doc.documentType == RAGDocumentType.EvidenceObservation)
                {
                    return string.IsNullOrEmpty(doc.npcId) ||
                           string.Equals(doc.npcId, targetNpc, StringComparison.Ordinal);
                }

                return string.Equals(doc.npcId, targetNpc, StringComparison.Ordinal);
            }

            return true;
        }
    }
}
