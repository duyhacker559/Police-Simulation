using UnityEngine;

namespace PoliceSimulation.Interrogation
{
    [CreateAssetMenu(fileName = "InterrogationTuning", menuName = "Interrogation/Tuning")]
    public class InterrogationTuning : ScriptableObject
    {
        public TuningData data = new TuningData();
    }
}
