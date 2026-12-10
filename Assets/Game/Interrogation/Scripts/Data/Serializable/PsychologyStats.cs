using System;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// Dynamic psychological attributes containing strictly Fear and Trust.
    /// </summary>
    [Serializable]
    public class PsychologyStats
    {
        [Range(0f, 100f)]
        [Tooltip("Perceived danger, anxiety, or pressure (0-100).")]
        public float fear = 20f;

        [Range(0f, 100f)]
        [Tooltip("Confidence in the player (0-100).")]
        public float trust = 20f;

        public PsychologyStats Clone()
        {
            return new PsychologyStats
            {
                fear = Mathf.Clamp(fear, 0f, 100f),
                trust = Mathf.Clamp(trust, 0f, 100f)
            };
        }
    }
}
