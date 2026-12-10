using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    [Serializable]
    public class SessionTurnSummary
    {
        public int TurnId;
        public string PlayerMessage;
        public string NPCReply;
        public DialogueStrategy StrategyUsed;
    }

    [Serializable]
    public class InterrogationSessionState
    {
        public string SessionId;
        public string CaseId;
        public string SaveGameId;
        public string NPCId;
        public int TurnNumber;
        public string ActiveTopicId;
        public string ActiveDealId;
        public bool IsActive;
        public List<SessionTurnSummary> RecentTurns = new List<SessionTurnSummary>();
    }

    [Serializable]
    public class MemoryRecord
    {
        public string MemoryId;
        public string SaveGameId;
        public string CaseId;
        public string NPCId;
        public int TurnId;
        public MemoryType MemoryType = MemoryType.ConversationTurn;
        public string Content;
        public List<string> TopicIds = new List<string>();
        public List<string> RelatedFactIds = new List<string>();
        public List<string> RelatedEvidenceIds = new List<string>();
        public List<string> RelatedDealIds = new List<string>();
        public float Importance = 0.5f;
        public TruthStatus TruthStatus = TruthStatus.Unverified;
        public string Provenance;
    }

    [Serializable]
    public class TestimonyRecord
    {
        public string TestimonyId;
        public string NPCId;
        public int TurnId;
        public string ClaimText;
        public List<string> RelatedFactIds = new List<string>();
        public string CoverStoryId;
        public TruthStatus InternalTruthStatus = TruthStatus.Unverified;
        public VerificationStatus PlayerVerificationStatus = VerificationStatus.Unverified;
        public bool IsRetracted;
    }
}
