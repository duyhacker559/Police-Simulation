using UnityEngine;

namespace PoliceSimulation.Interrogation
{
    [CreateAssetMenu(fileName = "InterrogationLlmSettings", menuName = "Interrogation/LLM Settings")]
    public class InterrogationLlmSettings : ScriptableObject
    {
        [Header("LM Studio Endpoint")]
        public string baseUrl = "http://127.0.0.1:1234/v1";
        public string modelId = "qwen2.5-7b-instruct-1m";

        [Header("Sampling & Limits")]
        public float analyzerTemperature = 0.1f;
        public int analyzerMaxTokens = 384;
        public int analyzerTimeoutSeconds = 15;

        public float guidedTemperature = 0.5f;
        public int guidedMaxTokens = 384;
        public int guidedTimeoutSeconds = 20;

        public float authoredTemperature = 0.1f;
        public int authoredMaxTokens = 64;
        public int authoredTimeoutSeconds = 10;

        public int totalTurnDeadlineSeconds = 40;
        public int loadedContextLength = 8192;
        public int reservedOutputTokens = 384;
        public int safetyMarginTokens = 512;

        [Header("Runtime Behavior")]
        public bool skipAuthoredLlmSelector = false;
    }
}
