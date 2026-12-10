using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    /// <summary>
    /// Runtime ownership, analysis, and NPC presentation state for an EvidenceSO item.
    /// </summary>
    [Serializable]
    public class EvidenceState
    {
        public string EvidenceId;
        public bool IsCollected;
        public string CurrentStageId;
        public HashSet<string> CompletedAnalysisStages = new HashSet<string>();
        public HashSet<string> PresentedToNpcIds = new HashSet<string>();

        public EvidenceState()
        {
        }

        public EvidenceState(string evidenceId)
        {
            EvidenceId = evidenceId;
        }

        public void MarkCollected(string initialStageId = null)
        {
            IsCollected = true;
            if (string.IsNullOrWhiteSpace(CurrentStageId) && !string.IsNullOrWhiteSpace(initialStageId))
            {
                CurrentStageId = initialStageId;
            }
        }

        public void MarkAnalyzed(string stageId)
        {
            if (string.IsNullOrWhiteSpace(stageId)) return;
            CompletedAnalysisStages.Add(stageId);
            CurrentStageId = stageId;
        }

        public bool IsAnalyzed(string requiredStageId = null)
        {
            if (string.IsNullOrWhiteSpace(requiredStageId))
            {
                return CompletedAnalysisStages.Count > 0;
            }
            return CompletedAnalysisStages.Contains(requiredStageId);
        }

        public void MarkPresentedTo(string npcId)
        {
            if (!string.IsNullOrWhiteSpace(npcId))
            {
                PresentedToNpcIds.Add(npcId);
            }
        }

        public bool WasPresentedTo(string npcId)
        {
            return !string.IsNullOrWhiteSpace(npcId) && PresentedToNpcIds.Contains(npcId);
        }
    }

    /// <summary>
    /// Tracks case facts discovered by the player and their highest disclosed level.
    /// </summary>
    [Serializable]
    public class PlayerKnowledgeState
    {
        public Dictionary<string, DisclosureLevel> DiscoveredFacts = new Dictionary<string, DisclosureLevel>();

        public void DiscoverFact(string factId, DisclosureLevel level)
        {
            if (string.IsNullOrWhiteSpace(factId) || level == DisclosureLevel.None) return;

            if (!DiscoveredFacts.TryGetValue(factId, out DisclosureLevel existing) || level > existing)
            {
                DiscoveredFacts[factId] = level;
            }
        }

        public DisclosureLevel GetDisclosureLevel(string factId)
        {
            if (string.IsNullOrWhiteSpace(factId)) return DisclosureLevel.None;
            return DiscoveredFacts.TryGetValue(factId, out DisclosureLevel level)
                ? level
                : DisclosureLevel.None;
        }

        public bool IsFactDiscovered(string factId, DisclosureLevel minimumLevel = DisclosureLevel.Hint)
        {
            return GetDisclosureLevel(factId) >= minimumLevel;
        }
    }
}
