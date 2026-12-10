using System;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// Single deterministic, side-effect-free condition predicate.
    /// Supports optional negation so CoverStories and Endings do not require recursive trees.
    /// </summary>
    [Serializable]
    public class ConditionData
    {
        public ConditionType type = ConditionType.Always;

        [Tooltip("Inverts the evaluated predicate result when enabled.")]
        public bool negate;

        [Tooltip("Threshold value for Fear, Trust, or Currency conditions.")]
        public float threshold;

        [Tooltip("Evidence reference for HasEvidence, EvidencePresented, and EvidenceAnalyzed.")]
        public EvidenceSO evidence;

        [Tooltip("Optional target NPC for EvidencePresented; defaults to current NPC in RuleContext when null.")]
        public NPCProfileSO targetNPC;

        [Tooltip("Optional analysis stage ID for EvidenceAnalyzed.")]
        public string requiredStageId;

        [Tooltip("Deal reference for DealAccepted and DealFulfilled.")]
        public DealSO deal;

        [Tooltip("Fact reference for FactDiscovered.")]
        public CaseFactSO fact;
        public DisclosureLevel minimumDisclosureLevel = DisclosureLevel.Hint;

        public string requiredAbilityId;
        public string requiredObjectiveId;
        public string requiredLocationId;
        public string requiredInteractionId;
    }
}
