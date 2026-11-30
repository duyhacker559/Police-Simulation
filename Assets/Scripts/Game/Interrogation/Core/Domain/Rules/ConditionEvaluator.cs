using System;
using System.Collections.Generic;

namespace PoliceSimulation.Interrogation
{
    public static class ConditionEvaluator
    {
        public static bool IsClaimEligible(
            ClaimData claim,
            TurnSnapshot snapshot,
            int effectiveFear,
            int effectiveTrust,
            int effectiveAnger,
            string newlyPresentedEvidenceId,
            string newlyVerifiedContradictionClaimId,
            DealInstance newlyUpdatedDeal,
            out string diagnosticError)
        {
            diagnosticError = null;
            if (claim == null)
            {
                diagnosticError = "Null claim.";
                return false;
            }

            if (claim.isPublic)
                return true;

            if (claim.anyOf == null || claim.anyOf.Count == 0)
            {
                diagnosticError = $"Claim '{claim.claimId}' is not public and has empty/missing anyOf conditions.";
                return false;
            }

            foreach (var group in claim.anyOf)
            {
                if (group == null || group.allOf == null || group.allOf.Count == 0)
                {
                    diagnosticError = $"Claim '{claim.claimId}' has an empty allOf condition group.";
                    continue;
                }

                bool groupPassed = true;
                foreach (var pred in group.allOf)
                {
                    if (!EvaluatePredicate(
                            pred,
                            snapshot,
                            effectiveFear,
                            effectiveTrust,
                            effectiveAnger,
                            newlyPresentedEvidenceId,
                            newlyVerifiedContradictionClaimId,
                            newlyUpdatedDeal,
                            out string predErr))
                    {
                        if (!string.IsNullOrEmpty(predErr))
                            diagnosticError = predErr;
                        groupPassed = false;
                        break;
                    }
                }

                if (groupPassed)
                    return true;
            }

            return false;
        }

        private static bool EvaluatePredicate(
            ConditionPredicateData pred,
            TurnSnapshot snapshot,
            int fear,
            int trust,
            int anger,
            string newlyPresentedEvidenceId,
            string newlyVerifiedContradictionClaimId,
            DealInstance newlyUpdatedDeal,
            out string diagnosticError)
        {
            diagnosticError = null;
            if (pred == null)
            {
                diagnosticError = "Null predicate.";
                return false;
            }

            switch (pred.kind)
            {
                case ConditionKind.Public:
                    return true;

                case ConditionKind.MinTrust:
                    return trust >= pred.value;

                case ConditionKind.MinFear:
                    return fear >= pred.value;

                case ConditionKind.MaxAnger:
                    return anger <= pred.value;

                case ConditionKind.EvidenceCollected:
                    if (string.IsNullOrEmpty(pred.targetId))
                    {
                        diagnosticError = "EvidenceCollected predicate missing targetId.";
                        return false;
                    }
                    return snapshot.caseStateClone.collectedEvidence.ContainsKey(pred.targetId);

                case ConditionKind.EvidencePresented:
                    if (string.IsNullOrEmpty(pred.targetId))
                    {
                        diagnosticError = "EvidencePresented predicate missing targetId.";
                        return false;
                    }
                    if (newlyPresentedEvidenceId == pred.targetId)
                        return true;
                    foreach (var p in snapshot.caseStateClone.evidencePresentations)
                    {
                        if (p.npcPersistentId == snapshot.npcStateClone.npcPersistentId && p.evidenceId == pred.targetId)
                            return true;
                    }
                    return false;

                case ConditionKind.DealState:
                    if (string.IsNullOrEmpty(pred.targetId))
                    {
                        diagnosticError = "DealState predicate missing targetId.";
                        return false;
                    }
                    if (newlyUpdatedDeal != null &&
                        newlyUpdatedDeal.dealDefinitionId == pred.targetId &&
                        newlyUpdatedDeal.npcPersistentId == snapshot.npcStateClone.npcPersistentId &&
                        newlyUpdatedDeal.status == pred.expectedDealState)
                    {
                        return true;
                    }
                    foreach (var d in snapshot.caseStateClone.dealInstances)
                    {
                        if (d.dealDefinitionId == pred.targetId &&
                            d.npcPersistentId == snapshot.npcStateClone.npcPersistentId &&
                            d.status == pred.expectedDealState)
                        {
                            return true;
                        }
                    }
                    return false;

                case ConditionKind.ClaimDisclosed:
                    if (string.IsNullOrEmpty(pred.targetId))
                    {
                        diagnosticError = "ClaimDisclosed predicate missing targetId.";
                        return false;
                    }
                    return snapshot.npcStateClone.disclosedClaimIds.Contains(pred.targetId);

                case ConditionKind.ContradictionVerified:
                    if (string.IsNullOrEmpty(pred.targetId))
                    {
                        diagnosticError = "ContradictionVerified predicate missing targetId.";
                        return false;
                    }
                    return newlyVerifiedContradictionClaimId == pred.targetId ||
                           snapshot.npcStateClone.verifiedContradictionClaimIds.Contains(pred.targetId);

                default:
                    diagnosticError = $"Unsupported ConditionKind: {pred.kind}";
                    return false;
            }
        }
    }
}
