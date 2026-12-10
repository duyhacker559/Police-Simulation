using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [CreateAssetMenu(fileName = "Deal_", menuName = "Interrogation/Deal")]
    public class DealSO : GameDataSO
    {
        public string dealTitle;
        public NPCProfileSO targetNPC;
        public NegotiationInitiative initiative = NegotiationInitiative.PlayerInitiated;
        public DealBenefitType benefitType = DealBenefitType.Money;

        public List<string> triggerKeywords = new List<string>();

        [TextArea(2, 5)]
        public string offerDescription;

        [Header("Pricing")]
        [Min(0)] public int initialPrice;
        [Min(0)] public int minimumPrice;
        [Min(0)] public int maximumPrice;
        public bool allowCounterOffer;

        [Header("Authorization Conditions")]
        public ConditionSet triggerConditions = new ConditionSet();
        public ConditionSet acceptanceConditions = new ConditionSet();
        public ConditionSet fulfillmentConditions = new ConditionSet();

        [Header("Authorized Outcomes")]
        public List<CaseFactSO> authorizedFacts = new List<CaseFactSO>();
        public List<GameplayEffect> rewards = new List<GameplayEffect>();
        public BrokenPromiseConsequence brokenPromiseConsequences = new BrokenPromiseConsequence();
        public bool repeatable;

        public override string DisplayName =>
            !string.IsNullOrWhiteSpace(dealTitle) ? dealTitle : base.DisplayName;
    }
}
