using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [Serializable]
    public class DialogueExample
    {
        public string exampleId;
        public DialogueStrategy strategy = DialogueStrategy.Evade;

        [TextArea(1, 3)]
        public string playerPrompt;

        [TextArea(1, 4)]
        public string npcResponse;

        public bool indexable = true;
    }

    [Serializable]
    public class StrategyBaseWeight
    {
        public DialogueStrategy strategy = DialogueStrategy.AnswerTruth;
        public float baseWeight = 1f;
    }

    [Serializable]
    public class TraitBehaviorModifier
    {
        public NPCTrait trait;
        public DialogueStrategy strategy = DialogueStrategy.Evade;
        public float weightDelta;
        public float fearMultiplier = 1f;
        public float trustMultiplier = 1f;
        public string llmBehaviorHint;
    }

    [Serializable]
    public class BehaviorSettings
    {
        public DialogueStrategy defaultStrategy = DialogueStrategy.Evade;

        [Header("Response Curves (Normalized Stat 0..1 -> Multiplier)")]
        public AnimationCurve fearResponseCurve = AnimationCurve.Linear(0f, 0.5f, 1f, 1.5f);
        public AnimationCurve trustResponseCurve = AnimationCurve.Linear(0f, 0.5f, 1f, 1.5f);

        public List<StrategyBaseWeight> baseStrategyWeights = new List<StrategyBaseWeight>
        {
            new StrategyBaseWeight { strategy = DialogueStrategy.AnswerTruth, baseWeight = 1f },
            new StrategyBaseWeight { strategy = DialogueStrategy.Deny, baseWeight = 1f },
            new StrategyBaseWeight { strategy = DialogueStrategy.Lie, baseWeight = 0.8f },
            new StrategyBaseWeight { strategy = DialogueStrategy.Evade, baseWeight = 1.2f },
            new StrategyBaseWeight { strategy = DialogueStrategy.GiveHint, baseWeight = 0.9f },
            new StrategyBaseWeight { strategy = DialogueStrategy.ProposeDeal, baseWeight = 0.7f },
            new StrategyBaseWeight { strategy = DialogueStrategy.CounterOffer, baseWeight = 0.6f },
            new StrategyBaseWeight { strategy = DialogueStrategy.AcceptDeal, baseWeight = 0.8f },
            new StrategyBaseWeight { strategy = DialogueStrategy.RejectDeal, baseWeight = 0.7f },
            new StrategyBaseWeight { strategy = DialogueStrategy.PartialDisclosure, baseWeight = 0.9f },
            new StrategyBaseWeight { strategy = DialogueStrategy.FullDisclosure, baseWeight = 1f },
            new StrategyBaseWeight { strategy = DialogueStrategy.EndConversation, baseWeight = 0.2f }
        };

        public List<TraitBehaviorModifier> traitModifiers = new List<TraitBehaviorModifier>();
    }
}
