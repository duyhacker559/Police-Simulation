using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [CreateAssetMenu(fileName = "NPC_", menuName = "Interrogation/NPC Profile")]
    public class NPCProfileSO : GameDataSO
    {
        [Header("Identity")]
        public string displayName;
        public string occupation;
        public Sprite portrait;

        [Header("Persona")]
        [TextArea(2, 5)]
        public string personalityDescription;

        [TextArea(2, 5)]
        public string background;

        [TextArea(2, 4)]
        public string motivation;

        [TextArea(2, 4)]
        public string speechStyle;

        public string selfPronoun = "I";
        public string playerPronoun = "you";
        [Range(1, 8)] public int maxResponseSentences = 3;

        public List<NPCTrait> traits = new List<NPCTrait>();
        public List<DialogueExample> dialogueExamples = new List<DialogueExample>();

        [Header("Static Personality")]
        public PersonalityStats personality = new PersonalityStats();

        [Header("Initial Psychology")]
        public PsychologyStats initialPsychology = new PsychologyStats();

        [Header("Knowledge")]
        public List<KnowledgeEntry> knowledge = new List<KnowledgeEntry>();

        [Header("Negotiation")]
        public NegotiationInitiative initiative = NegotiationInitiative.PlayerInitiated;
        public List<DealBenefitType> preferredBenefits = new List<DealBenefitType>();
        public List<DealSO> availableDeals = new List<DealSO>();

        [Header("Vulnerabilities")]
        public List<VulnerabilityData> vulnerabilities = new List<VulnerabilityData>();

        [Header("Behavior")]
        public BehaviorSettings behaviorSettings = new BehaviorSettings();

        public override string DisplayName =>
            !string.IsNullOrWhiteSpace(displayName) ? displayName : base.DisplayName;

        /// <summary>
        /// Finds a knowledge entry for the specified fact, enforcing optional case scoping.
        /// </summary>
        public KnowledgeEntry FindKnowledgeForFact(string factId, string caseId = null)
        {
            if (string.IsNullOrWhiteSpace(factId) || knowledge == null) return null;
            for (int i = 0; i < knowledge.Count; i++)
            {
                KnowledgeEntry entry = knowledge[i];
                if (entry == null || entry.fact == null || entry.fact.Id != factId) continue;
                if (!IsEntryInCase(entry, caseId)) continue;
                return entry;
            }
            return null;
        }

        public static bool IsEntryInCase(KnowledgeEntry entry, string caseId)
        {
            if (entry == null) return false;
            if (string.IsNullOrWhiteSpace(entry.caseId) || string.IsNullOrWhiteSpace(caseId))
            {
                return true;
            }
            return string.Equals(entry.caseId.Trim(), caseId.Trim(), System.StringComparison.Ordinal);
        }
    }
}
