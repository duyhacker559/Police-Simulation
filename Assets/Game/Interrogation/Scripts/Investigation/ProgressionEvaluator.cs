using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    public sealed class ProgressionUpdateResult
    {
        public readonly List<string> TriggeredRuleIds = new List<string>();
        public readonly List<string> CompletedObjectiveIds = new List<string>();
    }

    /// <summary>
    /// Deterministically evaluates ProgressionRuleData and ObjectiveData against CaseState.
    /// </summary>
    public sealed class ProgressionEvaluator
    {
        public ProgressionUpdateResult Evaluate(
            CaseDefinitionSO caseDef,
            CaseState caseState,
            NPCState activeNpcState = null)
        {
            var result = new ProgressionUpdateResult();
            if (caseDef == null || caseState == null) return result;

            var ctx = new RuleContext(caseState, activeNpcState);

            if (caseDef.progression != null && caseDef.progression.Count > 0)
            {
                var sortedRules = new List<ProgressionRuleData>(caseDef.progression);
                sortedRules.Sort((a, b) => (a?.priority ?? 0).CompareTo(b?.priority ?? 0));

                for (int i = 0; i < sortedRules.Count; i++)
                {
                    ProgressionRuleData rule = sortedRules[i];
                    if (rule == null || string.IsNullOrWhiteSpace(rule.ruleId)) continue;
                    if (rule.executeOnce && caseState.ExecutedProgressionRules.Contains(rule.ruleId)) continue;
                    if (!ConditionEvaluator.Evaluate(rule.conditions, ctx)) continue;

                    if (rule.effects != null)
                    {
                        for (int e = 0; e < rule.effects.Count; e++)
                        {
                            caseState.ApplyEffect(rule.effects[e]);
                        }
                    }

                    caseState.ExecutedProgressionRules.Add(rule.ruleId);
                    result.TriggeredRuleIds.Add(rule.ruleId);
                }
            }

            if (caseDef.objectives != null)
            {
                for (int i = 0; i < caseDef.objectives.Count; i++)
                {
                    ObjectiveData obj = caseDef.objectives[i];
                    if (obj == null || string.IsNullOrWhiteSpace(obj.objectiveId)) continue;
                    if (caseState.CompletedObjectives.Contains(obj.objectiveId)) continue;
                    if (!ArePrerequisitesMet(obj, caseState)) continue;
                    if (!ConditionEvaluator.Evaluate(obj.completionConditions, ctx)) continue;

                    caseState.CompletedObjectives.Add(obj.objectiveId);
                    result.CompletedObjectiveIds.Add(obj.objectiveId);

                    if (obj.completionEffects != null)
                    {
                        for (int e = 0; e < obj.completionEffects.Count; e++)
                        {
                            caseState.ApplyEffect(obj.completionEffects[e]);
                        }
                    }
                }
            }

            return result;
        }

        private static bool ArePrerequisitesMet(ObjectiveData obj, CaseState caseState)
        {
            if (obj.prerequisiteObjectiveIds == null || obj.prerequisiteObjectiveIds.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < obj.prerequisiteObjectiveIds.Count; i++)
            {
                string reqId = obj.prerequisiteObjectiveIds[i];
                if (!string.IsNullOrWhiteSpace(reqId) && !caseState.CompletedObjectives.Contains(reqId))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
