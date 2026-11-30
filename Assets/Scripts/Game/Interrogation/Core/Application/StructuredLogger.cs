using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace PoliceSimulation.Interrogation
{
    [Serializable]
    public class TurnTrace
    {
        public string timestampUtc;
        public string sessionId;
        public string turnId;
        public string caseInstanceId;
        public string npcPersistentId;
        public string playerPersistentId;
        public string modelId;
        public OutputPolicy outputPolicy;
        public DirectorStrategy strategy;
        public string rawIntent;
        public string validatedIntent;
        public string validationNote;
        public int fearBefore, fearAfter;
        public int trustBefore, trustAfter;
        public int angerBefore, angerAfter;
        public float repeatMultiplier;
        public string selectedClaimId;
        public string selectedVariantId;
        public string fallbackReason;
        public int estimatedInputTokens;
        public long analyzerMs;
        public long actorMs;
        public long totalMs;
        public bool committed;
        public bool versionConflict;
        public bool cancelled;
        public string error;
    }

    public class StructuredLogger
    {
        private const int MaxTraces = 100;
        private readonly List<TurnTrace> _traces = new List<TurnTrace>();
        private readonly object _gate = new object();

        public void Record(TurnTrace trace)
        {
            if (trace == null) return;
            lock (_gate)
            {
                _traces.Add(trace);
                if (_traces.Count > MaxTraces)
                    _traces.RemoveAt(0);
            }
        }

        public List<TurnTrace> GetRecentTraces()
        {
            lock (_gate)
            {
                return new List<TurnTrace>(_traces);
            }
        }

        public string ExportTraceJson(string turnId)
        {
            lock (_gate)
            {
                var found = _traces.FindLast(t => t.turnId == turnId);
                return found != null ? JsonConvert.SerializeObject(found, Formatting.Indented) : "{}";
            }
        }
    }
}
