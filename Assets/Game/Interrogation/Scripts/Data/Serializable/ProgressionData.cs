using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [Serializable]
    public class StructuredFactValue
    {
        public StructuredValueType valueType = StructuredValueType.None;
        public string key;
        public string exactValue;
        public bool requiredForCompletion;
        public bool isConfigured;

        public bool HasValidValue =>
            valueType == StructuredValueType.None ||
            (isConfigured && !string.IsNullOrWhiteSpace(exactValue));
    }

    [Serializable]
    public class GameplayEffect
    {
        public GameplayEffectType effectType = GameplayEffectType.UnlockNPC;

        [Tooltip("Optional direct asset reference (NPCProfileSO, CaseFactSO, EvidenceSO, etc.).")]
        public GameDataSO targetAsset;

        [Tooltip("Explicit identifier for locations, interactions, abilities, or fallback targets.")]
        public string targetId;

        public int intAmount;

        [TextArea(1, 3)]
        public string description;

        public string ResolveTargetId()
        {
            if (targetAsset != null && !string.IsNullOrWhiteSpace(targetAsset.Id))
            {
                return targetAsset.Id;
            }
            return targetId ?? string.Empty;
        }
    }

    [Serializable]
    public class BrokenPromiseConsequence
    {
        public float fearDelta = 10f;
        public float trustDelta = -30f;
        public int reputationDelta = -10;
        public bool lockRepeatableDeal = true;

        [TextArea(1, 3)]
        public string description;

        public List<GameplayEffect> effects = new List<GameplayEffect>();
    }

    [Serializable]
    public class PlayerResourceSetup
    {
        public int initialCurrency = 500;
        public List<string> initialAbilities = new List<string>();
    }

    [Serializable]
    public class LocationData
    {
        public string locationId;
        public string locationName;

        [TextArea(2, 4)]
        public string publicDescription;

        [Tooltip("Unity scene name or existing world location identifier.")]
        public string sceneReference;

        public List<NPCProfileSO> availableNPCs = new List<NPCProfileSO>();
        public List<EvidenceSO> collectibleEvidence = new List<EvidenceSO>();
        public List<string> interactionIds = new List<string>();
        public ConditionSet entryConditions = new ConditionSet();
    }

    [Serializable]
    public class ProgressionRuleData
    {
        public string ruleId;
        public string ruleTitle;
        public int priority;
        public bool executeOnce = true;
        public ConditionSet conditions = new ConditionSet();
        public List<GameplayEffect> effects = new List<GameplayEffect>();
    }

    [Serializable]
    public class ObjectiveData
    {
        public string objectiveId;
        public string objectiveTitle;

        [TextArea(2, 4)]
        public string description;

        public bool isOptional;
        public List<string> prerequisiteObjectiveIds = new List<string>();
        public ConditionSet completionConditions = new ConditionSet();
        public List<GameplayEffect> completionEffects = new List<GameplayEffect>();
    }

    [Serializable]
    public class EndingData
    {
        public string endingId;
        public string endingTitle;
        public EndingCategory endingCategory = EndingCategory.Custom;
        public int priority;

        [TextArea(2, 5)]
        public string description;

        public List<string> requiredObjectiveIds = new List<string>();
        public ConditionSet endingConditions = new ConditionSet();
        public string presentationId;
        public Sprite endingArtwork;
    }
}
