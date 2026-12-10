using System;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// Simplified static personality statistics of an NPC.
    /// Honesty, Loyalty, and Pride are represented via NPCTrait, persona descriptions, and behavior settings.
    /// </summary>
    [Serializable]
    public class PersonalityStats
    {
        [Range(0f, 100f)]
        [Tooltip("Resistance to pressure and intimidation.")]
        public float toughness = 50f;

        [Range(0f, 100f)]
        [Tooltip("Preference for financial benefits.")]
        public float greed = 50f;

        public PersonalityStats Clone()
        {
            return new PersonalityStats
            {
                toughness = toughness,
                greed = greed
            };
        }
    }
}
