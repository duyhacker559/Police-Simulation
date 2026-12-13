using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    /// <summary>
    /// Deterministic, fail-closed post-retrieval authorization gate.
    /// Resolves authoritative conditions from ICaseDataRepository and ConditionEvaluator
    /// before any claim, cover story, evidence observation, or memory can reach the LLM.
    /// </summary>
    public sealed class DisclosureEngine : IDisclosureEngine
    {
        private readonly ICaseDataRepository _repository;
        private readonly RAGSettingsData _settings;

        public DisclosureEngine(ICaseDataRepository repository, RAGSettingsData settings = null)
        {
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
            _settings = settings ?? new RAGSettingsData();
        }

        public AuthorizedContext Authorize(
            IReadOnlyList<RetrievalCandidate> candidates,
            RuleContext context)
        {
            string currentNpcId = context != null ? context.CurrentNPCId : string.Empty;
            var result = new AuthorizedContext
            {
                npcId = currentNpcId ?? string.Empty
            };

            if (candidates == null || candidates.Count == 0)
            {
                return result;
            }

            NPCProfileSO npc = context != null && !string.IsNullOrWhiteSpace(currentNpcId)
                ? _repository.GetNPC(currentNpcId)
                : null;

            if (context == null || npc == null)
            {
                // Fail closed: deny all candidates when runtime context or NPC is invalid.
                for (int i = 0; i < candidates.Count; i++)
                {
                    RAGDocument doc = candidates[i]?.document;
                    if (doc != null && !string.IsNullOrWhiteSpace(doc.documentId))
                    {
                        result.deniedDocumentIds.Add(doc.documentId);
                    }
                }
                return result;
            }

            string expectedCaseId = _repository.CaseDefinition.Id ?? string.Empty;
            string expectedSaveId = context.CaseState?.SaveGameId ?? string.Empty;
            int maxCaseDocs = Math.Max(1, _settings.maxCaseDocuments);
            int maxMemoryDocs = Math.Max(0, _settings.maxMemoryDocuments);

            var bestClaimByFactId = new Dictionary<string, AllowedClaim>(StringComparer.Ordinal);
            var isCoreFactByFactId = new Dictionary<string, bool>(StringComparer.Ordinal);
            var isUnlockedCoreByFactId = new Dictionary<string, bool>(StringComparer.Ordinal);
            var orderedClaimKeys = new List<string>();
            var extraObservationClaims = new List<AllowedClaim>();
            var seenCoverStories = new HashSet<string>(StringComparer.Ordinal);
            var seenMemorySnippets = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < candidates.Count; i++)
            {
                RAGDocument doc = candidates[i]?.document;
                if (doc == null || string.IsNullOrWhiteSpace(doc.documentId)) continue;

                // Strict case boundary
                if (!string.IsNullOrWhiteSpace(doc.caseId) &&
                    !string.Equals(doc.caseId, expectedCaseId, StringComparison.Ordinal))
                {
                    result.deniedDocumentIds.Add(doc.documentId);
                    continue;
                }

                switch (doc.documentType)
                {
                    case RAGDocumentType.CaseKnowledge:
                        EvaluateCaseKnowledge(doc, npc, expectedCaseId, context, bestClaimByFactId, isCoreFactByFactId, isUnlockedCoreByFactId, orderedClaimKeys, result.deniedDocumentIds);
                        break;

                    case RAGDocumentType.CoverStory:
                        EvaluateCoverStory(doc, npc, expectedCaseId, context, seenCoverStories, result.authorizedCoverStories, result.deniedDocumentIds);
                        break;

                    case RAGDocumentType.EvidenceObservation:
                        EvaluateEvidenceObservation(doc, currentNpcId, context, extraObservationClaims, result.deniedDocumentIds);
                        break;

                    case RAGDocumentType.Memory:
                    case RAGDocumentType.Testimony:
                        EvaluateMemoryOrTestimony(doc, currentNpcId, expectedSaveId, maxMemoryDocs, seenMemorySnippets, result.authorizedMemorySnippets, result.deniedDocumentIds);
                        break;

                    default:
                        // Dialogue examples and unknown doc types are never authorized as factual claims.
                        result.deniedDocumentIds.Add(doc.documentId);
                        break;
                }
            }

            // Detect whether a gated/unlocked core fact (importance >= 0.5, non-Always) reached Full level this turn.
            bool hasUnlockedCoreFull = false;
            for (int i = 0; i < orderedClaimKeys.Count; i++)
            {
                string key = orderedClaimKeys[i];
                if (bestClaimByFactId.TryGetValue(key, out AllowedClaim claim) &&
                    claim.disclosureLevel == DisclosureLevel.Full &&
                    isUnlockedCoreByFactId.TryGetValue(key, out bool isUnlockedCore) && isUnlockedCore)
                {
                    hasUnlockedCoreFull = true;
                    break;
                }
            }

            // When a gated core fact is disclosed at Full level, inject verified runtime map locations first
            // and drop unrelated low-importance ambient facts so the LLM never mixes small-talk into the lead.
            if (hasUnlockedCoreFull && !context.IsNodeLocked && !string.IsNullOrWhiteSpace(context.VerifiedLeadFact))
            {
                result.allowedClaims.Add(new AllowedClaim
                {
                    claimId = "MAJOR_RUNTIME_LEAD",
                    factId = string.Empty,
                    disclosureLevel = DisclosureLevel.Full,
                    truthStatus = TruthStatus.Canonical,
                    content = context.VerifiedLeadFact.Trim()
                });
            }

            // Assemble deduplicated claims respecting maxCaseDocuments budget.
            for (int i = 0; i < orderedClaimKeys.Count && result.allowedClaims.Count < maxCaseDocs; i++)
            {
                string key = orderedClaimKeys[i];
                if (hasUnlockedCoreFull && (!isCoreFactByFactId.TryGetValue(key, out bool isCore) || !isCore))
                {
                    continue;
                }

                if (bestClaimByFactId.TryGetValue(key, out AllowedClaim claim))
                {
                    result.allowedClaims.Add(claim);
                }
            }

            for (int i = 0; i < extraObservationClaims.Count && result.allowedClaims.Count < maxCaseDocs; i++)
            {
                result.allowedClaims.Add(extraObservationClaims[i]);
            }

            if (context.IsNodeLocked &&
                result.authorizedCoverStories.Count == 0 &&
                !string.IsNullOrWhiteSpace(context.LockedCoverLine))
            {
                result.authorizedCoverStories.Add(context.LockedCoverLine.Trim());
            }

            return result;
        }

        private void EvaluateCaseKnowledge(
            RAGDocument doc,
            NPCProfileSO npc,
            string caseId,
            RuleContext context,
            Dictionary<string, AllowedClaim> bestClaimByFactId,
            Dictionary<string, bool> isCoreFactByFactId,
            Dictionary<string, bool> isUnlockedCoreByFactId,
            List<string> orderedClaimKeys,
            List<string> deniedIds)
        {
            if (!string.Equals(doc.npcId, npc.Id, StringComparison.Ordinal))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            KnowledgeEntry entry = FindKnowledgeEntry(npc, doc, caseId);
            if (entry == null || entry.fact == null)
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            DisclosureEntry disclosure = FindDisclosureEntry(entry, doc);
            if (disclosure == null || disclosure.level == DisclosureLevel.None)
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            if (!ConditionEvaluator.Evaluate(disclosure.conditions, context))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            // MajorCase DAG gate: while a node is Locked (missing prerequisites), block all core/conditional facts
            // and allow only low-importance ambient small-talk facts with unconditional Always rules.
            if (context.IsNodeLocked && (entry.fact.importance >= 0.5f || !IsUnconditionalAlways(disclosure.conditions)))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            string resolvedContent = ResolveAuthoritativeContent(entry, disclosure);
            if (string.IsNullOrWhiteSpace(resolvedContent))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            string factId = entry.fact.Id;
            TruthStatus truth = entry.knowledgeType == KnowledgeType.FalseBelief
                ? TruthStatus.FalseBelief
                : (entry.knowledgeType == KnowledgeType.Belief
                    ? TruthStatus.Belief
                    : (disclosure.level == DisclosureLevel.Full ? TruthStatus.Canonical : TruthStatus.Partial));

            var claim = new AllowedClaim
            {
                claimId = $"{entry.knowledgeId}_{disclosure.disclosureId}",
                factId = factId,
                disclosureLevel = disclosure.level,
                truthStatus = truth,
                content = resolvedContent
            };

            bool isCoreFact = entry.fact.importance >= 0.5f;
            bool isUnlockedCore = isCoreFact && !IsUnconditionalAlways(disclosure.conditions);

            if (!bestClaimByFactId.TryGetValue(factId, out AllowedClaim existing))
            {
                bestClaimByFactId[factId] = claim;
                isCoreFactByFactId[factId] = isCoreFact;
                isUnlockedCoreByFactId[factId] = isUnlockedCore;
                orderedClaimKeys.Add(factId);
            }
            else if (claim.disclosureLevel > existing.disclosureLevel)
            {
                // Keep highest authorized disclosure level per fact to avoid contradicting hints.
                bestClaimByFactId[factId] = claim;
                isCoreFactByFactId[factId] = isCoreFact;
                isUnlockedCoreByFactId[factId] = isUnlockedCore;
            }
        }

        private void EvaluateCoverStory(
            RAGDocument doc,
            NPCProfileSO npc,
            string caseId,
            RuleContext context,
            HashSet<string> seenCoverStories,
            List<string> authorizedCoverStories,
            List<string> deniedIds)
        {
            if (!string.Equals(doc.npcId, npc.Id, StringComparison.Ordinal))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            KnowledgeEntry entry = FindKnowledgeEntry(npc, doc, caseId);
            if (entry == null || string.IsNullOrWhiteSpace(entry.coverStory))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            if (!ConditionEvaluator.Evaluate(entry.coverStoryConditions, context))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            string cover = entry.coverStory.Trim();
            if (seenCoverStories.Add(cover))
            {
                authorizedCoverStories.Add(cover);
            }
        }

        private void EvaluateEvidenceObservation(
            RAGDocument doc,
            string currentNpcId,
            RuleContext context,
            List<AllowedClaim> observationClaims,
            List<string> deniedIds)
        {
            if (!string.IsNullOrEmpty(doc.npcId) &&
                !string.Equals(doc.npcId, currentNpcId, StringComparison.Ordinal))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            EvidenceSO evidence = _repository.GetEvidence(doc.sourceId);
            if (evidence == null || !context.HasEvidence(evidence.Id))
            {
                // Uncollected physical evidence observations must never leak to the LLM.
                deniedIds.Add(doc.documentId);
                return;
            }

            string content = evidence.publicDescription;
            if (string.Equals(doc.sourceType, "EVIDENCE_STAGE", StringComparison.Ordinal))
            {
                EvidenceAnalysisStage stage = FindAnalysisStage(evidence, doc.disclosureEntryId);
                if (stage == null || string.IsNullOrWhiteSpace(stage.publicObservation))
                {
                    deniedIds.Add(doc.documentId);
                    return;
                }

                if (stage.analysisConditions != null &&
                    stage.analysisConditions.HasConditions &&
                    !ConditionEvaluator.Evaluate(stage.analysisConditions, context))
                {
                    deniedIds.Add(doc.documentId);
                    return;
                }

                content = stage.publicObservation.Trim();
            }

            if (string.IsNullOrWhiteSpace(content))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            observationClaims.Add(new AllowedClaim
            {
                claimId = doc.documentId,
                factId = doc.factId ?? string.Empty,
                disclosureLevel = doc.disclosureLevel,
                truthStatus = TruthStatus.Canonical,
                content = content.Trim()
            });
        }

        private static void EvaluateMemoryOrTestimony(
            RAGDocument doc,
            string currentNpcId,
            string expectedSaveId,
            int maxMemoryDocs,
            HashSet<string> seenMemorySnippets,
            List<string> authorizedMemories,
            List<string> deniedIds)
        {
            if (!string.Equals(doc.npcId, currentNpcId, StringComparison.Ordinal) ||
                !string.Equals(doc.saveGameId ?? string.Empty, expectedSaveId, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(doc.content))
            {
                deniedIds.Add(doc.documentId);
                return;
            }

            if (authorizedMemories.Count >= maxMemoryDocs)
            {
                return;
            }

            string snippet = doc.content.Trim();
            if (seenMemorySnippets.Add(snippet))
            {
                authorizedMemories.Add(snippet);
            }
        }

        private static KnowledgeEntry FindKnowledgeEntry(NPCProfileSO npc, RAGDocument doc, string caseId)
        {
            if (npc?.knowledge == null) return null;

            for (int i = 0; i < npc.knowledge.Count; i++)
            {
                KnowledgeEntry entry = npc.knowledge[i];
                if (entry == null || !NPCProfileSO.IsEntryInCase(entry, caseId)) continue;

                if (!string.IsNullOrWhiteSpace(doc.knowledgeEntryId) &&
                    string.Equals(entry.knowledgeId, doc.knowledgeEntryId, StringComparison.Ordinal))
                {
                    return entry;
                }
            }

            if (!string.IsNullOrWhiteSpace(doc.factId))
            {
                return npc.FindKnowledgeForFact(doc.factId, caseId);
            }

            return null;
        }

        private static DisclosureEntry FindDisclosureEntry(KnowledgeEntry entry, RAGDocument doc)
        {
            if (entry?.disclosures == null) return null;

            for (int i = 0; i < entry.disclosures.Count; i++)
            {
                DisclosureEntry d = entry.disclosures[i];
                if (d == null) continue;

                if (!string.IsNullOrWhiteSpace(doc.disclosureEntryId) &&
                    string.Equals(d.disclosureId, doc.disclosureEntryId, StringComparison.Ordinal))
                {
                    return d;
                }
            }

            for (int i = 0; i < entry.disclosures.Count; i++)
            {
                DisclosureEntry d = entry.disclosures[i];
                if (d != null && d.level == doc.disclosureLevel)
                {
                    return d;
                }
            }

            return null;
        }

        private static string ResolveAuthoritativeContent(KnowledgeEntry entry, DisclosureEntry disclosure)
        {
            if (entry.knowledgeType == KnowledgeType.FalseBelief)
            {
                return !string.IsNullOrWhiteSpace(disclosure.content)
                    ? disclosure.content.Trim()
                    : (entry.personalBelief ?? string.Empty).Trim();
            }

            if (disclosure.level == DisclosureLevel.Full && disclosure.useCanonicalContent)
            {
                if (entry.fact.structuredValue != null &&
                    entry.fact.structuredValue.requiredForCompletion &&
                    !entry.fact.structuredValue.HasValidValue)
                {
                    return string.Empty;
                }
                return (entry.fact.content ?? string.Empty).Trim();
            }

            return (disclosure.content ?? string.Empty).Trim();
        }

        private static bool IsUnconditionalAlways(ConditionSet set)
        {
            if (set?.anyOf == null || set.anyOf.Count == 0) return false;
            for (int i = 0; i < set.anyOf.Count; i++)
            {
                ConditionGroup g = set.anyOf[i];
                if (g?.allOf == null || g.allOf.Count == 0) continue;
                bool allAlways = true;
                for (int k = 0; k < g.allOf.Count; k++)
                {
                    ConditionData c = g.allOf[k];
                    if (c == null || c.type != ConditionType.Always || c.negate)
                    {
                        allAlways = false;
                        break;
                    }
                }
                if (allAlways) return true;
            }
            return false;
        }

        private static EvidenceAnalysisStage FindAnalysisStage(EvidenceSO evidence, string stageId)
        {
            if (evidence?.analysisStages == null || string.IsNullOrWhiteSpace(stageId)) return null;
            for (int i = 0; i < evidence.analysisStages.Count; i++)
            {
                EvidenceAnalysisStage stage = evidence.analysisStages[i];
                if (stage != null && string.Equals(stage.stageId, stageId, StringComparison.Ordinal))
                {
                    return stage;
                }
            }
            return null;
        }
    }
}
