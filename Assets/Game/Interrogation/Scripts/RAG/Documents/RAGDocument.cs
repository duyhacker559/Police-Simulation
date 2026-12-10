using System;

namespace PoliceInterrogation
{
    /// <summary>
    /// Plain serializable retrieval/indexing document generated from ScriptableObject assets.
    /// Separates searchText (embedding/keyword matching) from content (authorized LLM claim candidate).
    /// </summary>
    [Serializable]
    public class RAGDocument
    {
        public string documentId;
        public string caseId;
        public string npcId;
        public string factId;
        public string sourceType;
        public string sourceId;
        public int sourceVersion;
        public string knowledgeEntryId;
        public string disclosureEntryId;
        public RAGDocumentType documentType;
        public string content;
        public string searchText;
        public string[] keywords;
        public DisclosureLevel disclosureLevel;
        public TruthStatus truthStatus;
        public float importance;
        public string contentHash;
        public string saveGameId;
    }
}
