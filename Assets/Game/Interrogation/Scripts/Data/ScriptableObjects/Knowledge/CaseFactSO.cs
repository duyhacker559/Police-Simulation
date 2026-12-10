using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [CreateAssetMenu(fileName = "Fact_", menuName = "Interrogation/Case Fact")]
    public class CaseFactSO : GameDataSO
    {
        public string factTitle;
        public FactCategory category = FactCategory.GeneralKnowledge;

        [TextArea(3, 8)]
        public string content;

        public List<string> keywords = new List<string>();
        public List<string> searchAliases = new List<string>();

        [Range(0f, 1f)]
        public float importance = 0.5f;

        public bool indexable = true;

        public StructuredFactValue structuredValue = new StructuredFactValue();

        public override string DisplayName =>
            !string.IsNullOrWhiteSpace(factTitle) ? factTitle : base.DisplayName;
    }
}
