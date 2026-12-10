using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    /// <summary>
    /// Deterministic, side-effect-free evaluator for ConditionData, ConditionGroup (AND), and ConditionSet (OR-of-ANDs).
    /// Missing references or empty condition sets always fail closed (return false).
    /// </summary>
    public static class ConditionEvaluator
    {
        public static bool Evaluate(ConditionSet set, RuleContext context)
        {
            if (context == null || set == null || set.anyOf == null || set.anyOf.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < set.anyOf.Count; i++)
            {
                ConditionGroup group = set.anyOf[i];
                if (group != null && group.HasConditions && Evaluate(group, context))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool Evaluate(ConditionGroup group, RuleContext context)
        {
            if (context == null || group == null || group.allOf == null || group.allOf.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < group.allOf.Count; i++)
            {
                ConditionData condition = group.allOf[i];
                if (condition == null || !Evaluate(condition, context))
                {
                    return false;
                }
            }

            return true;
        }

        public static bool Evaluate(ConditionData condition, RuleContext context)
        {
            if (condition == null || context == null) return false;

            bool rawResult = EvaluateRaw(condition, context, out bool validParameters);
            if (!validParameters)
            {
                // Missing required references must always fail closed, even when negate=true.
                return false;
            }

            return condition.negate ? !rawResult : rawResult;
        }

        private static bool EvaluateRaw(ConditionData condition, RuleContext context, out bool validParameters)
        {
            validParameters = true;

            switch (condition.type)
            {
                case ConditionType.Always:
                    return true;

                case ConditionType.MinimumFear:
                    return context.CurrentFear >= condition.threshold;

                case ConditionType.MaximumFear:
                    return context.CurrentFear <= condition.threshold;

                case ConditionType.MinimumTrust:
                    return context.CurrentTrust >= condition.threshold;

                case ConditionType.MaximumTrust:
                    return context.CurrentTrust <= condition.threshold;

                case ConditionType.HasEvidence:
                    if (condition.evidence == null || string.IsNullOrWhiteSpace(condition.evidence.Id))
                    {
                        validParameters = false;
                        return false;
                    }
                    return context.HasEvidence(condition.evidence.Id);

                case ConditionType.EvidencePresented:
                {
                    if (condition.evidence == null || string.IsNullOrWhiteSpace(condition.evidence.Id))
                    {
                        validParameters = false;
                        return false;
                    }
                    string npcId = condition.targetNPC != null
                        ? condition.targetNPC.Id
                        : context.CurrentNPCId;
                    if (string.IsNullOrWhiteSpace(npcId))
                    {
                        validParameters = false;
                        return false;
                    }
                    return context.HasEvidence(condition.evidence.Id) &&
                           context.IsEvidencePresentedTo(condition.evidence.Id, npcId);
                }

                case ConditionType.EvidenceAnalyzed:
                    if (condition.evidence == null || string.IsNullOrWhiteSpace(condition.evidence.Id))
                    {
                        validParameters = false;
                        return false;
                    }
                    return context.IsEvidenceAnalyzed(condition.evidence.Id, condition.requiredStageId);

                case ConditionType.DealAccepted:
                {
                    if (condition.deal == null || string.IsNullOrWhiteSpace(condition.deal.Id))
                    {
                        validParameters = false;
                        return false;
                    }
                    if (!context.TryGetDealStatus(condition.deal.Id, out DealStatus status))
                    {
                        return false;
                    }
                    return status == DealStatus.Accepted ||
                           status == DealStatus.Fulfilled ||
                           status == DealStatus.Rewarded;
                }

                case ConditionType.DealFulfilled:
                {
                    if (condition.deal == null || string.IsNullOrWhiteSpace(condition.deal.Id))
                    {
                        validParameters = false;
                        return false;
                    }
                    if (!context.TryGetDealStatus(condition.deal.Id, out DealStatus status))
                    {
                        return false;
                    }
                    return status == DealStatus.Fulfilled ||
                           status == DealStatus.Rewarded;
                }

                case ConditionType.FactDiscovered:
                    if (condition.fact == null || string.IsNullOrWhiteSpace(condition.fact.Id))
                    {
                        validParameters = false;
                        return false;
                    }
                    return context.IsFactDiscovered(condition.fact.Id, condition.minimumDisclosureLevel);

                case ConditionType.HasCurrency:
                    return context.Currency >= condition.threshold;

                case ConditionType.HasAbility:
                    if (string.IsNullOrWhiteSpace(condition.requiredAbilityId))
                    {
                        validParameters = false;
                        return false;
                    }
                    return context.HasAbility(condition.requiredAbilityId);

                case ConditionType.ObjectiveCompleted:
                    if (string.IsNullOrWhiteSpace(condition.requiredObjectiveId))
                    {
                        validParameters = false;
                        return false;
                    }
                    return context.IsObjectiveCompleted(condition.requiredObjectiveId);

                case ConditionType.LocationVisited:
                    if (string.IsNullOrWhiteSpace(condition.requiredLocationId))
                    {
                        validParameters = false;
                        return false;
                    }
                    return context.IsLocationVisited(condition.requiredLocationId);

                case ConditionType.InteractionCompleted:
                    if (string.IsNullOrWhiteSpace(condition.requiredInteractionId))
                    {
                        validParameters = false;
                        return false;
                    }
                    return context.IsInteractionCompleted(condition.requiredInteractionId);

                default:
                    validParameters = false;
                    return false;
            }
        }

        public static bool IsEndingSatisfied(EndingData ending, RuleContext context)
        {
            if (ending == null || context == null) return false;

            if (ending.requiredObjectiveIds != null)
            {
                for (int i = 0; i < ending.requiredObjectiveIds.Count; i++)
                {
                    string objId = ending.requiredObjectiveIds[i];
                    if (string.IsNullOrWhiteSpace(objId) || !context.IsObjectiveCompleted(objId))
                    {
                        return false;
                    }
                }
            }

            return Evaluate(ending.endingConditions, context);
        }
    }
}
