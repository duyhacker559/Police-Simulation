using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [Serializable]
    public class KnowledgeEntry
    {
        public string knowledgeId;

        [Tooltip("Optional case scope ID (e.g., CASE_001). Empty inherits the owning case when NPC belongs to a single case.")]
        public string caseId;

        public CaseFactSO fact;
        public KnowledgeType knowledgeType = KnowledgeType.DirectKnowledge;

        [Range(0f, 1f)]
        public float certainty = 1f;

        [TextArea(2, 5)]
        [Tooltip("NPC-specific belief; required for FalseBelief without exposing canonical truth.")]
        public string personalBelief;

        public List<DisclosureEntry> disclosures = new List<DisclosureEntry>();

        [Header("Cover Story (Authorized Denial/Evasion)")]
        [TextArea(2, 5)]
        public string coverStory;
        public ConditionSet coverStoryConditions = new ConditionSet();
        public List<EvidenceSO> coverStoryContradictions = new List<EvidenceSO>();
    }
}
