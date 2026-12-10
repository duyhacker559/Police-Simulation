using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    [Serializable]
    public class LLMSettingsData
    {
        public LLMProviderType providerType = LLMProviderType.LMStudio;
        public string baseUrl = "http://localhost:1234/v1";
        public string chatModelId = "qwen2.5-7b-instruct";
        [Range(0f, 2f)] public float intentTemperature = 0.1f;
        [Range(0f, 2f)] public float actorTemperature = 0.65f;
        [Min(256)] public int contextBudgetTokens = 2048;
        [Min(16)] public int maxOutputTokens = 256;
        [Min(1f)] public float timeoutSeconds = 30f;
        [Min(0)] public int maxRetries = 1;
    }

    [Serializable]
    public class EmbeddingSettingsData
    {
        public EmbeddingProviderType providerType = EmbeddingProviderType.LMStudio;
        public string apiBaseUrl = "http://localhost:1234/v1";
        public string embeddingModelId = "text-embedding-bge-m3";
        [Min(1)] public int expectedDimension = 1024;
        [Min(1)] public int batchSize = 16;
        public bool enableCache = true;
        public string cacheRelativeDirectory = "InterrogationCache/Embeddings";
    }

    [Serializable]
    public class RAGSettingsData
    {
        [Min(1)] public int semanticTopK = 20;
        [Min(1)] public int keywordTopK = 20;
        [Min(1)] public int rrfK = 60;
        [Range(0f, 1f)] public float semanticWeight = 0.6f;
        [Range(0f, 1f)] public float keywordWeight = 0.4f;
        [Min(1)] public int maxCaseDocuments = 5;
        [Min(0)] public int maxMemoryDocuments = 4;
        [Min(128)] public int contextTokenBudget = 1500;
        [Min(1)] public int indexVersion = 1;
    }

    [Serializable]
    public class PsychologyRuleData
    {
        public InterrogationIntent intent = InterrogationIntent.AskInformation;
        public float baseFearDelta;
        public float baseTrustDelta;

        [Range(0f, 1f)]
        [Tooltip("Multiplier applied on repeated invocations of the same intent to prevent stat farming.")]
        public float repeatActionMultiplier = 0.5f;

        [Min(0)]
        public int cooldownTurns;
    }

    [Serializable]
    public class PromptSettingsData
    {
        public TextAsset intentAnalyzerPrompt;
        public TextAsset npcActorPrompt;
        public TextAsset responseValidatorPrompt;
        public TextAsset memoryExtractorPrompt;
    }
}
