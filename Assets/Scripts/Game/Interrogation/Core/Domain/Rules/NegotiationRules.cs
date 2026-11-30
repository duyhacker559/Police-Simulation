using System;

namespace PoliceSimulation.Interrogation
{
    public static class NegotiationRules
    {
        public static DealData FindDealDefinition(CaseData caseData, string dealDefinitionId)
        {
            if (caseData == null || caseData.deals == null || string.IsNullOrEmpty(dealDefinitionId))
                return null;
            return caseData.deals.Find(d => d.dealDefinitionId == dealDefinitionId);
        }

        public static DealInstance FindActiveDeal(CaseRuntimeState caseState, string npcPersistentId, string dealDefinitionId)
        {
            if (caseState == null || caseState.dealInstances == null) return null;
            return caseState.dealInstances.Find(d =>
                d.npcPersistentId == npcPersistentId &&
                d.dealDefinitionId == dealDefinitionId &&
                (d.status == DealStatus.Proposed || d.status == DealStatus.Accepted));
        }

        public static DealInstance FindDealById(CaseRuntimeState caseState, string dealInstanceId)
        {
            if (caseState == null || caseState.dealInstances == null) return null;
            return caseState.dealInstances.Find(d => d.dealInstanceId == dealInstanceId);
        }

        public static bool CanAcceptDeal(
            DealData dealDef,
            TurnSnapshot snapshot,
            int effectiveTrust,
            out string rejectionReason)
        {
            rejectionReason = null;
            if (dealDef == null)
            {
                rejectionReason = "Deal definition not found.";
                return false;
            }

            if (snapshot.npcProfile != null &&
                snapshot.npcProfile.availableDealIds != null &&
                snapshot.npcProfile.availableDealIds.Count > 0 &&
                !snapshot.npcProfile.availableDealIds.Contains(dealDef.dealDefinitionId))
            {
                rejectionReason = "NPC is not interested in this deal.";
                return false;
            }

            if (!string.IsNullOrEmpty(dealDef.requiredCapability) &&
                !snapshot.caseStateClone.playerCapabilities.Contains(dealDef.requiredCapability))
            {
                rejectionReason = $"Missing required capability '{dealDef.requiredCapability}'.";
                return false;
            }

            if (effectiveTrust < dealDef.minTrustToAccept)
            {
                rejectionReason = $"Trust {effectiveTrust} is below required {dealDef.minTrustToAccept}.";
                return false;
            }

            return true;
        }

        public static bool TryFulfillDeal(
            CaseRuntimeState caseState,
            CaseData caseData,
            string dealInstanceId,
            string fulfillmentEventId,
            float gameTime,
            out DealInstance updatedDeal,
            out int trustDelta,
            out int fearDelta,
            out int angerDelta,
            out string error)
        {
            updatedDeal = null;
            trustDelta = 0;
            fearDelta = 0;
            angerDelta = 0;
            error = null;

            if (caseState == null || caseData == null)
            {
                error = "Invalid state.";
                return false;
            }

            if (!string.IsNullOrEmpty(fulfillmentEventId) && caseState.processedEventIds.Contains(fulfillmentEventId))
            {
                error = $"Duplicate fulfillment event '{fulfillmentEventId}'.";
                return false;
            }

            var deal = FindDealById(caseState, dealInstanceId);
            if (deal == null)
            {
                error = $"Deal instance '{dealInstanceId}' not found.";
                return false;
            }

            if (deal.status != DealStatus.Accepted)
            {
                error = $"Deal '{dealInstanceId}' is in state {deal.status}, expected Accepted.";
                return false;
            }

            var def = FindDealDefinition(caseData, deal.dealDefinitionId);
            if (def == null)
            {
                error = $"Deal definition '{deal.dealDefinitionId}' not found.";
                return false;
            }

            bool alreadyRewardedDef = false;
            if (!def.repeatRewardAllowed)
            {
                foreach (var existing in caseState.dealInstances)
                {
                    if (existing.npcPersistentId == deal.npcPersistentId &&
                        existing.dealDefinitionId == deal.dealDefinitionId &&
                        existing.rewardGranted)
                    {
                        alreadyRewardedDef = true;
                        break;
                    }
                }
            }

            deal.status = DealStatus.Fulfilled;
            deal.updatedAtGameTime = gameTime;

            if (!alreadyRewardedDef)
            {
                deal.rewardGranted = true;
                trustDelta = def.fulfillmentTrustDelta;
                fearDelta = def.fulfillmentFearDelta;
                angerDelta = def.fulfillmentAngerDelta;
            }

            if (!string.IsNullOrEmpty(fulfillmentEventId))
                caseState.processedEventIds.Add(fulfillmentEventId);

            updatedDeal = deal;
            return true;
        }
    }
}
