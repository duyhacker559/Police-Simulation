using UnityEngine;

namespace PoliceSimulation.Interrogation.Integration
{
    public static class EvidenceCollectionAdapter
    {
        public static bool TryRecordCollectedEvidence(string evidenceId, Player collector, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(evidenceId))
            {
                error = "Empty evidenceId.";
                return false;
            }

            string playerId = collector != null && collector.Object != null
                ? $"player_{collector.Object.InputAuthority.PlayerId}"
                : "player_host";

            var store = InterrogationServiceLocator.Instance.Store;
            var evDef = EvidenceRules.FindEvidence(store.CaseData, evidenceId);
            if (evDef == null)
            {
                // Evidence not part of the interrogation case; allow legacy EvidenceItem flow
                return true;
            }

            string eventId = $"collect_{evidenceId}";
            if (store.HasEvidence(evidenceId))
                return true;

            bool ok = store.TryCollectEvidence(evidenceId, playerId, eventId, Time.time);
            if (!ok)
                error = $"Failed to record evidence '{evidenceId}' into ledger.";
            return ok;
        }
    }
}
