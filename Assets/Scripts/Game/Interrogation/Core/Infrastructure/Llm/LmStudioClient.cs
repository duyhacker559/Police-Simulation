using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PoliceSimulation.Interrogation
{
    public class LmStudioClient : ILlmClient, IDisposable
    {
        private readonly HttpClient _http;
        private readonly InterrogationLlmSettings _settings;
        private readonly string _baseUrl;
        private readonly string _apiToken;

        public string ModelId { get; }

        public LmStudioClient(InterrogationLlmSettings settings, string runtimeApiToken = null)
        {
            _settings = settings;
            string rawUrl = settings != null && !string.IsNullOrWhiteSpace(settings.baseUrl)
                ? settings.baseUrl.TrimEnd('/')
                : "http://127.0.0.1:1234/v1";
            _baseUrl = rawUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? rawUrl : rawUrl + "/v1";

            ModelId = settings != null && !string.IsNullOrWhiteSpace(settings.modelId)
                ? settings.modelId.Trim()
                : "qwen2.5-7b-instruct-1m";

            _apiToken = !string.IsNullOrEmpty(runtimeApiToken)
                ? runtimeApiToken
                : Environment.GetEnvironmentVariable("LM_STUDIO_API_KEY");

            _http = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(settings != null ? Math.Max(30, settings.totalTurnDeadlineSeconds) : 40)
            };
        }

        public async Task<LlmHealthResult> CheckHealthAsync(CancellationToken ct)
        {
            var res = new LlmHealthResult();
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"{_baseUrl}/models");
                ApplyAuth(req);
                using var resp = await _http.SendAsync(req, ct);
                string body = await resp.Content.ReadAsStringAsync();

                if (!resp.IsSuccessStatusCode)
                {
                    res.reachable = true;
                    res.message = $"LM Studio returned HTTP {(int)resp.StatusCode}: {resp.ReasonPhrase}";
                    return res;
                }

                res.reachable = true;
                var json = JObject.Parse(body);
                var data = json["data"] as JArray;
                if (data != null)
                {
                    foreach (var item in data)
                    {
                        string id = item["id"]?.ToString();
                        if (!string.IsNullOrEmpty(id))
                        {
                            res.availableModelIds.Add(id);
                            if (string.Equals(id, ModelId, StringComparison.Ordinal))
                                res.modelFound = true;
                        }
                    }
                }

                res.message = res.modelFound
                    ? $"Connected to LM Studio. Model '{ModelId}' is available."
                    : $"Connected to LM Studio, but model '{ModelId}' was not found in /v1/models.";
                return res;
            }
            catch (Exception ex)
            {
                res.reachable = false;
                res.message = $"Cannot reach LM Studio at {_baseUrl}: {ex.Message}";
                return res;
            }
        }

        public async Task<LlmIntentResponse> AnalyzeIntentAsync(AnalyzerContext ctx, CancellationToken ct)
        {
            var outResp = new LlmIntentResponse();
            var schema = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["primaryIntent"] = new JObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JArray(Enum.GetNames(typeof(PlayerIntent)))
                    },
                    ["topicId"] = new JObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JArray(ctx.candidateTopicIds.Count > 0 ? ctx.candidateTopicIds : new List<string> { "none" })
                    },
                    ["targetId"] = new JObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JArray(ctx.candidateTargetIds.Count > 0 ? ctx.candidateTargetIds : new List<string> { "none" })
                    },
                    ["proposedDealId"] = new JObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JArray(ctx.candidateDealIds.Count > 0 ? ctx.candidateDealIds : new List<string> { "none" })
                    },
                    ["mentionedEvidenceIds"] = new JObject
                    {
                        ["type"] = "array",
                        ["items"] = ctx.candidateEvidenceIds.Count > 0
                            ? new JObject { ["type"] = "string", ["enum"] = new JArray(ctx.candidateEvidenceIds) }
                            : new JObject { ["type"] = "string" },
                        ["maxItems"] = 3
                    },
                    ["needsClarification"] = new JObject { ["type"] = "boolean" }
                },
                ["required"] = new JArray("primaryIntent", "topicId", "targetId", "proposedDealId", "mentionedEvidenceIds", "needsClarification"),
                ["additionalProperties"] = false
            };

            float temp = _settings != null ? _settings.analyzerTemperature : 0.1f;
            int maxTok = _settings != null ? _settings.analyzerMaxTokens : 384;
            int timeoutSec = _settings != null ? _settings.analyzerTimeoutSeconds : 15;

            var api = await PostChatCompletionAsync(
                PromptBuilder.BuildAnalyzerSystemPrompt(),
                PromptBuilder.BuildAnalyzerUserPrompt(ctx),
                "npc_intent_analysis",
                schema,
                temp,
                maxTok,
                timeoutSec,
                ct);

            outResp.promptTokens = api.promptTokens;
            outResp.completionTokens = api.completionTokens;
            outResp.rawContent = api.content;
            outResp.isTransientError = api.isTransientError;

            if (!api.success)
            {
                outResp.errorMessage = api.errorMessage;
                return outResp;
            }

            try
            {
                var parsed = JsonConvert.DeserializeObject<IntentAnalysisResult>(api.content);
                if (parsed == null)
                {
                    outResp.errorMessage = "Empty intent JSON.";
                    return outResp;
                }
                outResp.result = parsed;
                outResp.success = true;
                return outResp;
            }
            catch (Exception ex)
            {
                outResp.isTransientError = true;
                outResp.errorMessage = $"Failed to parse intent JSON: {ex.Message}";
                return outResp;
            }
        }

        public async Task<LlmGuidedResponse> GenerateGuidedAsync(ActorContext ctx, CancellationToken ct)
        {
            var outResp = new LlmGuidedResponse();

            var emotionNames = new JArray();
            foreach (var e in ctx.allowedEmotions) emotionNames.Add(e.ToString());
            if (emotionNames.Count == 0) emotionNames.Add("guarded");

            var animNames = new JArray();
            foreach (var a in ctx.allowedAnimations) animNames.Add(a.ToString());
            if (animNames.Count == 0) animNames.Add("none");

            var schema = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["dialogue"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 600 },
                    ["emotion"] = new JObject { ["type"] = "string", ["enum"] = emotionNames },
                    ["animation"] = new JObject { ["type"] = "string", ["enum"] = animNames }
                },
                ["required"] = new JArray("dialogue", "emotion", "animation"),
                ["additionalProperties"] = false
            };

            float temp = _settings != null ? _settings.guidedTemperature : 0.5f;
            int maxTok = _settings != null ? _settings.guidedMaxTokens : 384;
            int timeoutSec = _settings != null ? _settings.guidedTimeoutSeconds : 20;

            var api = await PostChatCompletionAsync(
                PromptBuilder.BuildGuidedSystemPrompt(),
                PromptBuilder.BuildGuidedUserPrompt(ctx),
                "npc_guided_dialogue",
                schema,
                temp,
                maxTok,
                timeoutSec,
                ct);

            outResp.promptTokens = api.promptTokens;
            outResp.completionTokens = api.completionTokens;
            outResp.rawContent = api.content;
            outResp.isTransientError = api.isTransientError;

            if (!api.success)
            {
                outResp.errorMessage = api.errorMessage;
                return outResp;
            }

            try
            {
                var obj = JObject.Parse(api.content);
                outResp.dialogue = obj["dialogue"]?.ToString();
                if (Enum.TryParse<NpcEmotion>(obj["emotion"]?.ToString(), out var em))
                    outResp.emotion = em;
                if (Enum.TryParse<NpcAnimation>(obj["animation"]?.ToString(), out var an))
                    outResp.animation = an;
                outResp.success = !string.IsNullOrWhiteSpace(outResp.dialogue);
                if (!outResp.success) outResp.errorMessage = "Empty dialogue field.";
                return outResp;
            }
            catch (Exception ex)
            {
                outResp.isTransientError = true;
                outResp.errorMessage = $"Failed to parse guided JSON: {ex.Message}";
                return outResp;
            }
        }

        public async Task<LlmAuthoredResponse> SelectAuthoredAsync(ActorContext ctx, CancellationToken ct)
        {
            var outResp = new LlmAuthoredResponse();
            var variantIds = new JArray();
            foreach (var v in ctx.candidateVariants) variantIds.Add(v.variantId);

            var schema = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["variantId"] = new JObject { ["type"] = "string", ["enum"] = variantIds }
                },
                ["required"] = new JArray("variantId"),
                ["additionalProperties"] = false
            };

            float temp = _settings != null ? _settings.authoredTemperature : 0.1f;
            int maxTok = _settings != null ? _settings.authoredMaxTokens : 64;
            int timeoutSec = _settings != null ? _settings.authoredTimeoutSeconds : 10;

            var api = await PostChatCompletionAsync(
                PromptBuilder.BuildAuthoredSystemPrompt(ctx),
                ctx.playerInput ?? string.Empty,
                "npc_authored_selection",
                schema,
                temp,
                maxTok,
                timeoutSec,
                ct);

            outResp.promptTokens = api.promptTokens;
            outResp.completionTokens = api.completionTokens;
            outResp.rawContent = api.content;
            outResp.isTransientError = api.isTransientError;

            if (!api.success)
            {
                outResp.errorMessage = api.errorMessage;
                return outResp;
            }

            try
            {
                var obj = JObject.Parse(api.content);
                outResp.variantId = obj["variantId"]?.ToString();
                outResp.success = !string.IsNullOrEmpty(outResp.variantId);
                if (!outResp.success) outResp.errorMessage = "Missing variantId.";
                return outResp;
            }
            catch (Exception ex)
            {
                outResp.isTransientError = true;
                outResp.errorMessage = $"Failed to parse authored JSON: {ex.Message}";
                return outResp;
            }
        }

        private async Task<(bool success, bool isTransientError, string content, string errorMessage, int promptTokens, int completionTokens)>
            PostChatCompletionAsync(
                string systemPrompt,
                string userPrompt,
                string schemaName,
                JObject schema,
                float temperature,
                int maxTokens,
                int timeoutSeconds,
                CancellationToken outerCt)
        {
            var payload = new JObject
            {
                ["model"] = ModelId,
                ["messages"] = new JArray
                {
                    new JObject { ["role"] = "system", ["content"] = systemPrompt },
                    new JObject { ["role"] = "user", ["content"] = userPrompt }
                },
                ["temperature"] = temperature,
                ["max_tokens"] = maxTokens,
                ["stream"] = false,
                ["response_format"] = new JObject
                {
                    ["type"] = "json_schema",
                    ["json_schema"] = new JObject
                    {
                        ["name"] = schemaName,
                        ["strict"] = true,
                        ["schema"] = schema
                    }
                }
            };

            using var stageCts = CancellationTokenSource.CreateLinkedTokenSource(outerCt);
            stageCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(3, timeoutSeconds)));

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/chat/completions");
                ApplyAuth(req);
                req.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");

                using var resp = await _http.SendAsync(req, stageCts.Token);
                string body = await resp.Content.ReadAsStringAsync();

                if (!resp.IsSuccessStatusCode)
                {
                    bool transient = (int)resp.StatusCode >= 500 || resp.StatusCode == HttpStatusCode.RequestTimeout;
                    return (false, transient, null, $"HTTP {(int)resp.StatusCode}: {body}", 0, 0);
                }

                var envelope = JObject.Parse(body);
                if (envelope["error"] != null)
                {
                    return (false, false, null, $"API error: {envelope["error"]}", 0, 0);
                }

                var choices = envelope["choices"] as JArray;
                if (choices == null || choices.Count == 0)
                {
                    return (false, true, null, "No choices returned from LM Studio.", 0, 0);
                }

                string finishReason = choices[0]["finish_reason"]?.ToString();
                if (string.Equals(finishReason, "length", StringComparison.OrdinalIgnoreCase))
                {
                    return (false, true, null, "Output truncated (finish_reason=length).", 0, 0);
                }

                string content = choices[0]["message"]?["content"]?.ToString();
                int pTok = envelope["usage"]?["prompt_tokens"]?.Value<int>() ?? 0;
                int cTok = envelope["usage"]?["completion_tokens"]?.Value<int>() ?? 0;

                if (string.IsNullOrWhiteSpace(content))
                {
                    return (false, true, null, "Empty message content.", pTok, cTok);
                }

                return (true, false, content, null, pTok, cTok);
            }
            catch (OperationCanceledException) when (!outerCt.IsCancellationRequested)
            {
                return (false, true, null, $"Stage timed out after {timeoutSeconds}s.", 0, 0);
            }
            catch (OperationCanceledException)
            {
                return (false, false, null, "Cancelled.", 0, 0);
            }
            catch (HttpRequestException ex)
            {
                return (false, true, null, $"Network error: {ex.Message}", 0, 0);
            }
            catch (Exception ex)
            {
                return (false, false, null, $"Unexpected error: {ex.Message}", 0, 0);
            }
        }

        private void ApplyAuth(HttpRequestMessage req)
        {
            if (!string.IsNullOrEmpty(_apiToken))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiToken);
        }

        public void Dispose()
        {
            _http?.Dispose();
        }
    }
}
