using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    [Serializable]
    public class IntentDealHint
    {
        public string dealId;
        public DealBenefitType benefitType;
        public string title;
        public string description;
        public int price;
        public DealStatus status;
        public bool requirementsMet;
    }

    [Serializable]
    public class IntentRequest
    {
        public string caseId;
        public string npcId;
        public string playerMessage;
        public string[] availableKeywords;
        public string activeEvidenceId;
        public List<IntentDealHint> availableDeals = new List<IntentDealHint>();
        public List<SessionTurnSummary> recentTurns = new List<SessionTurnSummary>();
    }

    [Serializable]
    public class IntentResult
    {
        public InterrogationIntent intent = InterrogationIntent.Unknown;
        public string[] matchedKeywords = Array.Empty<string>();
        public string targetDealId;
        public int? proposedPrice;
        public bool needsClarification;
        public float confidence;
    }

    [Serializable]
    public class DirectorDecision
    {
        public DialogueStrategy selectedStrategy = DialogueStrategy.Evade;
        public string derivedEmotion = "guarded";
        public string authorizedCoverStory;
        public ActorDealDirective dealDirective;
        public List<AllowedClaim> authorizedClaims = new List<AllowedClaim>();
        public string fallbackResponse;
    }

    [Serializable]
    public class ActorPersonaInfo
    {
        public string npcId;
        public string name;
        public string occupation;
        public string personalityDescription;
        public NPCTrait[] traits = Array.Empty<NPCTrait>();
        public string motivation;
        public string speechStyle;
        public string selfPronoun;
        public string playerPronoun;
        public int maxResponseSentences = 3;
    }

    [Serializable]
    public class ActorPsychologyInfo
    {
        public float fear;
        public float trust;
    }

    [Serializable]
    public class ActorDealDirective
    {
        public string dealId;
        public DealStatus currentStatus;
        public string directiveType;
        public string offerSummary;
        public int? counterOfferPrice;
        public int proposedPrice;
    }

    /// <summary>
    /// Strictly filtered context sent to the LLM Actor.
    /// Never includes full NPCProfileSO, background secrets, vulnerabilities,
    /// condition definitions, searchText, or unfiltered retrieval candidates.
    /// </summary>
    [Serializable]
    public class ActorContext
    {
        public ActorPersonaInfo npc = new ActorPersonaInfo();
        public ActorPsychologyInfo psychology = new ActorPsychologyInfo();
        public DialogueStrategy strategy = DialogueStrategy.Evade;
        public string emotion = "guarded";
        public List<AllowedClaim> allowedClaims = new List<AllowedClaim>();
        public string authorizedCoverStory;
        public ActorDealDirective validatedDealDirective;
        public List<string> relevantMemories = new List<string>();
        public List<SessionTurnSummary> recentConversation = new List<SessionTurnSummary>();
        public string playerMessage;
    }

    [Serializable]
    public class ActorResponse
    {
        public string npcReply;
        public string[] citedClaimIds = Array.Empty<string>();
        public bool usedFallback;
        public string rawModelOutput;
    }
}
