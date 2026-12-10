using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    [Serializable]
    public class ValidationIssue
    {
        public ValidationSeverity severity;
        public string errorCode;
        public UnityEngine.Object asset;
        public string assetId;
        public string fieldName;
        public string description;
        public string suggestedCorrection;
    }

    public sealed class ValidationReport
    {
        public readonly List<ValidationIssue> Issues = new List<ValidationIssue>();

        public int ErrorCount { get; private set; }
        public int WarningCount { get; private set; }
        public int InfoCount { get; private set; }
        public bool IsValid => ErrorCount == 0;

        public void Add(
            ValidationSeverity severity,
            string errorCode,
            UnityEngine.Object asset,
            string fieldName,
            string description,
            string suggestedCorrection)
        {
            string assetId = asset is GameDataSO data ? data.Id : string.Empty;
            Issues.Add(new ValidationIssue
            {
                severity = severity,
                errorCode = errorCode,
                asset = asset,
                assetId = assetId,
                fieldName = fieldName,
                description = description,
                suggestedCorrection = suggestedCorrection
            });

            switch (severity)
            {
                case ValidationSeverity.Error: ErrorCount++; break;
                case ValidationSeverity.Warning: WarningCount++; break;
                case ValidationSeverity.Info: InfoCount++; break;
            }
        }
    }

    /// <summary>
    /// Static validator for CaseDefinitionSO and its referenced NPCProfileSO, CaseFactSO, EvidenceSO, and DealSO assets.
    /// Never mutates authored assets or silently repairs data.
    /// </summary>
    public static class CaseDataValidator
    {
        [MenuItem("Tools/Interrogation/Validate Case")]
        public static void ValidateActiveCaseMenu()
        {
            CaseDefinitionSO caseDef = Selection.activeObject as CaseDefinitionSO;
            if (caseDef == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:CaseDefinitionSO");
                if (guids.Length > 0)
                {
                    caseDef = AssetDatabase.LoadAssetAtPath<CaseDefinitionSO>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }

            ValidationReport report = Validate(caseDef, checkProjectWideDuplicates: true);
            string summary = $"Case: {(caseDef != null ? caseDef.DisplayName : "<None>")}\nErrors: {report.ErrorCount} | Warnings: {report.WarningCount} | Info: {report.InfoCount}";

            for (int i = 0; i < report.Issues.Count; i++)
            {
                ValidationIssue issue = report.Issues[i];
                string line = $"[{issue.errorCode}] {issue.description}";
                if (issue.severity == ValidationSeverity.Error) Debug.LogError(line, issue.asset);
                else if (issue.severity == ValidationSeverity.Warning) Debug.LogWarning(line, issue.asset);
                else Debug.Log(line, issue.asset);
            }

            EditorUtility.DisplayDialog("Case Data Validator", summary, "OK");
        }

        public static ValidationReport Validate(CaseDefinitionSO caseDef, bool checkProjectWideDuplicates = true)
        {
            var report = new ValidationReport();
            if (caseDef == null)
            {
                report.Add(ValidationSeverity.Error, "CASE_NULL", null, nameof(caseDef),
                    "CaseDefinitionSO is null.", "Select or create a valid CaseDefinitionSO asset.");
                return report;
            }

            List<GameDataSO> caseAssets = CollectAllCaseAssets(caseDef);
            HashSet<string> factSet = BuildIdSet(caseDef.facts);

            ValidateIdsAndDuplicates(caseDef, caseAssets, checkProjectWideDuplicates, report);
            ValidateNullReferences(caseDef, report);
            ValidateNPCsAndKnowledge(caseDef, factSet, report);
            ValidateFacts(caseDef, report);
            ValidateEvidence(caseDef, factSet, report);
            ValidateDeals(caseDef, factSet, report);
            ValidateProgressionObjectivesEndings(caseDef, factSet, report);
            ValidateReachability(caseDef, report);
            ValidateRAGDocuments(caseDef, report);

            return report;
        }

        private static List<GameDataSO> CollectAllCaseAssets(CaseDefinitionSO caseDef)
        {
            var unique = new List<GameDataSO>();
            var seen = new HashSet<GameDataSO>();

            void Add(GameDataSO item)
            {
                if (item != null && seen.Add(item)) unique.Add(item);
            }

            Add(caseDef);
            if (caseDef.npcs != null) caseDef.npcs.ForEach(Add);
            if (caseDef.facts != null) caseDef.facts.ForEach(Add);
            if (caseDef.evidence != null) caseDef.evidence.ForEach(Add);
            if (caseDef.deals != null) caseDef.deals.ForEach(Add);

            return unique;
        }

        private static HashSet<string> BuildIdSet<T>(List<T> items) where T : GameDataSO
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (items == null) return set;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && !string.IsNullOrWhiteSpace(items[i].Id))
                {
                    set.Add(items[i].Id);
                }
            }
            return set;
        }

        private static void ValidateIdsAndDuplicates(
            CaseDefinitionSO caseDef,
            List<GameDataSO> caseAssets,
            bool checkProjectWide,
            ValidationReport report)
        {
            var seenInCase = new Dictionary<string, GameDataSO>(StringComparer.Ordinal);
            for (int i = 0; i < caseAssets.Count; i++)
            {
                GameDataSO asset = caseAssets[i];
                if (string.IsNullOrWhiteSpace(asset.Id))
                {
                    report.Add(ValidationSeverity.Error, "MISSING_ID", asset, "id",
                        $"Asset '{asset.name}' ({asset.GetType().Name}) has an empty stable ID.",
                        "Run Tools/Interrogation/IDs/Assign Missing Stable IDs or assign an ID in the Inspector.");
                    continue;
                }

                if (seenInCase.TryGetValue(asset.Id, out GameDataSO existing))
                {
                    report.Add(ValidationSeverity.Error, "DUPLICATE_ID", asset, "id",
                        $"Duplicate stable ID '{asset.Id}' shared between '{existing.name}' and '{asset.name}'.",
                        "Use Tools/Interrogation/IDs/Repair Duplicate IDs to assign a unique ID.");
                }
                else
                {
                    seenInCase.Add(asset.Id, asset);
                }
            }

            if (checkProjectWide)
            {
                StableIdUtility.IdScanResult scan = StableIdUtility.ScanAllAssets();
                foreach (KeyValuePair<string, List<GameDataSO>> kvp in scan.duplicateIdGroups)
                {
                    if (!seenInCase.ContainsKey(kvp.Key)) continue;
                    for (int i = 0; i < kvp.Value.Count; i++)
                    {
                        GameDataSO dup = kvp.Value[i];
                        if (!caseAssets.Contains(dup))
                        {
                            report.Add(ValidationSeverity.Error, "DUPLICATE_ID_PROJECT", dup, "id",
                                $"Case ID '{kvp.Key}' collides with external asset '{dup.name}'.",
                                "Repair duplicate IDs so every GameDataSO asset has a globally unique ID.");
                        }
                    }
                }
            }
        }

        private static void ValidateNullReferences(CaseDefinitionSO caseDef, ValidationReport report)
        {
            CheckNullEntries(caseDef.npcs, caseDef, nameof(caseDef.npcs), report);
            CheckNullEntries(caseDef.facts, caseDef, nameof(caseDef.facts), report);
            CheckNullEntries(caseDef.evidence, caseDef, nameof(caseDef.evidence), report);
            CheckNullEntries(caseDef.deals, caseDef, nameof(caseDef.deals), report);
            CheckNullEntries(caseDef.initialNPCs, caseDef, nameof(caseDef.initialNPCs), report);
        }

        private static void CheckNullEntries<T>(List<T> list, UnityEngine.Object owner, string fieldName, ValidationReport report) where T : UnityEngine.Object
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == null)
                {
                    report.Add(ValidationSeverity.Error, "NULL_REFERENCE", owner, fieldName,
                        $"Null element at index {i} in '{fieldName}'.",
                        $"Remove the null slot or assign a valid asset in '{fieldName}'.");
                }
            }
        }

        private static void ValidateNPCsAndKnowledge(CaseDefinitionSO caseDef, HashSet<string> factSet, ValidationReport report)
        {
            if (caseDef.npcs == null) return;

            for (int i = 0; i < caseDef.npcs.Count; i++)
            {
                NPCProfileSO npc = caseDef.npcs[i];
                if (npc == null) continue;

                if (npc.initialPsychology == null)
                {
                    report.Add(ValidationSeverity.Error, "INVALID_PSYCHOLOGY", npc, nameof(npc.initialPsychology),
                        $"NPC '{npc.DisplayName}' is missing initialPsychology.",
                        "Configure Fear and Trust values in range 0-100.");
                }
                else
                {
                    CheckRange(npc, "initialPsychology.fear", npc.initialPsychology.fear, 0f, 100f, "INVALID_PSYCHOLOGY", report);
                    CheckRange(npc, "initialPsychology.trust", npc.initialPsychology.trust, 0f, 100f, "INVALID_PSYCHOLOGY", report);
                }

                if (npc.personality == null)
                {
                    report.Add(ValidationSeverity.Error, "INVALID_PERSONALITY", npc, nameof(npc.personality),
                        $"NPC '{npc.DisplayName}' is missing personality stats.",
                        "Configure Toughness and Greed in range 0-100.");
                }
                else
                {
                    CheckRange(npc, "personality.toughness", npc.personality.toughness, 0f, 100f, "INVALID_PERSONALITY", report);
                    CheckRange(npc, "personality.greed", npc.personality.greed, 0f, 100f, "INVALID_PERSONALITY", report);
                }

                var seenEntryIds = new HashSet<string>(StringComparer.Ordinal);
                var seenFactIds = new HashSet<string>(StringComparer.Ordinal);
                var seenDisclosureIds = new HashSet<string>(StringComparer.Ordinal);

                if (npc.knowledge == null || npc.knowledge.Count == 0)
                {
                    report.Add(ValidationSeverity.Warning, "MISSING_NPC_KNOWLEDGE", npc, nameof(npc.knowledge),
                        $"NPC '{npc.DisplayName}' has no knowledge entries.",
                        "Add KnowledgeEntry items directly in NPCProfileSO.knowledge.");
                    continue;
                }

                for (int k = 0; k < npc.knowledge.Count; k++)
                {
                    KnowledgeEntry entry = npc.knowledge[k];
                    if (entry == null)
                    {
                        report.Add(ValidationSeverity.Error, "NULL_REFERENCE", npc, nameof(npc.knowledge),
                            $"Null KnowledgeEntry at index {k} on '{npc.name}'.",
                            "Remove null entry.");
                        continue;
                    }

                    if (!NPCProfileSO.IsEntryInCase(entry, caseDef.Id)) continue;

                    if (string.IsNullOrWhiteSpace(entry.knowledgeId))
                    {
                        report.Add(ValidationSeverity.Error, "MISSING_ID", npc, "knowledgeId",
                            $"KnowledgeEntry at index {k} on '{npc.name}' is missing knowledgeId.",
                            "Assign a stable knowledgeId.");
                    }
                    else if (!seenEntryIds.Add(entry.knowledgeId))
                    {
                        report.Add(ValidationSeverity.Error, "DUPLICATE_KNOWLEDGE_ENTRY", npc, "knowledgeId",
                            $"Duplicate knowledgeId '{entry.knowledgeId}' on '{npc.name}'.",
                            "Make each knowledgeId unique per NPCProfileSO.");
                    }

                    if (entry.fact == null)
                    {
                        report.Add(ValidationSeverity.Error, "MISSING_REFERENCE", npc, "fact",
                            $"KnowledgeEntry '{entry.knowledgeId}' on '{npc.name}' is missing CaseFactSO.",
                            "Assign a CaseFactSO.");
                        continue;
                    }

                    if (!seenFactIds.Add(entry.fact.Id))
                    {
                        report.Add(ValidationSeverity.Error, "DUPLICATE_KNOWLEDGE_FACT", npc, "fact",
                            $"NPC '{npc.Id}' has duplicate knowledge entries for fact '{entry.fact.Id}'.",
                            "Keep one KnowledgeEntry per fact per case.");
                    }

                    if (!factSet.Contains(entry.fact.Id))
                    {
                        report.Add(ValidationSeverity.Error, "FACT_OUTSIDE_CASE", npc, "fact",
                            $"KnowledgeEntry '{entry.knowledgeId}' on '{npc.Id}' references fact '{entry.fact.Id}' outside CaseDefinitionSO.facts.",
                            "Add the fact to CaseDefinitionSO.facts or scope entry.caseId properly.");
                    }

                    if (!string.IsNullOrWhiteSpace(entry.coverStory))
                    {
                        ValidateConditionSet(entry.coverStoryConditions, npc, $"knowledge[{k}].coverStoryConditions", factSet, report);
                    }

                    var seenLevels = new HashSet<DisclosureLevel>();
                    if (entry.disclosures == null || entry.disclosures.Count == 0)
                    {
                        report.Add(ValidationSeverity.Warning, "MISSING_DISCLOSURE", npc, "disclosures",
                            $"KnowledgeEntry '{entry.knowledgeId}' on '{npc.Id}' has no DisclosureEntry items.",
                            "Add at least one DisclosureEntry with explicit conditions.");
                        continue;
                    }

                    for (int d = 0; d < entry.disclosures.Count; d++)
                    {
                        DisclosureEntry disc = entry.disclosures[d];
                        if (disc == null) continue;

                        if (string.IsNullOrWhiteSpace(disc.disclosureId))
                        {
                            report.Add(ValidationSeverity.Error, "MISSING_ID", npc, "disclosureId",
                                $"DisclosureEntry {d} on '{entry.knowledgeId}' is missing disclosureId.",
                                "Assign a stable disclosureId.");
                        }
                        else if (!seenDisclosureIds.Add(disc.disclosureId))
                        {
                            report.Add(ValidationSeverity.Error, "DUPLICATE_DISCLOSURE_ID", npc, "disclosureId",
                                $"Duplicate disclosureId '{disc.disclosureId}' on '{npc.name}'.",
                                "Use unique disclosureId values.");
                        }

                        if (!seenLevels.Add(disc.level))
                        {
                            report.Add(ValidationSeverity.Error, "DUPLICATE_DISCLOSURE_LEVEL", npc, "level",
                                $"Duplicate disclosure level '{disc.level}' on '{entry.knowledgeId}'.",
                                "Keep at most one DisclosureEntry per level.");
                        }

                        if (disc.level == DisclosureLevel.None && disc.useCanonicalContent)
                        {
                            report.Add(ValidationSeverity.Error, "UNAUTHORIZED_CANONICAL_NONE", npc, "useCanonicalContent",
                                $"DisclosureEntry '{disc.disclosureId}' has level None but useCanonicalContent=true.",
                                "Disable useCanonicalContent on DisclosureLevel.None; use KnowledgeEntry.coverStory for denials.");
                        }

                        if (entry.knowledgeType == KnowledgeType.FalseBelief && disc.useCanonicalContent)
                        {
                            report.Add(ValidationSeverity.Error, "FALSE_BELIEF_EXPOSES_CANONICAL", npc, "useCanonicalContent",
                                $"FalseBelief entry '{entry.knowledgeId}' must not set useCanonicalContent=true.",
                                "Use personalBelief or authored disclosure content.");
                        }

                        if (disc.level != DisclosureLevel.None)
                        {
                            if (disc.conditions == null || !disc.conditions.HasConditions)
                            {
                                report.Add(ValidationSeverity.Error, "MISSING_DISCLOSURE_CONDITIONS", npc, "conditions",
                                    $"DisclosureEntry '{disc.disclosureId}' ({disc.level}) on '{npc.Id}' has empty conditions (will fail closed).",
                                    "Add at least one ConditionGroup to DisclosureEntry.conditions.");
                            }
                            else
                            {
                                ValidateConditionSet(disc.conditions, npc, $"knowledge[{k}].disclosures[{d}].conditions", factSet, report);
                            }

                            bool hasText = disc.useCanonicalContent
                                ? !string.IsNullOrWhiteSpace(entry.fact.content)
                                : !string.IsNullOrWhiteSpace(disc.content);
                            if (!hasText)
                            {
                                report.Add(ValidationSeverity.Error, "EMPTY_DISCLOSURE_CONTENT", npc, "content",
                                    $"DisclosureEntry '{disc.disclosureId}' on '{npc.Id}' resolves to empty text.",
                                    "Provide authored content or enable useCanonicalContent on a populated fact.");
                            }
                        }
                    }
                }
            }
        }

        private static void CheckRange(UnityEngine.Object asset, string field, float value, float min, float max, string code, ValidationReport report)
        {
            if (value < min || value > max || float.IsNaN(value))
            {
                report.Add(ValidationSeverity.Error, code, asset, field,
                    $"Value {value} for '{field}' is outside valid range [{min}, {max}].",
                    $"Clamp '{field}' to [{min}, {max}].");
            }
        }

        private static void ValidateFacts(CaseDefinitionSO caseDef, ValidationReport report)
        {
            if (caseDef.facts == null) return;
            for (int i = 0; i < caseDef.facts.Count; i++)
            {
                CaseFactSO fact = caseDef.facts[i];
                if (fact == null) continue;

                if (string.IsNullOrWhiteSpace(fact.content))
                {
                    report.Add(ValidationSeverity.Error, "EMPTY_FACT_CONTENT", fact, nameof(fact.content),
                        $"CaseFactSO '{fact.Id}' has empty canonical content.",
                        "Author concise canonical Vietnamese fact content.");
                }

                if (fact.structuredValue != null &&
                    fact.structuredValue.valueType != StructuredValueType.None &&
                    !fact.structuredValue.HasValidValue)
                {
                    ValidationSeverity sev = fact.structuredValue.requiredForCompletion
                        ? ValidationSeverity.Warning
                        : ValidationSeverity.Info;
                    report.Add(sev, "INCOMPLETE_STRUCTURED_VALUE", fact, nameof(fact.structuredValue),
                        $"Fact '{fact.Id}' ({fact.factTitle}) has unconfigured structured value '{fact.structuredValue.valueType}' (key: '{fact.structuredValue.key}').",
                        "Configure exactValue and enable isConfigured in the Inspector before final build; incomplete critical facts are excluded from canonical RAG indexing.");
                }
            }
        }

        private static void ValidateEvidence(CaseDefinitionSO caseDef, HashSet<string> factSet, ValidationReport report)
        {
            if (caseDef.evidence == null) return;

            var validLocationIds = new HashSet<string>(StringComparer.Ordinal);
            var grantedEvidenceIds = new HashSet<string>(StringComparer.Ordinal);
            if (caseDef.locations != null)
            {
                for (int l = 0; l < caseDef.locations.Count; l++)
                {
                    LocationData loc = caseDef.locations[l];
                    if (loc == null) continue;
                    if (!string.IsNullOrWhiteSpace(loc.locationId)) validLocationIds.Add(loc.locationId);
                    if (loc.collectibleEvidence == null) continue;
                    for (int e = 0; e < loc.collectibleEvidence.Count; e++)
                    {
                        if (loc.collectibleEvidence[e] != null) grantedEvidenceIds.Add(loc.collectibleEvidence[e].Id);
                    }
                }
            }

            if (caseDef.progression != null)
            {
                foreach (ProgressionRuleData rule in caseDef.progression)
                {
                    CollectGrantedEvidence(rule?.effects, grantedEvidenceIds);
                }
            }
            if (caseDef.deals != null)
            {
                foreach (DealSO deal in caseDef.deals)
                {
                    CollectGrantedEvidence(deal?.rewards, grantedEvidenceIds);
                }
            }

            for (int i = 0; i < caseDef.evidence.Count; i++)
            {
                EvidenceSO ev = caseDef.evidence[i];
                if (ev == null) continue;

                bool hasLocationSource = !string.IsNullOrWhiteSpace(ev.sourceLocationId) && validLocationIds.Contains(ev.sourceLocationId);
                bool hasGrantSource = grantedEvidenceIds.Contains(ev.Id);
                if (!hasLocationSource && !hasGrantSource)
                {
                    report.Add(ValidationSeverity.Error, "MISSING_EVIDENCE_SOURCE", ev, nameof(ev.sourceLocationId),
                        $"Evidence '{ev.Id}' ({ev.evidenceTitle}) has no valid sourceLocationId, collectible location entry, or GrantEvidenceAccess effect.",
                        "Set sourceLocationId matching a LocationData in CaseDefinitionSO.locations or add a GrantEvidenceAccess reward.");
                }

                if (ev.usesPlaceholderMedia || (ev.image == null && ev.mediaAsset == null))
                {
                    report.Add(ValidationSeverity.Info, "PLACEHOLDER_MEDIA", ev, nameof(ev.mediaAsset),
                        $"Evidence '{ev.Id}' uses placeholder or unassigned media reference.",
                        "Assign final sprite/video asset when art assets are ready.");
                }

                if (ev.relatedFacts != null)
                {
                    for (int f = 0; f < ev.relatedFacts.Count; f++)
                    {
                        CaseFactSO fact = ev.relatedFacts[f];
                        if (fact != null && !factSet.Contains(fact.Id))
                        {
                            report.Add(ValidationSeverity.Error, "FACT_OUTSIDE_CASE", ev, nameof(ev.relatedFacts),
                                $"Evidence '{ev.Id}' references fact '{fact.Id}' outside CaseDefinitionSO.facts.",
                                "Add the fact to CaseDefinitionSO.facts.");
                        }
                    }
                }

                if (ev.analysisStages != null)
                {
                    for (int s = 0; s < ev.analysisStages.Count; s++)
                    {
                        EvidenceAnalysisStage st = ev.analysisStages[s];
                        if (st?.analysisConditions != null && st.analysisConditions.HasConditions)
                        {
                            ValidateConditionSet(st.analysisConditions, ev, $"analysisStages[{s}].analysisConditions", factSet, report);
                        }
                    }
                }

                CheckHiddenInfoLeakInPublicEvidence(ev, caseDef.facts, report);
            }
        }

        private static void CollectGrantedEvidence(List<GameplayEffect> effects, HashSet<string> target)
        {
            if (effects == null) return;
            for (int i = 0; i < effects.Count; i++)
            {
                GameplayEffect eff = effects[i];
                if (eff != null && eff.effectType == GameplayEffectType.GrantEvidenceAccess)
                {
                    string id = eff.ResolveTargetId();
                    if (!string.IsNullOrWhiteSpace(id)) target.Add(id);
                }
            }
        }

        private static void CheckHiddenInfoLeakInPublicEvidence(EvidenceSO ev, List<CaseFactSO> caseFacts, ValidationReport report)
        {
            if (caseFacts == null) return;
            for (int f = 0; f < caseFacts.Count; f++)
            {
                CaseFactSO fact = caseFacts[f];
                if (fact == null || fact.structuredValue == null || !fact.structuredValue.HasValidValue) continue;
                if (fact.category != FactCategory.Secret && fact.structuredValue.valueType != StructuredValueType.Password) continue;

                string secret = fact.structuredValue.exactValue.Trim();
                if (secret.Length < 3) continue;

                if (!string.IsNullOrWhiteSpace(ev.publicDescription) &&
                    ev.publicDescription.IndexOf(secret, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    report.Add(ValidationSeverity.Warning, "HIDDEN_INFO_IN_PUBLIC_EVIDENCE", ev, nameof(ev.publicDescription),
                        $"Evidence '{ev.Id}' publicDescription appears to contain secret value from fact '{fact.Id}'.",
                        "Move hidden details to internalMetadataNotes or a gated EvidenceAnalysisStage.");
                }
            }
        }

        private static void ValidateDeals(CaseDefinitionSO caseDef, HashSet<string> factSet, ValidationReport report)
        {
            if (caseDef.deals == null) return;

            for (int i = 0; i < caseDef.deals.Count; i++)
            {
                DealSO deal = caseDef.deals[i];
                if (deal == null) continue;

                if (deal.targetNPC == null)
                {
                    report.Add(ValidationSeverity.Error, "MISSING_REFERENCE", deal, nameof(deal.targetNPC),
                        $"Deal '{deal.Id}' has no targetNPC.",
                        "Assign the negotiating NPCProfileSO.");
                }

                if (deal.initialPrice < 0 || deal.minimumPrice < 0 || deal.maximumPrice < 0)
                {
                    report.Add(ValidationSeverity.Error, "INVALID_DEAL_PRICE", deal, nameof(deal.initialPrice),
                        $"Deal '{deal.Id}' has negative price configuration.",
                        "Set all deal prices >= 0.");
                }
                else if (deal.minimumPrice > deal.maximumPrice && deal.maximumPrice > 0)
                {
                    report.Add(ValidationSeverity.Error, "INVALID_DEAL_PRICE", deal, nameof(deal.minimumPrice),
                        $"Deal '{deal.Id}' minimumPrice ({deal.minimumPrice}) exceeds maximumPrice ({deal.maximumPrice}).",
                        "Ensure minimumPrice <= initialPrice <= maximumPrice.");
                }
                else if (deal.allowCounterOffer && deal.maximumPrice > 0 &&
                         (deal.initialPrice < deal.minimumPrice || deal.initialPrice > deal.maximumPrice))
                {
                    report.Add(ValidationSeverity.Error, "INVALID_DEAL_PRICE", deal, nameof(deal.initialPrice),
                        $"Deal '{deal.Id}' initialPrice ({deal.initialPrice}) must lie within [{deal.minimumPrice}, {deal.maximumPrice}].",
                        "Adjust initialPrice, minimumPrice, or maximumPrice.");
                }

                if (deal.acceptanceConditions == null || !deal.acceptanceConditions.HasConditions)
                {
                    report.Add(ValidationSeverity.Warning, "MISSING_DEAL_CONDITIONS", deal, nameof(deal.acceptanceConditions),
                        $"Deal '{deal.Id}' has empty acceptanceConditions.",
                        "Configure explicit ConditionSet for deterministic negotiation.");
                }
                else
                {
                    ValidateConditionSet(deal.acceptanceConditions, deal, nameof(deal.acceptanceConditions), factSet, report);
                }

                if (deal.fulfillmentConditions == null || !deal.fulfillmentConditions.HasConditions)
                {
                    report.Add(ValidationSeverity.Warning, "MISSING_DEAL_CONDITIONS", deal, nameof(deal.fulfillmentConditions),
                        $"Deal '{deal.Id}' has empty fulfillmentConditions.",
                        "Configure explicit ConditionSet for deterministic fulfillment.");
                }
                else
                {
                    ValidateConditionSet(deal.fulfillmentConditions, deal, nameof(deal.fulfillmentConditions), factSet, report);
                }

                if (deal.authorizedFacts != null)
                {
                    for (int f = 0; f < deal.authorizedFacts.Count; f++)
                    {
                        CaseFactSO fact = deal.authorizedFacts[f];
                        if (fact != null && !factSet.Contains(fact.Id))
                        {
                            report.Add(ValidationSeverity.Error, "FACT_OUTSIDE_CASE", deal, nameof(deal.authorizedFacts),
                                $"Deal '{deal.Id}' authorizes fact '{fact.Id}' outside CaseDefinitionSO.facts.",
                                "Add the fact to CaseDefinitionSO.facts.");
                        }
                    }
                }

                if (deal.rewards != null)
                {
                    for (int r = 0; r < deal.rewards.Count; r++)
                    {
                        GameplayEffect eff = deal.rewards[r];
                        if (eff == null)
                        {
                            report.Add(ValidationSeverity.Error, "INVALID_DEAL_REWARD", deal, nameof(deal.rewards),
                                $"Null reward effect at index {r} in Deal '{deal.Id}'.",
                                "Remove or populate the reward entry.");
                        }
                        else if (eff.effectType != GameplayEffectType.ModifyCurrency &&
                                 eff.effectType != GameplayEffectType.ReputationDelta &&
                                 string.IsNullOrWhiteSpace(eff.ResolveTargetId()))
                        {
                            report.Add(ValidationSeverity.Error, "INVALID_DEAL_REWARD", deal, nameof(deal.rewards),
                                $"Deal '{deal.Id}' reward '{eff.effectType}' has no target asset or targetId.",
                                "Specify targetAsset or targetId.");
                        }
                    }
                }
            }
        }

        private static void ValidateConditionSet(
            ConditionSet set,
            UnityEngine.Object owner,
            string fieldName,
            HashSet<string> factSet,
            ValidationReport report)
        {
            if (set == null || set.anyOf == null) return;
            for (int g = 0; g < set.anyOf.Count; g++)
            {
                ConditionGroup grp = set.anyOf[g];
                if (grp == null || grp.allOf == null || grp.allOf.Count == 0)
                {
                    report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                        $"Empty ConditionGroup at '{fieldName}.anyOf[{g}]'.",
                        "Add at least one ConditionData or remove the empty group.");
                    continue;
                }

                for (int c = 0; c < grp.allOf.Count; c++)
                {
                    ValidateConditionData(grp.allOf[c], owner, $"{fieldName}.anyOf[{g}].allOf[{c}]", factSet, report);
                }
            }
        }

        private static void ValidateConditionData(
            ConditionData cond,
            UnityEngine.Object owner,
            string fieldName,
            HashSet<string> factSet,
            ValidationReport report)
        {
            if (cond == null)
            {
                report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                    $"Null ConditionData at '{fieldName}'.",
                    "Assign a valid ConditionData.");
                return;
            }

            switch (cond.type)
            {
                case ConditionType.HasEvidence:
                case ConditionType.EvidencePresented:
                case ConditionType.EvidenceAnalyzed:
                    if (cond.evidence == null)
                    {
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                            $"Condition '{cond.type}' at '{fieldName}' is missing EvidenceSO reference.",
                            "Assign ConditionData.evidence.");
                    }
                    break;
                case ConditionType.DealAccepted:
                case ConditionType.DealFulfilled:
                    if (cond.deal == null)
                    {
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                            $"Condition '{cond.type}' at '{fieldName}' is missing DealSO reference.",
                            "Assign ConditionData.deal.");
                    }
                    break;
                case ConditionType.FactDiscovered:
                    if (cond.fact == null)
                    {
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                            $"Condition 'FactDiscovered' at '{fieldName}' is missing CaseFactSO reference.",
                            "Assign ConditionData.fact.");
                    }
                    else if (!factSet.Contains(cond.fact.Id))
                    {
                        report.Add(ValidationSeverity.Error, "FACT_OUTSIDE_CASE", owner, fieldName,
                            $"Condition at '{fieldName}' references fact '{cond.fact.Id}' outside CaseDefinitionSO.facts.",
                            "Add the fact to CaseDefinitionSO.facts.");
                    }
                    break;
                case ConditionType.HasAbility:
                    if (string.IsNullOrWhiteSpace(cond.requiredAbilityId))
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                            $"Condition 'HasAbility' at '{fieldName}' has empty requiredAbilityId.", "Set requiredAbilityId.");
                    break;
                case ConditionType.ObjectiveCompleted:
                    if (string.IsNullOrWhiteSpace(cond.requiredObjectiveId))
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                            $"Condition 'ObjectiveCompleted' at '{fieldName}' has empty requiredObjectiveId.", "Set requiredObjectiveId.");
                    break;
                case ConditionType.LocationVisited:
                    if (string.IsNullOrWhiteSpace(cond.requiredLocationId))
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                            $"Condition 'LocationVisited' at '{fieldName}' has empty requiredLocationId.", "Set requiredLocationId.");
                    break;
                case ConditionType.InteractionCompleted:
                    if (string.IsNullOrWhiteSpace(cond.requiredInteractionId))
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", owner, fieldName,
                            $"Condition 'InteractionCompleted' at '{fieldName}' has empty requiredInteractionId.", "Set requiredInteractionId.");
                    break;
            }
        }

        private static void ValidateProgressionObjectivesEndings(CaseDefinitionSO caseDef, HashSet<string> factSet, ValidationReport report)
        {
            if (caseDef.progression != null)
            {
                for (int i = 0; i < caseDef.progression.Count; i++)
                {
                    ProgressionRuleData rule = caseDef.progression[i];
                    if (rule == null) continue;
                    if (rule.conditions == null || !rule.conditions.HasConditions)
                    {
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", caseDef, nameof(caseDef.progression),
                            $"ProgressionRule '{rule.ruleId}' has empty conditions.",
                            "Add ConditionData to ProgressionRuleData.conditions.");
                    }
                    else
                    {
                        ValidateConditionSet(rule.conditions, caseDef, $"progression[{i}].conditions", factSet, report);
                    }
                }
            }

            if (caseDef.objectives != null)
            {
                var byId = new Dictionary<string, ObjectiveData>(StringComparer.Ordinal);
                for (int i = 0; i < caseDef.objectives.Count; i++)
                {
                    ObjectiveData obj = caseDef.objectives[i];
                    if (obj == null) continue;
                    if (!string.IsNullOrWhiteSpace(obj.objectiveId)) byId[obj.objectiveId] = obj;
                    if (obj.completionConditions == null || !obj.completionConditions.HasConditions)
                    {
                        report.Add(ValidationSeverity.Error, "MISSING_OBJECTIVE_CONDITION", caseDef, nameof(caseDef.objectives),
                            $"Objective '{obj.objectiveId}' has empty completionConditions.",
                            "Assign completionConditions.");
                    }
                    else
                    {
                        ValidateConditionSet(obj.completionConditions, caseDef, $"objectives[{i}].completionConditions", factSet, report);
                    }
                }

                var visiting = new HashSet<string>(StringComparer.Ordinal);
                var visited = new HashSet<string>(StringComparer.Ordinal);
                foreach (ObjectiveData obj in byId.Values)
                {
                    if (HasObjectiveCycle(obj, byId, visiting, visited))
                    {
                        report.Add(ValidationSeverity.Error, "CIRCULAR_PROGRESSION", caseDef, nameof(caseDef.objectives),
                            $"Circular prerequisite dependency detected on objective '{obj.objectiveId}'.",
                            "Remove cyclic prerequisiteObjectiveIds.");
                    }
                }
            }

            if (caseDef.endings != null)
            {
                for (int i = 0; i < caseDef.endings.Count; i++)
                {
                    EndingData end = caseDef.endings[i];
                    if (end == null) continue;
                    if (end.endingConditions == null || !end.endingConditions.HasConditions)
                    {
                        report.Add(ValidationSeverity.Error, "INVALID_CONDITION", caseDef, nameof(caseDef.endings),
                            $"Ending '{end.endingId}' has empty endingConditions.",
                            "Assign endingConditions.");
                    }
                    else
                    {
                        ValidateConditionSet(end.endingConditions, caseDef, $"endings[{i}].endingConditions", factSet, report);
                    }
                }
            }
        }

        private static bool HasObjectiveCycle(
            ObjectiveData node,
            Dictionary<string, ObjectiveData> map,
            HashSet<string> visiting,
            HashSet<string> visited)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.objectiveId)) return false;
            if (visiting.Contains(node.objectiveId)) return true;
            if (visited.Contains(node.objectiveId)) return false;

            visiting.Add(node.objectiveId);
            if (node.prerequisiteObjectiveIds != null)
            {
                for (int i = 0; i < node.prerequisiteObjectiveIds.Count; i++)
                {
                    if (map.TryGetValue(node.prerequisiteObjectiveIds[i], out ObjectiveData prereq) &&
                        HasObjectiveCycle(prereq, map, visiting, visited))
                    {
                        return true;
                    }
                }
            }
            visiting.Remove(node.objectiveId);
            visited.Add(node.objectiveId);
            return false;
        }

        private static void ValidateReachability(CaseDefinitionSO caseDef, ValidationReport report)
        {
            var reachableNPCs = new HashSet<string>(StringComparer.Ordinal);
            var reachableLocations = new HashSet<string>(StringComparer.Ordinal);

            if (caseDef.initialNPCs != null)
            {
                foreach (NPCProfileSO npc in caseDef.initialNPCs)
                {
                    if (npc != null && !string.IsNullOrWhiteSpace(npc.Id)) reachableNPCs.Add(npc.Id);
                }
            }

            if (caseDef.initialLocationIds != null)
            {
                foreach (string locId in caseDef.initialLocationIds)
                {
                    if (!string.IsNullOrWhiteSpace(locId)) reachableLocations.Add(locId.Trim());
                }
            }

            bool changed = true;
            int guard = 0;
            while (changed && guard++ < 32)
            {
                changed = false;
                if (caseDef.locations != null)
                {
                    foreach (LocationData loc in caseDef.locations)
                    {
                        if (loc == null || !reachableLocations.Contains(loc.locationId)) continue;
                        if (loc.availableNPCs == null) continue;
                        foreach (NPCProfileSO npc in loc.availableNPCs)
                        {
                            if (npc != null && !string.IsNullOrWhiteSpace(npc.Id) && reachableNPCs.Add(npc.Id))
                            {
                                changed = true;
                            }
                        }
                    }
                }

                if (caseDef.progression != null)
                {
                    foreach (ProgressionRuleData rule in caseDef.progression)
                    {
                        if (rule?.effects != null && CollectReachableEffects(rule.effects, reachableNPCs, reachableLocations))
                            changed = true;
                    }
                }

                if (caseDef.deals != null)
                {
                    foreach (DealSO deal in caseDef.deals)
                    {
                        if (deal?.rewards != null && CollectReachableEffects(deal.rewards, reachableNPCs, reachableLocations))
                            changed = true;
                    }
                }

                if (caseDef.objectives != null)
                {
                    foreach (ObjectiveData obj in caseDef.objectives)
                    {
                        if (obj?.completionEffects != null && CollectReachableEffects(obj.completionEffects, reachableNPCs, reachableLocations))
                            changed = true;
                    }
                }
            }

            if (caseDef.npcs != null)
            {
                foreach (NPCProfileSO npc in caseDef.npcs)
                {
                    if (npc != null && !reachableNPCs.Contains(npc.Id))
                    {
                        report.Add(ValidationSeverity.Error, "UNREACHABLE_NPC", npc, nameof(caseDef.npcs),
                            $"NPC '{npc.Id}' ({npc.DisplayName}) has no initial or progression unlock path.",
                            "Add to initialNPCs, a reachable LocationData, or a ProgressionRuleData UnlockNPC effect.");
                    }
                }
            }

            var reachableFacts = new HashSet<string>(StringComparer.Ordinal);
            if (caseDef.npcs != null)
            {
                foreach (NPCProfileSO npc in caseDef.npcs)
                {
                    if (npc == null || !reachableNPCs.Contains(npc.Id) || npc.knowledge == null) continue;
                    foreach (KnowledgeEntry entry in npc.knowledge)
                    {
                        if (entry?.fact != null && NPCProfileSO.IsEntryInCase(entry, caseDef.Id) &&
                            entry.disclosures != null && entry.disclosures.Count > 0)
                        {
                            reachableFacts.Add(entry.fact.Id);
                        }
                    }
                }
            }

            if (caseDef.evidence != null)
            {
                foreach (EvidenceSO ev in caseDef.evidence)
                {
                    if (ev?.relatedFacts == null) continue;
                    foreach (CaseFactSO f in ev.relatedFacts)
                    {
                        if (f != null) reachableFacts.Add(f.Id);
                    }
                }
            }

            if (caseDef.facts != null)
            {
                foreach (CaseFactSO fact in caseDef.facts)
                {
                    if (fact != null && !reachableFacts.Contains(fact.Id))
                    {
                        report.Add(ValidationSeverity.Error, "UNREACHABLE_FACT", fact, nameof(caseDef.facts),
                            $"CaseFact '{fact.Id}' is not attached to any reachable NPC knowledge entry or EvidenceSO.",
                            "Assign the fact to an NPCProfileSO.knowledge entry or EvidenceSO.relatedFacts.");
                    }
                }
            }
        }

        private static bool CollectReachableEffects(
            List<GameplayEffect> effects,
            HashSet<string> reachableNPCs,
            HashSet<string> reachableLocations)
        {
            bool changed = false;
            for (int i = 0; i < effects.Count; i++)
            {
                GameplayEffect eff = effects[i];
                if (eff == null) continue;
                string id = eff.ResolveTargetId();
                if (string.IsNullOrWhiteSpace(id)) continue;

                if (eff.effectType == GameplayEffectType.UnlockNPC && reachableNPCs.Add(id)) changed = true;
                else if (eff.effectType == GameplayEffectType.UnlockLocation && reachableLocations.Add(id)) changed = true;
            }
            return changed;
        }

        private static void ValidateRAGDocuments(CaseDefinitionSO caseDef, ValidationReport report)
        {
            var builder = new RAGDocumentBuilder();
            IReadOnlyList<RAGDocument> docs = builder.Build(caseDef);
            var seen = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < docs.Count; i++)
            {
                RAGDocument doc = docs[i];
                if (!seen.Add(doc.documentId))
                {
                    report.Add(ValidationSeverity.Error, "DUPLICATE_RAG_DOCUMENT_ID", caseDef, "RAGDocumentBuilder",
                        $"Duplicate RAG documentId '{doc.documentId}'.",
                        "Ensure unique knowledgeId and disclosureId values.");
                }

                if (string.IsNullOrWhiteSpace(doc.content))
                {
                    report.Add(ValidationSeverity.Error, "EMPTY_RAG_CONTENT", caseDef, "RAGDocumentBuilder",
                        $"RAG document '{doc.documentId}' has empty content.",
                        "Fix the source asset text.");
                }
            }
        }
    }
}
