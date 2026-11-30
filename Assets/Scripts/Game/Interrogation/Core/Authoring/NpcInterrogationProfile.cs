using UnityEngine;

namespace PoliceSimulation.Interrogation
{
    [CreateAssetMenu(fileName = "NpcInterrogationProfile", menuName = "Interrogation/NPC Profile")]
    public class NpcInterrogationProfile : ScriptableObject
    {
        public NpcProfileData data = new NpcProfileData();
    }
}
