using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [CreateAssetMenu(fileName = "Evidence_", menuName = "Interrogation/Evidence")]
    public class EvidenceSO : GameDataSO
    {
        public string evidenceTitle;
        public EvidenceType evidenceType = EvidenceType.Document;

        [TextArea(2, 5)]
        public string publicDescription;

        [Header("Media")]
        public Sprite image;
        public UnityEngine.Object mediaAsset;
        public bool usesPlaceholderMedia = true;

        [Header("Source & Semantics")]
        public string sourceLocationId;
        public List<string> keywords = new List<string>();
        public List<CaseFactSO> relatedFacts = new List<CaseFactSO>();

        [Header("Analysis & Leverage")]
        public List<EvidenceAnalysisStage> analysisStages = new List<EvidenceAnalysisStage>();
        public List<EvidenceLeverage> leverage = new List<EvidenceLeverage>();

        [Header("Hidden Metadata (Never Exposed to Player UI)")]
        [TextArea(2, 4)]
        public string internalMetadataNotes;

        public override string DisplayName =>
            !string.IsNullOrWhiteSpace(evidenceTitle) ? evidenceTitle : base.DisplayName;
    }
}
