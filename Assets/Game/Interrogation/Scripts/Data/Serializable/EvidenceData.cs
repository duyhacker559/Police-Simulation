using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [Serializable]
    public class EvidenceAnalysisStage
    {
        public string stageId;
        public string publicTitle;

        [TextArea(2, 5)]
        public string publicObservation;

        public List<CaseFactSO> requiredDiscoveredFacts = new List<CaseFactSO>();
        public ConditionSet analysisConditions = new ConditionSet();
    }

    [Serializable]
    public class EvidenceLeverage
    {
        public NPCProfileSO targetNPC;

        [Range(0f, 100f)]
        public float impact = 50f;

        public float fearDelta;
        public float trustDelta;

        public List<DealSO> enabledDeals = new List<DealSO>();
        public List<CaseFactSO> relatedFacts = new List<CaseFactSO>();
    }
}
