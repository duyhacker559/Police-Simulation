using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// Deterministic psychological update engine computing Fear and Trust deltas (0-100).
    /// Applies Toughness, trait multipliers, repeat-action dampening, and verified evidence leverage/vulnerabilities.
    /// </summary>
    public sealed class PsychologyEngine
    {
        private readonly Dictionary<InterrogationIntent, PsychologyRuleData> _rules =
            new Dictionary<InterrogationIntent, PsychologyRuleData>();

        private readonly BehaviorSettings _defaultBehavior;

        public PsychologyEngine(AISettingsSO aiSettings)
        {
            if (aiSettings?.psychologyRules != null)
            {
                for (int i = 0; i < aiSettings.psychologyRules.Count; i++)
                {
                    PsychologyRuleData r = aiSettings.psychologyRules[i];
                    if (r != null && !_rules.ContainsKey(r.intent))
                    {
                        _rules[r.intent] = r;
                    }
                }
            }
            _defaultBehavior = aiSettings?.defaultBehavior;
        }

        public void ApplyTurnImpact(
            NPCProfileSO profile,
            NPCState npcState,
            InterrogationIntent intent,
            EvidenceSO presentedEvidence,
            bool isNewlyPresentedEvidence,
            out float appliedFearDelta,
            out float appliedTrustDelta)
        {
            appliedFearDelta = 0f;
            appliedTrustDelta = 0f;
            if (profile == null || npcState == null) return;

            float fearDelta = 0f;
            float trustDelta = 0f;

            if (_rules.TryGetValue(intent, out PsychologyRuleData rule))
            {
                int repeatCount = npcState.IncrementActionCount(intent);
                float repeatScale = repeatCount <= 1
                    ? 1f
                    : Mathf.Pow(Mathf.Clamp01(rule.repeatActionMultiplier), repeatCount - 1);

                fearDelta += rule.baseFearDelta * repeatScale;
                trustDelta += rule.baseTrustDelta * repeatScale;
            }

            // Apply Toughness resistance when under pressure/accusation
            if (fearDelta > 0f && (intent == InterrogationIntent.Pressure || intent == InterrogationIntent.Accuse))
            {
                float toughness = profile.personality != null ? Mathf.Clamp(profile.personality.toughness, 0f, 100f) : 50f;
                float resistance = 1f - 0.65f * (toughness / 100f);
                fearDelta *= resistance;
            }

            // Apply trait multipliers (profile overrides first, else default behavior)
            float fearMult = 1f;
            float trustMult = 1f;
            CollectTraitMultipliers(profile, profile.behaviorSettings, ref fearMult, ref trustMult);
            if (profile.behaviorSettings == null || profile.behaviorSettings.traitModifiers.Count == 0)
            {
                CollectTraitMultipliers(profile, _defaultBehavior, ref fearMult, ref trustMult);
            }

            if (fearDelta > 0f) fearDelta *= fearMult;
            if (trustDelta > 0f) trustDelta *= trustMult;

            // Verified evidence leverage & evidence-linked vulnerabilities (never triggered by keywords alone)
            if (presentedEvidence != null && isNewlyPresentedEvidence)
            {
                ApplyVerifiedEvidenceImpact(profile, presentedEvidence, ref fearDelta, ref trustDelta);
            }

            float prevFear = npcState.Fear;
            float prevTrust = npcState.Trust;
            npcState.AdjustFear(fearDelta);
            npcState.AdjustTrust(trustDelta);
            appliedFearDelta = npcState.Fear - prevFear;
            appliedTrustDelta = npcState.Trust - prevTrust;
        }

        private static void CollectTraitMultipliers(
            NPCProfileSO profile,
            BehaviorSettings behavior,
            ref float fearMult,
            ref float trustMult)
        {
            if (profile.traits == null || behavior?.traitModifiers == null) return;

            for (int i = 0; i < behavior.traitModifiers.Count; i++)
            {
                TraitBehaviorModifier mod = behavior.traitModifiers[i];
                if (mod == null || !profile.traits.Contains(mod.trait)) continue;
                fearMult *= Mathf.Max(0.1f, mod.fearMultiplier);
                trustMult *= Mathf.Max(0.1f, mod.trustMultiplier);
            }
        }

        private static void ApplyVerifiedEvidenceImpact(
            NPCProfileSO profile,
            EvidenceSO evidence,
            ref float fearDelta,
            ref float trustDelta)
        {
            float levFear = 0f;
            float levTrust = 0f;

            if (evidence.leverage != null)
            {
                for (int i = 0; i < evidence.leverage.Count; i++)
                {
                    EvidenceLeverage lev = evidence.leverage[i];
                    if (lev != null && lev.targetNPC == profile)
                    {
                        levFear += lev.fearDelta;
                        levTrust += lev.trustDelta;
                    }
                }
            }

            if (profile.vulnerabilities != null)
            {
                for (int i = 0; i < profile.vulnerabilities.Count; i++)
                {
                    VulnerabilityData vul = profile.vulnerabilities[i];
                    if (vul?.relatedEvidence == null || !vul.relatedEvidence.Contains(evidence)) continue;

                    float sens = Mathf.Clamp01(vul.sensitivity);
                    levFear = levFear > 0f
                        ? levFear * Mathf.Max(1f, vul.fearImpactModifier)
                        : levFear + 15f * sens * Mathf.Max(0.5f, vul.fearImpactModifier);
                    levTrust *= Mathf.Max(0.25f, vul.trustImpactModifier);
                }
            }

            // Fallback leverage when EvidenceSO relates to this NPC's knowledge or deals even without manual leverage entries
            if (levFear == 0f && levTrust == 0f && IsEvidenceRelevantToNpc(profile, evidence))
            {
                levFear = 20f;
                levTrust = 5f;
            }

            fearDelta += levFear;
            trustDelta += levTrust;
        }

        private static bool IsEvidenceRelevantToNpc(NPCProfileSO profile, EvidenceSO evidence)
        {
            if (profile == null || evidence == null) return false;

            if (evidence.relatedFacts != null && profile.knowledge != null)
            {
                for (int i = 0; i < profile.knowledge.Count; i++)
                {
                    KnowledgeEntry k = profile.knowledge[i];
                    if (k?.fact != null && evidence.relatedFacts.Contains(k.fact))
                        return true;
                }
            }

            if (profile.availableDeals != null)
            {
                for (int i = 0; i < profile.availableDeals.Count; i++)
                {
                    DealSO deal = profile.availableDeals[i];
                    if (deal == null) continue;
                    if (ReferencesEvidence(deal.triggerConditions, evidence) ||
                        ReferencesEvidence(deal.acceptanceConditions, evidence) ||
                        ReferencesEvidence(deal.fulfillmentConditions, evidence))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool ReferencesEvidence(ConditionSet set, EvidenceSO evidence)
        {
            if (set?.anyOf == null || evidence == null) return false;
            for (int i = 0; i < set.anyOf.Count; i++)
            {
                ConditionGroup g = set.anyOf[i];
                if (g?.allOf == null) continue;
                for (int j = 0; j < g.allOf.Count; j++)
                {
                    if (g.allOf[j] != null && g.allOf[j].evidence == evidence)
                        return true;
                }
            }
            return false;
        }
    }
}
