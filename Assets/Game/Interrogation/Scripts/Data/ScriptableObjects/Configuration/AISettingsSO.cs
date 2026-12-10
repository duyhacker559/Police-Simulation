using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [CreateAssetMenu(fileName = "AISettings", menuName = "Interrogation/AI Settings")]
    public class AISettingsSO : GameDataSO
    {
        public LLMSettingsData llm = new LLMSettingsData();
        public EmbeddingSettingsData embedding = new EmbeddingSettingsData();
        public RAGSettingsData rag = new RAGSettingsData();

        public List<PsychologyRuleData> psychologyRules = new List<PsychologyRuleData>
        {
            new PsychologyRuleData { intent = InterrogationIntent.AskInformation, baseFearDelta = 0f, baseTrustDelta = 0f, repeatActionMultiplier = 0.5f, cooldownTurns = 0 },
            new PsychologyRuleData { intent = InterrogationIntent.Empathy, baseFearDelta = -5f, baseTrustDelta = 10f, repeatActionMultiplier = 0.5f, cooldownTurns = 1 },
            new PsychologyRuleData { intent = InterrogationIntent.Flatter, baseFearDelta = 0f, baseTrustDelta = 8f, repeatActionMultiplier = 0.5f, cooldownTurns = 1 },
            new PsychologyRuleData { intent = InterrogationIntent.Reassure, baseFearDelta = -10f, baseTrustDelta = 8f, repeatActionMultiplier = 0.5f, cooldownTurns = 1 },
            new PsychologyRuleData { intent = InterrogationIntent.Pressure, baseFearDelta = 15f, baseTrustDelta = -5f, repeatActionMultiplier = 0.5f, cooldownTurns = 0 },
            new PsychologyRuleData { intent = InterrogationIntent.Accuse, baseFearDelta = 8f, baseTrustDelta = -8f, repeatActionMultiplier = 0.5f, cooldownTurns = 0 },
            new PsychologyRuleData { intent = InterrogationIntent.PresentRelevantEvidence, baseFearDelta = 20f, baseTrustDelta = 0f, repeatActionMultiplier = 0.25f, cooldownTurns = 0 },
            new PsychologyRuleData { intent = InterrogationIntent.ChallengeTestimony, baseFearDelta = 15f, baseTrustDelta = -5f, repeatActionMultiplier = 0.5f, cooldownTurns = 0 },
            new PsychologyRuleData { intent = InterrogationIntent.OfferRelevantBenefit, baseFearDelta = -5f, baseTrustDelta = 10f, repeatActionMultiplier = 0.5f, cooldownTurns = 1 },
            new PsychologyRuleData { intent = InterrogationIntent.FulfillPromise, baseFearDelta = -10f, baseTrustDelta = 25f, repeatActionMultiplier = 0f, cooldownTurns = 0 },
            new PsychologyRuleData { intent = InterrogationIntent.BreakPromise, baseFearDelta = 10f, baseTrustDelta = -30f, repeatActionMultiplier = 0f, cooldownTurns = 0 }
        };

        public BehaviorSettings defaultBehavior = new BehaviorSettings();
        public PromptSettingsData prompts = new PromptSettingsData();
    }
}
