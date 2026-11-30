using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PoliceSimulation.Interrogation
{
    public class LlmIntentResponse
    {
        public bool success;
        public bool isTransientError;
        public string errorMessage;
        public IntentAnalysisResult result;
        public int promptTokens;
        public int completionTokens;
        public string rawContent;
    }

    public class LlmGuidedResponse
    {
        public bool success;
        public bool isTransientError;
        public string errorMessage;
        public string dialogue;
        public NpcEmotion emotion = NpcEmotion.guarded;
        public NpcAnimation animation = NpcAnimation.none;
        public int promptTokens;
        public int completionTokens;
        public string rawContent;
    }

    public class LlmAuthoredResponse
    {
        public bool success;
        public bool isTransientError;
        public string errorMessage;
        public string variantId;
        public int promptTokens;
        public int completionTokens;
        public string rawContent;
    }

    public class LlmHealthResult
    {
        public bool reachable;
        public bool modelFound;
        public string message;
        public List<string> availableModelIds = new List<string>();
    }

    public interface ILlmClient
    {
        string ModelId { get; }
        Task<LlmHealthResult> CheckHealthAsync(CancellationToken ct);
        Task<LlmIntentResponse> AnalyzeIntentAsync(AnalyzerContext ctx, CancellationToken ct);
        Task<LlmGuidedResponse> GenerateGuidedAsync(ActorContext ctx, CancellationToken ct);
        Task<LlmAuthoredResponse> SelectAuthoredAsync(ActorContext ctx, CancellationToken ct);
    }
}
