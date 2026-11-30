using System;
using System.Collections.Generic;

namespace PoliceSimulation.Interrogation
{
    [Serializable]
    public class EvidenceLedgerEntry
    {
        public string evidenceId;
        public string collectedByPlayerId;
        public string collectedEventId;
        public float collectedAtGameTime;
    }

    [Serializable]
    public class EvidencePresentationEntry
    {
        public string presentationEventId;
        public string npcPersistentId;
        public string evidenceId;
        public string presentedByPlayerId;
        public string turnId;
        public float presentedAtGameTime;
    }

    [Serializable]
    public class DealInstance
    {
        public string dealInstanceId;
        public string dealDefinitionId;
        public string npcPersistentId;
        public string proposerPlayerId;
        public string targetId;
        public DealStatus status;
        public bool rewardGranted;
        public float createdAtGameTime;
        public float updatedAtGameTime;
    }

    [Serializable]
    public class TestimonyEntry
    {
        public string testimonyId;
        public string npcPersistentId;
        public string speakerPlayerContext;
        public string claimId;
        public string turnId;
        public string deliveredText;
        public float createdAtGameTime;
        public List<string> retractsTestimonyIds = new List<string>();
    }

    [Serializable]
    public class TranscriptEntry
    {
        public string turnId;
        public string speakerRole; // "player" or "npc"
        public string playerPersistentId;
        public InfoSource source;
        public string text;
        public string topicId;
        public float gameTime;
    }

    [Serializable]
    public class NpcRuntimeState
    {
        public string npcPersistentId;
        public string npcDefinitionId;
        public int stateVersion = 1;
        public int toughness = 50;
        public int fear = 20;
        public int anger = 10;
        public Dictionary<string, int> trustByPlayer = new Dictionary<string, int>();
        public HashSet<string> disclosedClaimIds = new HashSet<string>();
        public HashSet<string> verifiedContradictionClaimIds = new HashSet<string>();
        public Dictionary<string, int> actionRepeatCounts = new Dictionary<string, int>();
        public List<TestimonyEntry> testimonies = new List<TestimonyEntry>();
        public List<TranscriptEntry> recentTranscript = new List<TranscriptEntry>();
        public string lastTopicId;

        public int GetTrust(string playerPersistentId, int defaultTrust)
        {
            if (string.IsNullOrEmpty(playerPersistentId)) return defaultTrust;
            return trustByPlayer.TryGetValue(playerPersistentId, out int val) ? val : defaultTrust;
        }

        public void SetTrust(string playerPersistentId, int value)
        {
            if (string.IsNullOrEmpty(playerPersistentId)) return;
            trustByPlayer[playerPersistentId] = Math.Clamp(value, 0, 100);
        }
    }

    [Serializable]
    public class CaseRuntimeState
    {
        public string caseInstanceId;
        public string caseDefinitionId;
        public int caseStateVersion = 1;
        public HashSet<string> playerCapabilities = new HashSet<string>();
        public Dictionary<string, EvidenceLedgerEntry> collectedEvidence = new Dictionary<string, EvidenceLedgerEntry>();
        public List<EvidencePresentationEntry> evidencePresentations = new List<EvidencePresentationEntry>();
        public List<DealInstance> dealInstances = new List<DealInstance>();
        public Dictionary<string, NpcRuntimeState> npcs = new Dictionary<string, NpcRuntimeState>();
        public HashSet<string> processedEventIds = new HashSet<string>();
        public Dictionary<string, TurnResult> committedTurnCache = new Dictionary<string, TurnResult>();
        public List<string> committedTurnOrder = new List<string>();
    }

    public class TurnSnapshot
    {
        public SessionKey session;
        public ExpectedVersions versions;
        public CaseData caseData;
        public NpcProfileData npcProfile;
        public TuningData tuning;
        public NpcRuntimeState npcStateClone;
        public CaseRuntimeState caseStateClone;
        public float currentGameTime;
    }
}
