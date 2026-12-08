using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Interrogation
{
    /// <summary>
    /// Deterministic Utility AI that chooses the NPC's DialogueStrategy and safe fallback line
    /// from NPC behavior weights, Fear/Trust curves, authorized claims, and deal directives.
    /// </summary>
    public sealed class StrategyDirector
    {
        public DirectorDecision Decide(
            NPCProfileSO profile,
            NPCState npcState,
            IntentResult intentResult,
            AuthorizedContext authorizedContext,
            ActorDealDirective dealDirective,
            BehaviorSettings defaultBehavior = null)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (npcState == null) throw new ArgumentNullException(nameof(npcState));

            BehaviorSettings settings = profile.behaviorSettings ?? defaultBehavior ?? new BehaviorSettings();
            var scores = BuildInitialScores(settings, profile);

            bool hasFullClaim = false;
            bool hasPartialClaim = false;
            bool hasHintClaim = false;
            if (authorizedContext?.allowedClaims != null)
            {
                for (int i = 0; i < authorizedContext.allowedClaims.Count; i++)
                {
                    AllowedClaim c = authorizedContext.allowedClaims[i];
                    if (c == null) continue;
                    if (c.disclosureLevel == DisclosureLevel.Full) hasFullClaim = true;
                    else if (c.disclosureLevel == DisclosureLevel.Partial) hasPartialClaim = true;
                    else if (c.disclosureLevel == DisclosureLevel.Hint) hasHintClaim = true;
                }
            }

            string firstCoverStory = authorizedContext?.authorizedCoverStories != null && authorizedContext.authorizedCoverStories.Count > 0
                ? authorizedContext.authorizedCoverStories[0]
                : null;
            bool hasCoverStory = !string.IsNullOrWhiteSpace(firstCoverStory);
            bool hasAnyClaim = hasFullClaim || hasPartialClaim || hasHintClaim;

            // Gate and boost negotiation strategies strictly from NegotiationEngine directive
            if (dealDirective != null)
            {
                switch (dealDirective.directiveType)
                {
                    case "propose_offer":
                        Boost(scores, DialogueStrategy.ProposeDeal, 8f);
                        scores[DialogueStrategy.Lie] = -999f;
                        scores[DialogueStrategy.Deny] = -999f;
                        scores[DialogueStrategy.Evade] = -999f;
                        break;
                    case "counter_offer":
                        Boost(scores, DialogueStrategy.CounterOffer, 8f);
                        scores[DialogueStrategy.Lie] = -999f;
                        scores[DialogueStrategy.Deny] = -999f;
                        scores[DialogueStrategy.Evade] = -999f;
                        break;
                    case "accepted_pending_fulfillment":
                        Boost(scores, DialogueStrategy.AcceptDeal, 5f);
                        if (hasFullClaim) Boost(scores, DialogueStrategy.FullDisclosure, 8f);
                        else if (hasPartialClaim) Boost(scores, DialogueStrategy.PartialDisclosure, 7f);
                        break;
                    case "fulfilled_and_rewarded":
                        Boost(scores, DialogueStrategy.AcceptDeal, 4f);
                        if (hasFullClaim) Boost(scores, DialogueStrategy.FullDisclosure, 9f);
                        else if (hasPartialClaim) Boost(scores, DialogueStrategy.PartialDisclosure, 7.5f);
                        else Boost(scores, DialogueStrategy.AnswerTruth, 6f);
                        scores[DialogueStrategy.Lie] = -999f;
                        scores[DialogueStrategy.Deny] = -999f;
                        scores[DialogueStrategy.Evade] = -999f;
                        break;
                    case "reject_requirements_unmet":
                    case "insufficient_currency":
                    case "broken_promise":
                        Boost(scores, DialogueStrategy.RejectDeal, 6f);
                        break;
                }
            }
            else
            {
                scores[DialogueStrategy.ProposeDeal] = -999f;
                scores[DialogueStrategy.CounterOffer] = -999f;
                scores[DialogueStrategy.AcceptDeal] = -999f;
                scores[DialogueStrategy.RejectDeal] = -999f;
            }

            // Gate disclosure strategies strictly from AuthorizedContext
            if (hasFullClaim)
            {
                Boost(scores, DialogueStrategy.FullDisclosure, 5f);
                Boost(scores, DialogueStrategy.AnswerTruth, 4f);
                scores[DialogueStrategy.Lie] = -999f;
                scores[DialogueStrategy.Deny] = -999f;
                scores[DialogueStrategy.Evade] = -999f;
            }
            else if (hasPartialClaim)
            {
                Boost(scores, DialogueStrategy.PartialDisclosure, 4.5f);
                Boost(scores, DialogueStrategy.AnswerTruth, 3f);
                scores[DialogueStrategy.FullDisclosure] = -999f;
                scores[DialogueStrategy.Lie] = -999f;
                scores[DialogueStrategy.Deny] = -999f;
            }
            else if (hasHintClaim)
            {
                Boost(scores, DialogueStrategy.GiveHint, 4f);
                scores[DialogueStrategy.FullDisclosure] = -999f;
                scores[DialogueStrategy.PartialDisclosure] = -999f;
            }
            else
            {
                scores[DialogueStrategy.FullDisclosure] = -999f;
                scores[DialogueStrategy.PartialDisclosure] = -999f;
                scores[DialogueStrategy.GiveHint] = -999f;
                if (dealDirective == null)
                {
                    scores[DialogueStrategy.AnswerTruth] = -999f;
                }

                if (hasCoverStory)
                {
                    Boost(scores, DialogueStrategy.Lie, 2.5f);
                    Boost(scores, DialogueStrategy.Deny, 1.5f);
                }
                else
                {
                    Boost(scores, DialogueStrategy.Evade, 2.5f);
                    Boost(scores, DialogueStrategy.Deny, 1.5f);
                }
            }

            // Apply fear & trust curve modulation
            float fearMult = settings.fearResponseCurve != null
                ? settings.fearResponseCurve.Evaluate(Mathf.Clamp01(npcState.Fear / 100f))
                : 1f;
            float trustMult = settings.trustResponseCurve != null
                ? settings.trustResponseCurve.Evaluate(Mathf.Clamp01(npcState.Trust / 100f))
                : 1f;

            if (hasAnyClaim && (npcState.Fear >= 50f || npcState.Trust >= 50f))
            {
                float coopBonus = Mathf.Max(fearMult, trustMult);
                Boost(scores, DialogueStrategy.AnswerTruth, coopBonus);
                Boost(scores, DialogueStrategy.PartialDisclosure, coopBonus);
                Boost(scores, DialogueStrategy.FullDisclosure, coopBonus);
                Boost(scores, DialogueStrategy.GiveHint, coopBonus);
            }

            if (intentResult != null && intentResult.needsClarification && !hasAnyClaim && dealDirective == null)
            {
                Boost(scores, DialogueStrategy.Evade, 1.5f);
            }

            DialogueStrategy best = PickBestStrategy(scores, settings.defaultStrategy);
            string emotion = ActorContextBuilder.DeriveEmotion(profile, npcState.Fear, npcState.Trust);

            return new DirectorDecision
            {
                selectedStrategy = best,
                derivedEmotion = emotion,
                authorizedCoverStory = firstCoverStory,
                dealDirective = dealDirective,
                authorizedClaims = authorizedContext?.allowedClaims != null
                    ? new List<AllowedClaim>(authorizedContext.allowedClaims)
                    : new List<AllowedClaim>(),
                fallbackResponse = BuildSafeFallback(profile, best, dealDirective)
            };
        }

        private static Dictionary<DialogueStrategy, float> BuildInitialScores(BehaviorSettings settings, NPCProfileSO profile)
        {
            var scores = new Dictionary<DialogueStrategy, float>();
            foreach (DialogueStrategy s in Enum.GetValues(typeof(DialogueStrategy)))
            {
                scores[s] = 0.5f;
            }

            if (settings.baseStrategyWeights != null)
            {
                for (int i = 0; i < settings.baseStrategyWeights.Count; i++)
                {
                    StrategyBaseWeight w = settings.baseStrategyWeights[i];
                    if (w != null)
                    {
                        scores[w.strategy] = w.baseWeight;
                    }
                }
            }

            if (settings.traitModifiers != null && profile.traits != null)
            {
                for (int i = 0; i < settings.traitModifiers.Count; i++)
                {
                    TraitBehaviorModifier mod = settings.traitModifiers[i];
                    if (mod != null && profile.traits.Contains(mod.trait))
                    {
                        scores[mod.strategy] = scores[mod.strategy] + mod.weightDelta;
                    }
                }
            }

            return scores;
        }

        private static void Boost(Dictionary<DialogueStrategy, float> scores, DialogueStrategy strategy, float delta)
        {
            if (scores.TryGetValue(strategy, out float current) && current > -500f)
            {
                scores[strategy] = current + delta;
            }
        }

        private static DialogueStrategy PickBestStrategy(Dictionary<DialogueStrategy, float> scores, DialogueStrategy defaultStrategy)
        {
            DialogueStrategy best = defaultStrategy;
            float bestScore = scores.TryGetValue(defaultStrategy, out float defScore) ? defScore : float.NegativeInfinity;

            foreach (KeyValuePair<DialogueStrategy, float> kvp in scores)
            {
                if (kvp.Key == DialogueStrategy.EndConversation) continue;
                if (kvp.Value > bestScore)
                {
                    bestScore = kvp.Value;
                    best = kvp.Key;
                }
            }

            return bestScore < -500f ? DialogueStrategy.Evade : best;
        }

        private static string BuildSafeFallback(NPCProfileSO profile, DialogueStrategy strategy, ActorDealDirective dealDirective)
        {
            switch (strategy)
            {
                case DialogueStrategy.Deny:
                    return "I don't know anything about what you're asking.";
                case DialogueStrategy.ProposeDeal:
                case DialogueStrategy.CounterOffer:
                    return !string.IsNullOrWhiteSpace(dealDirective?.offerSummary)
                        ? $"I can only talk if we settle this deal first: {dealDirective.offerSummary}."
                        : "If you want me to talk, put a real offer on the table.";
                case DialogueStrategy.RejectDeal:
                    return "That isn't enough. Don't waste my time.";
                case DialogueStrategy.AcceptDeal:
                    return "Fine. Keep your end of the bargain and I'll cooperate.";
                default:
                    return "I have nothing more to say right now.";
            }
        }
    }
}
