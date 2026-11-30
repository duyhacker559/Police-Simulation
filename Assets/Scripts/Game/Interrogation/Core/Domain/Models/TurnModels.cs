using System;
using System.Collections.Generic;

namespace PoliceSimulation.Interrogation
{
    [Serializable]
    public class TurnRequest
    {
        public SessionKey session;
        public string turnId;
        public long sequenceNumber;
        public TurnCommandType commandType = TurnCommandType.Chat;
        public string inputText;
        public string commandTargetId; // evidenceId or dealDefinitionId/dealInstanceId
        public float gameTime;
    }

    [Serializable]
    public class IntentAnalysisResult
    {
        public PlayerIntent primaryIntent = PlayerIntent.unknown;
        public string topicId = "none";
        public string targetId = "none";
        public string proposedDealId = "none";
        public List<string> mentionedEvidenceIds = new List<string>();
        public bool needsClarification;
    }

    [Serializable]
    public class ValidatedPlayerAction
    {
        public TurnCommandType commandType;
        public PlayerIntent intent;
        public string topicId;
        public string targetId;
        public string dealDefinitionId;
        public string dealInstanceId;
        public string presentedEvidenceId;
        public List<string> mentionedEvidenceIds = new List<string>();
        public bool needsClarification;
        public string validationNote;
    }

    [Serializable]
    public class StateDelta
    {
        public int fearDelta;
        public int trustDelta;
        public int angerDelta;
        public string repeatActionKey;
        public bool incrementRepeatCount;
        public float repeatMultiplierUsed = 1f;
        public string newTopicId;
        public string newEvidencePresentationId;
        public EvidencePresentationEntry evidencePresentationEntry;
        public string verifiedContradictionClaimId;
        public DealInstance dealUpsert;
        public string processedEventId;
    }

    [Serializable]
    public class TurnPlan
    {
        public string decisionId;
        public DirectorStrategy strategy;
        public OutputPolicy outputPolicy;
        public string selectedClaimId;
        public ClaimData selectedClaim;
        public List<string> eligibleClaimIds = new List<string>();
        public List<string> retractsTestimonyIds = new List<string>();
        public StateDelta stateDelta = new StateDelta();
        public List<NpcEmotion> allowedEmotions = new List<NpcEmotion> { NpcEmotion.guarded, NpcEmotion.nervous, NpcEmotion.angry, NpcEmotion.calm };
        public List<NpcAnimation> allowedAnimations = new List<NpcAnimation> { NpcAnimation.none, NpcAnimation.look_away, NpcAnimation.nod };
        public string behaviorDescription;
        public string responsePlanSummary;
        public bool isIgnorance;
        public bool allowDealAcceptance;
        public string dealIdInvolved;
    }

    [Serializable]
    public class TurnResult
    {
        public string turnId;
        public string decisionId;
        public string finalDialogue;
        public NpcEmotion emotion = NpcEmotion.guarded;
        public NpcAnimation animation = NpcAnimation.none;
        public StateDelta validatedStateDelta;
        public List<TestimonyEntry> authoredTestimonyEntries = new List<TestimonyEntry>();
        public List<string> verifiedEvents = new List<string>();
        public OutputPolicy outputPolicy;
        public string selectedVariantId;
        public string fallbackReason;
        public bool isError;
        public string errorMessage;
        public bool endConversation;
    }

    public class CommitResult
    {
        public bool success;
        public bool wasDeduplicated;
        public bool versionConflict;
        public TurnResult committedResult;
        public string failureReason;
    }
}
