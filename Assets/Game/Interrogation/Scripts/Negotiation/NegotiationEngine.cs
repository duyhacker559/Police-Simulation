using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    public sealed class NegotiationTurnResult
    {
        public DealSO Deal;
        public ActorDealDirective Directive;
        public bool StatusChanged;
        public bool PlayerEngagedDeal;
    }

    /// <summary>
    /// Deterministic negotiation evaluator for DealSO offers, counter-offers, acceptance,
    /// payment, fulfillment, and reward settlement without duplicate charges or rewards.
    /// Supports two deal modes:
    /// 1) Verbal deals (FamilyProtection, SentenceReduction, CooperationAgreement, ReputationProtection):
    ///    confirmed immediately when requirements/evidence are met and player expresses agreement.
    /// 2) Money deals: NPC proposes/counter-offers price first; UI displays popup and calls
    ///    ConfirmAndFulfillMoneyDeal to deduct cash and unlock info.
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

                bool canOffer = deal.initiative == NegotiationInitiative.NPCInitiated ||
                                deal.initiative == NegotiationInitiative.Either ||
                                deal.benefitType == DealBenefitType.Money;
                if (!canOffer) continue;

                if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) continue;
                if (ds.Status != DealStatus.Available && !deal.repeatable) continue;
                if (!ConditionEvaluator.Evaluate(deal.triggerConditions, context)) continue;

                if (MatchesTriggerKeywords(deal, matchedKeywords, foldedMsg) ||
                    MatchesBenefitKeywords(deal.benefitType, foldedMsg))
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
            string playerMessage,
            RuleContext context = null,
            InterrogationIntent intent = InterrogationIntent.Unknown,
            int? proposedPrice = null)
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
                if (MatchesTriggerKeywords(deal, matchedKeywords, foldedMsg) ||
                    MatchesBenefitKeywords(deal.benefitType, foldedMsg))
                {
                    return deal;
                }
            }

            // If LLM classified a deal/offer intent (or player entered a price / explicit money-deal cue), match the ready/available deal on this NPC.
            bool hasProposedMoneyDeal = false;
            for (int i = 0; i < npc.availableDeals.Count; i++)
            {
                DealSO d = npc.availableDeals[i];
                if (d != null && d.benefitType == DealBenefitType.Money &&
                    caseState.DealStates.TryGetValue(d.Id, out DealState st) &&
                    (st.Status == DealStatus.Proposed || st.Status == DealStatus.Negotiating))
                {
                    hasProposedMoneyDeal = true;
                    break;
                }
            }

            bool isDealIntent = intent == InterrogationIntent.OfferRelevantBenefit ||
                                intent == InterrogationIntent.FulfillPromise ||
                                proposedPrice.HasValue ||
                                HasExplicitMoneyEngagement(playerMessage, allowAgreementKeywords: hasProposedMoneyDeal);
            if (isDealIntent)
            {
                DealSO fallbackDeal = null;
                for (int i = 0; i < npc.availableDeals.Count; i++)
                {
                    DealSO deal = npc.availableDeals[i];
                    if (deal == null) continue;
                    if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) continue;
                    if (ds.Status == DealStatus.Rewarded && !deal.repeatable) continue;

                    if ((proposedPrice.HasValue || HasExplicitMoneyEngagement(playerMessage, allowAgreementKeywords: hasProposedMoneyDeal)) &&
                        intent != InterrogationIntent.OfferRelevantBenefit &&
                        intent != InterrogationIntent.FulfillPromise &&
                        deal.benefitType != DealBenefitType.Money)
                    {
                        continue;
                    }

                    if (context == null || ConditionEvaluator.Evaluate(deal.triggerConditions, context))
                        return deal;

                    if (fallbackDeal == null) fallbackDeal = deal;
                }
                return fallbackDeal;
            }

            return null;
        }

        public NegotiationTurnResult ProcessDealAction(
            DealSO deal,
            CaseState caseState,
            NPCState npcState,
            RuleContext context,
            int? proposedPrice = null,
            bool deferMoneyConfirmation = false)
        {
            var result = new NegotiationTurnResult { Deal = deal, PlayerEngagedDeal = true };
            if (deal == null || caseState == null || npcState == null || context == null) return result;
            if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) return result;

            if (ds.Status == DealStatus.Rewarded && !deal.repeatable)
            {
                result.Directive = BuildDirective(deal, ds, "already_completed", null, ds.AgreedPrice);
                return result;
            }

            int effectivePrice = proposedPrice ?? (ds.AgreedPrice > 0 ? ds.AgreedPrice : deal.initialPrice);

            // Handle price counter-offer if money deal
            if (deal.benefitType == DealBenefitType.Money && deal.allowCounterOffer && proposedPrice.HasValue)
            {
                if (proposedPrice.Value < deal.minimumPrice)
                {
                    ds.Status = DealStatus.Negotiating;
                    ds.AgreedPrice = deal.minimumPrice;
                    result.StatusChanged = true;
                    result.Directive = BuildDirective(deal, ds, "counter_offer", deal.minimumPrice, deal.minimumPrice);
                    return result;
                }

                if (deal.maximumPrice > 0 && proposedPrice.Value > deal.maximumPrice)
                {
                    effectivePrice = deal.maximumPrice;
                }
            }

            // Money deals sent from chat defer actual currency deduction until player clicks Accept on the UI popup.
            if (deferMoneyConfirmation && deal.benefitType == DealBenefitType.Money)
            {
                if (!ConditionEvaluator.Evaluate(deal.triggerConditions, context))
                {
                    result.Directive = BuildDirective(deal, ds, "reject_requirements_unmet", null, effectivePrice);
                    return result;
                }

                ds.Propose(effectivePrice, deal.offerDescription);
                npcState.ActiveDealIds.Add(deal.Id);
                result.StatusChanged = true;
                result.Directive = BuildDirective(deal, ds, "propose_offer", null, effectivePrice);
                return result;
            }

            if (ds.Status == DealStatus.Available || ds.Status == DealStatus.Proposed || ds.Status == DealStatus.Negotiating)
            {
                if (!ConditionEvaluator.Evaluate(deal.acceptanceConditions, context))
                {
                    result.Directive = BuildDirective(deal, ds, "reject_requirements_unmet", null, effectivePrice);
                    return result;
                }

                ds.Accept(effectivePrice, deal.offerDescription);
                npcState.ActiveDealIds.Add(deal.Id);
                result.StatusChanged = true;

                // Verbal deals ("chỉ cần nói là được") raise Trust smoothly so follow-up knowledge gates open immediately.
                if (deal.benefitType != DealBenefitType.Money)
                {
                    float trustTarget = Math.Max(npcState.Trust + 25f, 65f);
                    npcState.AdjustTrust(trustTarget - npcState.Trust);
                    npcState.AdjustFear(-5f);
                }
            }

            if (ds.Status == DealStatus.Accepted && ConditionEvaluator.Evaluate(deal.fulfillmentConditions, context))
            {
                if (deal.benefitType == DealBenefitType.Money && effectivePrice > 0)
                {
                    if (!caseState.TryProcessDealPayment(deal.Id, effectivePrice))
                    {
                        result.Directive = BuildDirective(deal, ds, "insufficient_currency", null, effectivePrice);
                        return result;
                    }
                }

                ds.MarkFulfilled();
                caseState.TrySettleDealReward(deal.Id, deal);
                result.StatusChanged = true;
                result.Directive = BuildDirective(deal, ds, "fulfilled_and_rewarded", null, effectivePrice);
                return result;
            }

            result.Directive = BuildDirective(deal, ds, "accepted_pending_fulfillment", null, effectivePrice);
            return result;
        }

        /// <summary>
        /// Called when the player clicks Accept on the Money Deal confirmation popup.
        /// Deducts currency once, fulfills and settles rewards so the NPC can immediately confess.
        /// </summary>
        public NegotiationTurnResult ConfirmAndFulfillMoneyDeal(
            DealSO deal,
            CaseState caseState,
            NPCState npcState,
            RuleContext context)
        {
            var result = new NegotiationTurnResult { Deal = deal, PlayerEngagedDeal = true };
            if (deal == null || caseState == null || npcState == null || context == null) return result;
            if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) return result;

            if (ds.Status == DealStatus.Rewarded && !deal.repeatable)
            {
                result.Directive = BuildDirective(deal, ds, "already_completed", null, ds.AgreedPrice);
                return result;
            }

            int price = ds.AgreedPrice > 0 ? ds.AgreedPrice : deal.initialPrice;

            if (deal.benefitType == DealBenefitType.Money && price > 0)
            {
                if (!caseState.TryProcessDealPayment(deal.Id, price))
                {
                    result.Directive = BuildDirective(deal, ds, "insufficient_currency", null, price);
                    return result;
                }
            }

            ds.Accept(price, deal.offerDescription);
            npcState.ActiveDealIds.Add(deal.Id);
            ds.MarkFulfilled();
            caseState.TrySettleDealReward(deal.Id, deal);
            npcState.AdjustTrust(15f);

            result.StatusChanged = true;
            result.Directive = BuildDirective(deal, ds, "fulfilled_and_rewarded", null, price);
            return result;
        }

        public ActorDealDirective ProposeDeal(DealSO deal, CaseState caseState, NPCState npcState)
        {
            if (deal == null || caseState == null || npcState == null) return null;
            if (!caseState.DealStates.TryGetValue(deal.Id, out DealState ds)) return null;

            int price = ds.AgreedPrice > 0 ? ds.AgreedPrice : deal.initialPrice;
            if (ds.Status == DealStatus.Available)
            {
                ds.Propose(price, deal.offerDescription);
                npcState.ActiveDealIds.Add(deal.Id);
            }
            return BuildDirective(deal, ds, "propose_offer", null, price);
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

        public static bool HasExplicitMoneyEngagement(string playerMessage, bool allowAgreementKeywords = false)
        {
            if (string.IsNullOrWhiteSpace(playerMessage)) return false;
            if (playerMessage.IndexOf('$') >= 0) return true;

            string lowerRaw = " " + playerMessage.ToLowerInvariant() + " ";
            if (lowerRaw.Contains(" đô ") || lowerRaw.Contains(" đô.") || lowerRaw.Contains(" đô,") ||
                lowerRaw.Contains(" đô?") || lowerRaw.Contains(" đô!"))
            {
                return true;
            }

            string folded = VietnameseKeywordMatcher.Fold(playerMessage);
            if (string.IsNullOrWhiteSpace(folded)) return false;
            string padded = " " + folded + " ";

            string[] moneyKeywords =
            {
                "tien", "tra tien", "mua", "mua tin", "gia", "bao nhieu", "do la", "usd",
                "tra gia", "mac ca", "giam gia",
                "money", "cash", "pay", "buy", "price", "cost", "how much", "dollar", "dollars", "bucks",
                "offer", "deal", "bargain", "discount"
            };

            for (int i = 0; i < moneyKeywords.Length; i++)
            {
                if (padded.Contains(" " + moneyKeywords[i] + " "))
                    return true;
            }

            if (allowAgreementKeywords)
            {
                string[] agreeKeywords =
                {
                    "dong y", "chot", "chap nhan", "ok", "duoc", "duoc roi", "accept", "agree", "yes"
                };
                for (int i = 0; i < agreeKeywords.Length; i++)
                {
                    if (padded.Contains(" " + agreeKeywords[i] + " "))
                        return true;
                }
            }

            return false;
        }

        private static bool MatchesBenefitKeywords(DealBenefitType benefitType, string foldedMessage)
        {
            if (string.IsNullOrWhiteSpace(foldedMessage)) return false;
            string padded = " " + foldedMessage + " ";

            string[] synonyms;
            switch (benefitType)
            {
                case DealBenefitType.FamilyProtection:
                    synonyms = new[] { "gia dinh", "bao ve", "an toan", "nguoi nha", "vo con", "family", "protect", "protection", "witness protection" };
                    break;
                case DealBenefitType.SentenceReduction:
                    synonyms = new[] { "giam an", "khoan hong", "nhe toi", "mien toi", "giam nhe", "thoa thuan", "sentence", "reduction", "lenient", "deal" };
                    break;
                case DealBenefitType.ReputationProtection:
                    synonyms = new[] { "danh tieng", "uy tin", "bi mat", "kin tieng", "rieng tu", "bao chi", "giu kin", "reputation", "privacy", "secret", "scandal" };
                    break;
                case DealBenefitType.CooperationAgreement:
                    synonyms = new[] { "hop tac", "thoa thuan", "lam chung", "khoan hong", "dong y", "cooperate", "cooperation", "agreement", "deal" };
                    break;
                case DealBenefitType.Money:
                    synonyms = new[] { "tien", "tra tien", "mua tin", "gia bao nhieu", "bao nhieu", "do la", "money", "cash", "pay", "buy", "price" };
                    break;
                default:
                    return false;
            }

            for (int i = 0; i < synonyms.Length; i++)
            {
                if (padded.Contains(" " + synonyms[i] + " "))
                    return true;
            }
            return false;
        }

        private static ActorDealDirective BuildDirective(DealSO deal, DealState ds, string directiveType, int? counterPrice, int proposedPrice)
        {
            return new ActorDealDirective
            {
                dealId = deal.Id,
                currentStatus = ds.Status,
                directiveType = directiveType,
                offerSummary = deal.offerDescription,
                counterOfferPrice = counterPrice,
                proposedPrice = proposedPrice
            };
        }
    }
}