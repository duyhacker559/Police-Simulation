using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace PoliceInterrogation
{
    /// <summary>
    /// Builds deterministic, permission-tagged atomic RAGDocument records from NPCProfileSO, CaseFactSO, and EvidenceSO.
    /// Never relies on list indices, never mutates ScriptableObjects, and excludes incomplete or unauthorized entries.
    /// </summary>
    public sealed class RAGDocumentBuilder : IRAGDocumentBuilder
    {
        public IReadOnlyList<RAGDocument> Build(CaseDefinitionSO caseDefinition)
        {
            if (caseDefinition == null)
            {
                return Array.Empty<RAGDocument>();
            }

            var documents = new List<RAGDocument>();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            string caseId = SafeId(caseDefinition.Id, caseDefinition.name);
            var validFactIds = BuildValidFactIdSet(caseDefinition);

            BuildNPCKnowledgeAndCoverDocuments(caseDefinition, caseId, validFactIds, documents, seenIds);
            BuildEvidenceObservationDocuments(caseDefinition, caseId, documents, seenIds);
            BuildDialogueExampleDocuments(caseDefinition, caseId, documents, seenIds);

            return documents;
        }

        private static HashSet<string> BuildValidFactIdSet(CaseDefinitionSO caseDefinition)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (caseDefinition.facts == null) return set;
            for (int i = 0; i < caseDefinition.facts.Count; i++)
            {
                CaseFactSO f = caseDefinition.facts[i];
                if (f != null && !string.IsNullOrWhiteSpace(f.Id))
                {
                    set.Add(f.Id);
                }
            }
            return set;
        }

        private static void BuildNPCKnowledgeAndCoverDocuments(
            CaseDefinitionSO caseDefinition,
            string caseId,
            HashSet<string> validFactIds,
            List<RAGDocument> documents,
            HashSet<string> seenIds)
        {
            if (caseDefinition.npcs == null) return;

            for (int n = 0; n < caseDefinition.npcs.Count; n++)
            {
                NPCProfileSO npc = caseDefinition.npcs[n];
                if (npc == null || npc.knowledge == null) continue;

                string npcId = SafeId(npc.Id, npc.name);
                if (string.IsNullOrWhiteSpace(npcId)) continue;

                for (int e = 0; e < npc.knowledge.Count; e++)
                {
                    KnowledgeEntry entry = npc.knowledge[e];
                    if (entry == null || entry.fact == null || !NPCProfileSO.IsEntryInCase(entry, caseId))
                    {
                        continue;
                    }

                    CaseFactSO fact = entry.fact;
                    string factId = SafeId(fact.Id, fact.name);
                    if (!validFactIds.Contains(factId)) continue;

                    string entryId = !string.IsNullOrWhiteSpace(entry.knowledgeId) ? entry.knowledgeId.Trim() : factId;

                    // Cover story document (independent from secret disclosures)
                    if (!string.IsNullOrWhiteSpace(entry.coverStory) &&
                        entry.coverStoryConditions != null &&
                        entry.coverStoryConditions.HasConditions)
                    {
                        string coverDocId = $"{caseId}_{npcId}_{entryId}_COVER";
                        if (seenIds.Add(coverDocId))
                        {
                            string coverContent = entry.coverStory.Trim();
                            string[] coverKeywords = ExtractKeywords(fact.keywords, null);
                            var coverDoc = new RAGDocument
                            {
                                documentId = coverDocId,
                                caseId = caseId,
                                npcId = npcId,
                                factId = factId,
                                sourceType = "COVER_STORY",
                                sourceId = entryId,
                                sourceVersion = npc.DataVersion,
                                knowledgeEntryId = entryId,
                                disclosureEntryId = "COVER",
                                documentType = RAGDocumentType.CoverStory,
                                content = coverContent,
                                searchText = BuildSearchText(coverContent, coverKeywords, null),
                                keywords = coverKeywords,
                                disclosureLevel = DisclosureLevel.None,
                                truthStatus = TruthStatus.CoverStory,
                                importance = 0.5f,
                                saveGameId = string.Empty
                            };
                            coverDoc.contentHash = ComputeContentHash(coverDoc);
                            documents.Add(coverDoc);
                        }
                    }

                    if (!fact.indexable || entry.disclosures == null) continue;

                    for (int d = 0; d < entry.disclosures.Count; d++)
                    {
                        DisclosureEntry disclosure = entry.disclosures[d];
                        if (disclosure == null || disclosure.level == DisclosureLevel.None)
                        {
                            continue;
                        }

                        // Fail closed: never index disclosure without explicit conditions.
                        if (disclosure.conditions == null || !disclosure.conditions.HasConditions)
                        {
                            continue;
                        }

                        if (!TryResolveDisclosureContent(entry, fact, disclosure, out string content, out TruthStatus truthStatus))
                        {
                            continue;
                        }

                        string baseId = $"{caseId}_{npcId}_{entryId}_L{(int)disclosure.level}";
                        string docId = seenIds.Contains(baseId) && !string.IsNullOrWhiteSpace(disclosure.disclosureId)
                            ? $"{baseId}_{disclosure.disclosureId.Trim()}"
                            : baseId;

                        if (!seenIds.Add(docId)) continue;

                        string[] keywords = ExtractKeywords(fact.keywords, disclosure.searchAliases);
                        string searchText = BuildSearchText(content, keywords, fact.searchAliases);

                        var doc = new RAGDocument
                        {
                            documentId = docId,
                            caseId = caseId,
                            npcId = npcId,
                            factId = factId,
                            sourceType = "CASE_FACT",
                            sourceId = factId,
                            sourceVersion = Math.Max(npc.DataVersion, fact.DataVersion),
                            knowledgeEntryId = entryId,
                            disclosureEntryId = disclosure.disclosureId ?? string.Empty,
                            documentType = RAGDocumentType.CaseKnowledge,
                            content = content,
                            searchText = searchText,
                            keywords = keywords,
                            disclosureLevel = disclosure.level,
                            truthStatus = truthStatus,
                            importance = fact.importance,
                            saveGameId = string.Empty
                        };

                        doc.contentHash = ComputeContentHash(doc);
                        documents.Add(doc);
                    }
                }
            }
        }

        private static bool TryResolveDisclosureContent(
            KnowledgeEntry entry,
            CaseFactSO fact,
            DisclosureEntry disclosure,
            out string content,
            out TruthStatus truthStatus)
        {
            content = string.Empty;
            truthStatus = TruthStatus.Canonical;

            if (entry.knowledgeType == KnowledgeType.FalseBelief)
            {
                truthStatus = TruthStatus.FalseBelief;
                content = !string.IsNullOrWhiteSpace(disclosure.content)
                    ? disclosure.content.Trim()
                    : (!string.IsNullOrWhiteSpace(entry.personalBelief) ? entry.personalBelief.Trim() : string.Empty);
                return !string.IsNullOrWhiteSpace(content);
            }

            if (disclosure.level == DisclosureLevel.Full && disclosure.useCanonicalContent)
            {
                if (fact.structuredValue != null &&
                    fact.structuredValue.requiredForCompletion &&
                    !fact.structuredValue.HasValidValue)
                {
                    return false;
                }

                content = !string.IsNullOrWhiteSpace(fact.content) ? fact.content.Trim() : string.Empty;
                truthStatus = entry.knowledgeType == KnowledgeType.Belief
                    ? TruthStatus.Belief
                    : TruthStatus.Canonical;
                return !string.IsNullOrWhiteSpace(content);
            }

            content = !string.IsNullOrWhiteSpace(disclosure.content) ? disclosure.content.Trim() : string.Empty;
            truthStatus = entry.knowledgeType == KnowledgeType.Belief
                ? TruthStatus.Belief
                : (disclosure.level == DisclosureLevel.Full ? TruthStatus.Canonical : TruthStatus.Partial);

            return !string.IsNullOrWhiteSpace(content);
        }

        private static void BuildEvidenceObservationDocuments(
            CaseDefinitionSO caseDefinition,
            string caseId,
            List<RAGDocument> documents,
            HashSet<string> seenIds)
        {
            if (caseDefinition.evidence == null) return;

            for (int i = 0; i < caseDefinition.evidence.Count; i++)
            {
                EvidenceSO ev = caseDefinition.evidence[i];
                if (ev == null) continue;

                string evId = SafeId(ev.Id, ev.name);
                string[] keywords = ExtractKeywords(ev.keywords, null);

                if (ev.analysisStages != null && ev.analysisStages.Count > 0)
                {
                    for (int s = 0; s < ev.analysisStages.Count; s++)
                    {
                        EvidenceAnalysisStage stage = ev.analysisStages[s];
                        if (stage == null || string.IsNullOrWhiteSpace(stage.publicObservation)) continue;
                        if (string.IsNullOrWhiteSpace(stage.stageId)) continue;

                        string stageId = stage.stageId.Trim();
                        string docId = $"{caseId}_EVIDENCE_{evId}_{stageId}";
                        if (!seenIds.Add(docId)) continue;

                        string content = stage.publicObservation.Trim();
                        bool isGated = stage.analysisConditions != null && stage.analysisConditions.HasConditions;
                        var doc = new RAGDocument
                        {
                            documentId = docId,
                            caseId = caseId,
                            npcId = string.Empty,
                            factId = string.Empty,
                            sourceType = "EVIDENCE_STAGE",
                            sourceId = evId,
                            sourceVersion = ev.DataVersion,
                            knowledgeEntryId = string.Empty,
                            disclosureEntryId = stageId,
                            documentType = RAGDocumentType.EvidenceObservation,
                            content = content,
                            searchText = BuildSearchText($"{stage.publicTitle} {content}".Trim(), keywords, null),
                            keywords = keywords,
                            disclosureLevel = isGated ? DisclosureLevel.Full : DisclosureLevel.Hint,
                            truthStatus = TruthStatus.Canonical,
                            importance = 0.7f,
                            saveGameId = string.Empty
                        };

                        doc.contentHash = ComputeContentHash(doc);
                        documents.Add(doc);
                    }
                }
                else if (!string.IsNullOrWhiteSpace(ev.publicDescription))
                {
                    string docId = $"{caseId}_EVIDENCE_{evId}_PUBLIC";
                    if (!seenIds.Add(docId)) continue;

                    string content = ev.publicDescription.Trim();
                    var doc = new RAGDocument
                    {
                        documentId = docId,
                        caseId = caseId,
                        npcId = string.Empty,
                        factId = string.Empty,
                        sourceType = "EVIDENCE",
                        sourceId = evId,
                        sourceVersion = ev.DataVersion,
                        knowledgeEntryId = string.Empty,
                        disclosureEntryId = "PUBLIC",
                        documentType = RAGDocumentType.EvidenceObservation,
                        content = content,
                        searchText = BuildSearchText($"{ev.evidenceTitle} {content}".Trim(), keywords, null),
                        keywords = keywords,
                        disclosureLevel = DisclosureLevel.Hint,
                        truthStatus = TruthStatus.Canonical,
                        importance = 0.6f,
                        saveGameId = string.Empty
                    };

                    doc.contentHash = ComputeContentHash(doc);
                    documents.Add(doc);
                }
            }
        }

        private static void BuildDialogueExampleDocuments(
            CaseDefinitionSO caseDefinition,
            string caseId,
            List<RAGDocument> documents,
            HashSet<string> seenIds)
        {
            if (caseDefinition.npcs == null) return;

            for (int n = 0; n < caseDefinition.npcs.Count; n++)
            {
                NPCProfileSO npc = caseDefinition.npcs[n];
                if (npc == null || npc.dialogueExamples == null) continue;

                string npcId = SafeId(npc.Id, npc.name);
                for (int i = 0; i < npc.dialogueExamples.Count; i++)
                {
                    DialogueExample ex = npc.dialogueExamples[i];
                    if (ex == null || !ex.indexable || string.IsNullOrWhiteSpace(ex.npcResponse)) continue;
                    if (string.IsNullOrWhiteSpace(ex.exampleId)) continue;

                    string exId = ex.exampleId.Trim();
                    string docId = $"{caseId}_{npcId}_DIALOGUE_{exId}";
                    if (!seenIds.Add(docId)) continue;

                    string content = ex.npcResponse.Trim();
                    string searchText = !string.IsNullOrWhiteSpace(ex.playerPrompt)
                        ? NormalizeWhitespace($"{ex.playerPrompt} -> {content}")
                        : NormalizeWhitespace(content);

                    var doc = new RAGDocument
                    {
                        documentId = docId,
                        caseId = caseId,
                        npcId = npcId,
                        factId = string.Empty,
                        sourceType = "DIALOGUE_EXAMPLE",
                        sourceId = npcId,
                        sourceVersion = npc.DataVersion,
                        knowledgeEntryId = string.Empty,
                        disclosureEntryId = exId,
                        documentType = RAGDocumentType.DialogueExample,
                        content = content,
                        searchText = searchText,
                        keywords = Array.Empty<string>(),
                        disclosureLevel = DisclosureLevel.None,
                        truthStatus = TruthStatus.Unverified,
                        importance = 0.3f,
                        saveGameId = string.Empty
                    };

                    doc.contentHash = ComputeContentHash(doc);
                    documents.Add(doc);
                }
            }
        }

        private static string[] ExtractKeywords(List<string> primary, List<string> secondary)
        {
            var list = new List<string>();
            AppendUnique(primary, list);
            AppendUnique(secondary, list);
            return list.ToArray();
        }

        private static void AppendUnique(List<string> source, List<string> target)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                string val = source[i]?.Trim();
                if (!string.IsNullOrWhiteSpace(val) && !target.Contains(val))
                {
                    target.Add(val);
                }
            }
        }

        private static string BuildSearchText(string content, string[] keywords, List<string> extraAliases)
        {
            var terms = new List<string>();
            if (!string.IsNullOrWhiteSpace(content)) terms.Add(content.Trim());
            if (keywords != null)
            {
                for (int i = 0; i < keywords.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(keywords[i])) terms.Add(keywords[i]);
                }
            }
            if (extraAliases != null)
            {
                for (int i = 0; i < extraAliases.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(extraAliases[i])) terms.Add(extraAliases[i].Trim());
                }
            }
            return NormalizeWhitespace(string.Join(" ", terms));
        }

        private static string NormalizeWhitespace(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            return string.Join(" ", input.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        private static string SafeId(string id, string fallbackName)
        {
            return !string.IsNullOrWhiteSpace(id) ? id.Trim() : (fallbackName ?? string.Empty).Trim();
        }

        public static string ComputeContentHash(RAGDocument doc)
        {
            if (doc == null) return string.Empty;

            var sb = new StringBuilder();
            sb.Append(doc.documentId).Append('|')
              .Append(doc.caseId).Append('|')
              .Append(doc.npcId).Append('|')
              .Append(doc.factId).Append('|')
              .Append(doc.sourceType).Append('|')
              .Append(doc.sourceId).Append('|')
              .Append(doc.sourceVersion).Append('|')
              .Append((int)doc.documentType).Append('|')
              .Append(doc.content).Append('|')
              .Append(doc.searchText).Append('|')
              .Append((int)doc.disclosureLevel).Append('|')
              .Append((int)doc.truthStatus).Append('|');

            if (doc.keywords != null)
            {
                for (int i = 0; i < doc.keywords.Length; i++)
                {
                    sb.Append(doc.keywords[i]).Append(',');
                }
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
                byte[] hash = sha.ComputeHash(bytes);
                var hex = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    hex.Append(hash[i].ToString("x2"));
                }
                return hex.ToString();
            }
        }
    }
}
