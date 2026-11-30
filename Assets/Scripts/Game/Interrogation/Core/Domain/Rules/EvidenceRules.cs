using System;

namespace PoliceSimulation.Interrogation
{
    public static class EvidenceRules
    {
        public static EvidenceData FindEvidence(CaseData caseData, string evidenceId)
        {
            if (caseData == null || caseData.evidences == null || string.IsNullOrEmpty(evidenceId))
                return null;
            return caseData.evidences.Find(e => e.evidenceId == evidenceId);
        }

        public static bool IsCollected(CaseRuntimeState caseState, string evidenceId)
        {
            return caseState != null &&
                   !string.IsNullOrEmpty(evidenceId) &&
                   caseState.collectedEvidence.ContainsKey(evidenceId);
        }

        public static bool WasPresentedToNpc(CaseRuntimeState caseState, string npcPersistentId, string evidenceId)
        {
            if (caseState == null || string.IsNullOrEmpty(npcPersistentId) || string.IsNullOrEmpty(evidenceId))
                return false;
            foreach (var p in caseState.evidencePresentations)
            {
                if (p.npcPersistentId == npcPersistentId && p.evidenceId == evidenceId)
                    return true;
            }
            return false;
        }

        public static bool TryEvaluatePresentation(
            TurnSnapshot snapshot,
            string evidenceId,
            string turnId,
            out bool isFirstPresentation,
            out bool isRelevant,
            out string contradictedClaimId,
            out EvidencePresentationEntry presentationEntry,
            out string error)
        {
            isFirstPresentation = false;
            isRelevant = false;
            contradictedClaimId = null;
            presentationEntry = null;
            error = null;

            var ev = FindEvidence(snapshot.caseData, evidenceId);
            if (ev == null)
            {
                error = $"Unknown evidenceId '{evidenceId}'.";
                return false;
            }

            if (!IsCollected(snapshot.caseStateClone, evidenceId))
            {
                error = $"Evidence '{evidenceId}' has not been collected by the team.";
                return false;
            }

            isFirstPresentation = !WasPresentedToNpc(
                snapshot.caseStateClone,
                snapshot.npcStateClone.npcPersistentId,
                evidenceId);

            isRelevant = (ev.contradictsClaimIds != null && ev.contradictsClaimIds.Count > 0) ||
                         (ev.supportsClaimIds != null && ev.supportsClaimIds.Count > 0) ||
                         (ev.relatedTopicIds != null && ev.relatedTopicIds.Count > 0);

            if (ev.contradictsClaimIds != null)
            {
                foreach (var claimId in ev.contradictsClaimIds)
                {
                    if (snapshot.npcStateClone.disclosedClaimIds.Contains(claimId))
                    {
                        contradictedClaimId = claimId;
                        break;
                    }
                }
            }

            if (isFirstPresentation)
            {
                presentationEntry = new EvidencePresentationEntry
                {
                    presentationEventId = $"pres_{snapshot.npcStateClone.npcPersistentId}_{evidenceId}",
                    npcPersistentId = snapshot.npcStateClone.npcPersistentId,
                    evidenceId = evidenceId,
                    presentedByPlayerId = snapshot.session.playerPersistentId,
                    turnId = turnId,
                    presentedAtGameTime = snapshot.currentGameTime
                };
            }

            return true;
        }
    }
}
