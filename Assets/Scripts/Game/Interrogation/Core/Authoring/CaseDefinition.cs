using UnityEngine;

namespace PoliceSimulation.Interrogation
{
    [CreateAssetMenu(fileName = "CaseDefinition", menuName = "Interrogation/Case Definition")]
    public class CaseDefinition : ScriptableObject
    {
        public CaseData data = new CaseData();
    }
}
