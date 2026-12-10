using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [CreateAssetMenu(fileName = "Case001", menuName = "Interrogation/Case Definition")]
    public class CaseDefinitionSO : GameDataSO
    {
        public string caseTitle;

        [TextArea(3, 8)]
        public string description;

        [Header("Primary Case Assets")]
        public List<NPCProfileSO> npcs = new List<NPCProfileSO>();
        public List<CaseFactSO> facts = new List<CaseFactSO>();
        public List<EvidenceSO> evidence = new List<EvidenceSO>();
        public List<DealSO> deals = new List<DealSO>();

        [Header("Initial Availability & Resources")]
        public List<NPCProfileSO> initialNPCs = new List<NPCProfileSO>();
        public List<string> initialLocationIds = new List<string>();
        public PlayerResourceSetup initialPlayerResources = new PlayerResourceSetup();

        [Header("Locations, Progression, Objectives & Endings")]
        public List<LocationData> locations = new List<LocationData>();
        public List<ProgressionRuleData> progression = new List<ProgressionRuleData>();
        public List<ObjectiveData> objectives = new List<ObjectiveData>();
        public List<EndingData> endings = new List<EndingData>();

        public override string DisplayName =>
            !string.IsNullOrWhiteSpace(caseTitle) ? caseTitle : base.DisplayName;
    }
}
