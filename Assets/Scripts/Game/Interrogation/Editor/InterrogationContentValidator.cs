using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PoliceSimulation.Interrogation.Editor
{
    public static class InterrogationContentValidator
    {
        public static List<string> Validate(CaseData caseData)
        {
            var errors = new List<string>();
            if (caseData == null)
            {
                errors.Add("CaseData is null.");
                return errors;
            }

            var topicIds = new HashSet<string>();
            foreach (var t in caseData.topics)
            {
                if (string.IsNullOrEmpty(t.topicId)) errors.Add("Topic with empty topicId.");
                else if (!topicIds.Add(t.topicId)) errors.Add($"Duplicate topicId '{t.topicId}'.");
            }

            var factIds = new HashSet<string>();
            foreach (var f in caseData.facts)
            {
                if (string.IsNullOrEmpty(f.factId)) errors.Add("Fact with empty factId.");
                else if (!factIds.Add(f.factId)) errors.Add($"Duplicate factId '{f.factId}'.");
            }

            var dealIds = new HashSet<string>();
            foreach (var d in caseData.deals)
            {
                if (string.IsNullOrEmpty(d.dealDefinitionId)) errors.Add("Deal with empty dealDefinitionId.");
                else if (!dealIds.Add(d.dealDefinitionId)) errors.Add($"Duplicate dealDefinitionId '{d.dealDefinitionId}'.");
                if (string.IsNullOrEmpty(d.fulfillmentEvent))
                    errors.Add($"Deal '{d.dealDefinitionId}' has no fulfillmentEvent.");
            }

            var evidenceIds = new HashSet<string>();
            foreach (var e in caseData.evidences)
            {
                if (string.IsNullOrEmpty(e.evidenceId)) errors.Add("Evidence with empty evidenceId.");
                else if (!evidenceIds.Add(e.evidenceId)) errors.Add($"Duplicate evidenceId '{e.evidenceId}'.");
            }

            var claimIds = new HashSet<string>();
            var variantIds = new HashSet<string>();
            foreach (var c in caseData.claims)
            {
                if (string.IsNullOrEmpty(c.claimId))
                {
                    errors.Add("Claim with empty claimId.");
                    continue;
                }
                if (!claimIds.Add(c.claimId)) errors.Add($"Duplicate claimId '{c.claimId}'.");

                if (!string.IsNullOrEmpty(c.relatedFactId) && !factIds.Contains(c.relatedFactId))
                    errors.Add($"Claim '{c.claimId}' references unknown fact '{c.relatedFactId}'.");

                if (!string.IsNullOrEmpty(c.topicId) && !topicIds.Contains(c.topicId))
                    errors.Add($"Claim '{c.claimId}' references unknown topic '{c.topicId}'.");

                if (!c.isPublic && (c.anyOf == null || c.anyOf.Count == 0))
                    errors.Add($"Non-public claim '{c.claimId}' has empty anyOf conditions.");

                if (c.authoredVariants == null || c.authoredVariants.Count == 0)
                    errors.Add($"Claim '{c.claimId}' has no authoredVariants.");
                else
                {
                    foreach (var v in c.authoredVariants)
                    {
                        if (string.IsNullOrEmpty(v.variantId))
                            errors.Add($"Claim '{c.claimId}' has variant with empty variantId.");
                        else if (!variantIds.Add(v.variantId))
                            errors.Add($"Duplicate variantId '{v.variantId}'.");
                    }
                }
            }

            // Evidence mappings
            foreach (var e in caseData.evidences)
            {
                foreach (var cid in e.contradictsClaimIds)
                    if (!claimIds.Contains(cid)) errors.Add($"Evidence '{e.evidenceId}' contradicts unknown claim '{cid}'.");
                foreach (var cid in e.supportsClaimIds)
                    if (!claimIds.Contains(cid)) errors.Add($"Evidence '{e.evidenceId}' supports unknown claim '{cid}'.");
            }

            // NPC profiles
            var profileIds = new HashSet<string>();
            foreach (var p in caseData.npcProfiles)
            {
                if (string.IsNullOrEmpty(p.npcDefinitionId)) errors.Add("Profile with empty npcDefinitionId.");
                else if (!profileIds.Add(p.npcDefinitionId)) errors.Add($"Duplicate npcDefinitionId '{p.npcDefinitionId}'.");

                foreach (var cid in p.knownClaimIds)
                {
                    if (!claimIds.Contains(cid))
                        errors.Add($"Profile '{p.npcDefinitionId}' references unknown claim '{cid}'.");
                }
            }

            return errors;
        }

        [MenuItem("Tools/Interrogation/Validate Warehouse Case")]
        public static void ValidateWarehouseCaseMenu()
        {
            var caseData = WarehouseCaseFactory.CreateWarehouseCase();
            var errors = Validate(caseData);
            if (errors.Count == 0)
                Debug.Log("[InterrogationValidator] Warehouse Case passed validation with 0 errors.");
            else
                Debug.LogError($"[InterrogationValidator] Found {errors.Count} errors:\n" + string.Join("\n", errors));
        }
    }
}
