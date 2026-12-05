using System;
using System.Collections.Generic;

namespace Game.Interrogation
{
    public sealed class NegotiationTurnResult
    {
        public DealSO Deal;
        public ActorDealDirective Directive;
        public bool StatusChanged;
    }

    /// <summary>
    /// Deterministic negotiation evaluator for DealSO offers, counter-offers, acceptance,
    /// payment, fulfillment, and reward settlement without duplicate charges or rewards.
    /// </summary>
    public sealed class NegotiationEngine
    {
        public DealSO FindNpcInitiatedOffer(
            NPCProfileSO npc,
            CaseState caseState,
            RuleContext context,
            string[] matchedKeywords,
            string playerMessage)
        {
            if (npc?.availableDeals == null || caseState == null || context == null) return null;

            string foldedMsg = VietnameseKeywordMatcher.Fold(playerMessage);
            for (int i = 0; i < npc.availableDeals.Count; i++)
            {
                DealSO deal = npc.availableDeals[i];
                if (deal == null) continue;
                if (deal.initiative != NegotiationInitiative.NPCInitiated &&
                    deal.initiative != NegotiationInitiative.Either)
                {
                    continue;
                }

                if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) continue;
                if (ds.Status != DealStatus.Available && !deal.repeatable) continue;
                if (!ConditionEvaluator.Evaluate(deal.triggerConditions, context)) continue;

                if (MatchesTriggerKeywords(deal, matchedKeywords, foldedMsg))
                {
                    return deal;
                }
            }
            return null;
        }

        public DealSO FindPlayerTargetDeal(
            NPCProfileSO npc,
            CaseState caseState,
            string targetDealId,
            string[] matchedKeywords,
            string playerMessage)
        {
            if (npc?.availableDeals == null || caseState == null) return null;

            if (!string.IsNullOrWhiteSpace(targetDealId))
            {
                for (int i = 0; i < npc.availableDeals.Count; i++)
                {
                    DealSO d = npc.availableDeals[i];
                    if (d != null && string.Equals(d.Id, targetDealId.Trim(), StringComparison.Ordinal))
                    {
                        return d;
                    }
                }
            }

            string foldedMsg = VietnameseKeywordMatcher.Fold(playerMessage);
            for (int i = 0; i < npc.availableDeals.Count; i++)
            {
                DealSO deal = npc.availableDeals[i];
                if (deal == null) continue;
                if (MatchesTriggerKeywords(deal, matchedKeywords, foldedMsg))
                {
                    return deal;
                }
            }
            return null;
        }

        public NegotiationTurnResult ProcessDealAction(
            DealSO deal,
            CaseState caseState,
            NPCState npcState,
            RuleContext context,
            int? proposedPrice = null)
        {
            var result = new NegotiationTurnResult { Deal = deal };
            if (deal == null || caseState == null || npcState == null || context == null) return result;
            if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) return result;

            if (ds.Status == DealStatus.Rewarded && !deal.repeatable)
            {
                result.Directive = BuildDirective(deal, ds, "already_completed", null);
                return result;
            }

            int effectivePrice = proposedPrice ?? (ds.AgreedPrice > 0 ? ds.AgreedPrice : deal.initialPrice);

            // Handle price counter-offer if money deal
            if (deal.benefitType == DealBenefitType.Money && deal.allowCounterOffer && proposedPrice.HasValue)
            {
                if (proposedPrice.Value < deal.minimumPrice)
                {
                    ds.Status = DealStatus.Negotiating;
                    result.StatusChanged = true;
                    result.Directive = BuildDirective(deal, ds, "counter_offer", deal.minimumPrice);
                    return result;
                }

                if (deal.maximumPrice > 0 && proposedPrice.Value > deal.maximumPrice)
                {
                    effectivePrice = deal.maximumPrice;
                }
            }

            if (ds.Status == DealStatus.Available || ds.Status == DealStatus.Proposed || ds.Status == DealStatus.Negotiating)
            {
                if (!ConditionEvaluator.Evaluate(deal.acceptanceConditions, context))
                {
                    result.Directive = BuildDirective(deal, ds, "reject_requirements_unmet", null);
                    return result;
                }

                ds.Accept(effectivePrice, deal.offerDescription);
                npcState.ActiveDealIds.Add(deal.Id);
                result.StatusChanged = true;
            }

            if (ds.Status == DealStatus.Accepted && ConditionEvaluator.Evaluate(deal.fulfillmentConditions, context))
            {
                if (deal.benefitType == DealBenefitType.Money && effectivePrice > 0)
                {
                    if (!caseState.TryProcessDealPayment(deal.Id, effectivePrice))
                    {
                        result.Directive = BuildDirective(deal, ds, "insufficient_currency", null);
                        return result;
                    }
                }

                ds.MarkFulfilled();
                caseState.TrySettleDealReward(deal.Id, deal);
                result.StatusChanged = true;
                result.Directive = BuildDirective(deal, ds, "fulfilled_and_rewarded", null);
                return result;
            }

            result.Directive = BuildDirective(deal, ds, "accepted_pending_fulfillment", null);
            return result;
        }

        public ActorDealDirective ProposeDeal(DealSO deal, CaseState caseState, NPCState npcState)
        {
            if (deal == null || caseState == null || npcState == null) return null;
            if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) return null;

            if (ds.Status == DealStatus.Available)
            {
                ds.Propose(deal.initialPrice, deal.offerDescription);
                npcState.ActiveDealIds.Add(deal.Id);
            }
            return BuildDirective(deal, ds, "propose_offer", null);
        }

        public void ApplyBrokenPromise(DealSO deal, CaseState caseState, NPCState npcState)
        {
            if (deal == null || caseState == null || npcState == null) return;
            if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) return;

            ds.MarkBrokenPromise();
            if (deal.brokenPromiseConsequences == null) return;

            npcState.AdjustFear(deal.brokenPromiseConsequences.fearDelta);
            npcState.AdjustTrust(deal.brokenPromiseConsequences.trustDelta);
            if (deal.brokenPromiseConsequences.effects != null)
            {
                for (int i = 0; i < deal.brokenPromiseConsequences.effects.Count; i++)
                {
                    caseState.ApplyEffect(deal.brokenPromiseConsequences.effects[i]);
                }
            }
        }

        private static bool MatchesTriggerKeywords(DealSO deal, string[] matchedKeywords, string foldedMessage)
        {
            if (deal.triggerKeywords == null || deal.triggerKeywords.Count == 0) return false;

            for (int i = 0; i < deal.triggerKeywords.Count; i++)
            {
                string foldedKw = VietnameseKeywordMatcher.Fold(deal.triggerKeywords[i]);
                if (string.IsNullOrEmpty(foldedKw)) continue;

                if (!string.IsNullOrEmpty(foldedMessage) &&
                    (" " + foldedMessage + " ").Contains(" " + foldedKw + " "))
                {
                    return true;
                }

                if (matchedKeywords != null)
                {
                    for (int k = 0; k < matchedKeywords.Length; k++)
                    {
                        if (string.Equals(VietnameseKeywordMatcher.Fold(matchedKeywords[k]), foldedKw, StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static ActorDealDirective BuildDirective(DealSO deal, DealState ds, string directiveType, int? counterPrice)
        {
            return new ActorDealDirective
            {
                dealId = deal.Id,
                currentStatus = ds.Status,
                directiveType = directiveType,
                offerSummary = deal.offerDescription,
                counterOfferPrice = counterPrice
            };
        }
    }
}
