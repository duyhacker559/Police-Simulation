using System;
using System.Collections.Generic;

namespace PoliceSimulation.Interrogation
{
    [Serializable]
    public class TopicData
    {
        public string topicId;
        public string displayName;
        public string publicDescription;
        public List<string> aliases = new List<string>();
        public bool isPublic = true;
    }

    [Serializable]
    public class FactData
    {
        public string factId;
        public string truthText;
        public List<string> knownByNpcIds = new List<string>();
        public List<string> topicIds = new List<string>();
        public List<string> claimIds = new List<string>();
    }

    [Serializable]
    public class ConditionPredicateData
    {
        public ConditionKind kind;
        public int value;
        public string targetId;
        public DealStatus expectedDealState;
    }

    [Serializable]
    public class ConditionGroupData
    {
        public List<ConditionPredicateData> allOf = new List<ConditionPredicateData>();
    }

    [Serializable]
    public class ClaimVariantData
    {
        public string variantId;
        public string text;
        public NpcEmotion emotion = NpcEmotion.guarded;
        public NpcAnimation animation = NpcAnimation.none;
    }

    [Serializable]
    public class ClaimData
    {
        public string claimId;
        public string relatedFactId;
        public AssertionKind assertionKind = AssertionKind.Truthful;
        public string canonicalText;
        public string topicId;
        public DisclosureLevel disclosureLevel = DisclosureLevel.Full;
        public bool isProgressionCritical;
        public bool isPublic;
        public List<ConditionGroupData> anyOf = new List<ConditionGroupData>();
        public List<string> retractsClaimIds = new List<string>();
        public List<ClaimVariantData> authoredVariants = new List<ClaimVariantData>();
    }

    [Serializable]
    public class EvidenceData
    {
        public string evidenceId;
        public string displayName;
        public string publicDescription;
        public List<string> relatedTopicIds = new List<string>();
        public List<string> contradictsClaimIds = new List<string>();
        public List<string> supportsClaimIds = new List<string>();
        public List<string> aliases = new List<string>();
    }

    [Serializable]
    public class DealData
    {
        public string dealDefinitionId;
        public string displayName;
        public string publicDescription;
        public DealScope scope = DealScope.Team;
        public int minTrustToAccept = 40;
        public string requiredCapability;
        public string fulfillmentEvent;
        public int fulfillmentTrustDelta = 20;
        public int fulfillmentFearDelta = -10;
        public int fulfillmentAngerDelta = -5;
        public List<string> eligibleClaimIdsOnFulfilled = new List<string>();
        public bool unlockOnAccepted;
        public bool repeatRewardAllowed;
        public List<string> aliases = new List<string>();
    }

    [Serializable]
    public class NpcProfileData
    {
        public string npcDefinitionId;
        public string displayName;
        public string pronounSelf = "tôi";
        public string pronounOther = "anh";
        public int initialToughness = 50;
        public int initialFear = 20;
        public int initialTrust = 40;
        public int initialAnger = 10;
        public List<NpcTrait> traits = new List<NpcTrait>();
        public string internalMotivation;
        public string publicRoleDescription;
        public string speechStyleDescription;
        public List<string> knownFactIds = new List<string>();
        public List<string> knownClaimIds = new List<string>();
        public List<string> availableDealIds = new List<string>();
        public OutputPolicy defaultCasePolicy = OutputPolicy.Authored;
    }

    [Serializable]
    public class CaseData
    {
        public string caseDefinitionId;
        public string title;
        public int contentVersion = 1;
        public List<TopicData> topics = new List<TopicData>();
        public List<FactData> facts = new List<FactData>();
        public List<ClaimData> claims = new List<ClaimData>();
        public List<EvidenceData> evidences = new List<EvidenceData>();
        public List<DealData> deals = new List<DealData>();
        public List<NpcProfileData> npcProfiles = new List<NpcProfileData>();
    }

    [Serializable]
    public class TuningData
    {
        public int empathyFear = -3;
        public int empathyTrust = 6;
        public int empathyAnger = -3;

        public int reassureFear = -5;
        public int reassureTrust = 4;
        public int reassureAnger = -2;

        public int threatenFear = 10;
        public int threatenTrust = -8;
        public int threatenAnger = 10;

        public int accuseNoProofFear = 2;
        public int accuseNoProofTrust = -4;
        public int accuseNoProofAnger = 6;

        public int presentRelevantEvidenceFear = 6;
        public int presentRelevantEvidenceTrust = 0;
        public int presentRelevantEvidenceAnger = 2;

        public int validOfferFear = -2;
        public int validOfferTrust = 2;
        public int validOfferAnger = 0;

        public float toughnessPressureFactor = 0.007f;
        public float[] socialRepeatMultipliers = new float[] { 1.0f, 0.25f, 0.0f };
        public int repeatedThreatMaxAngerPerTurn = 4;
        public int maxInputChars = 800;
        public int maxRecentTranscriptTurns = 8;
        public int loadedContextLength = 8192;
        public int reservedOutputTokens = 384;
        public int safetyMarginTokens = 512;
    }
}
