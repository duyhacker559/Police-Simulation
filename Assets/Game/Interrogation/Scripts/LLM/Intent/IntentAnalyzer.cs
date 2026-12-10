using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// LLM Call 1: Classifies the player's message into an InterrogationIntent and extracts keywords.
    /// Never evaluates rules, modifies fear/trust, or reveals facts.
    /// </summary>
    public sealed class IntentAnalyzer
    {
        private const string DefaultSystemPrompt =
            "You are an intent analyzer for a detective interrogation game.\n" +
            "Classify playerMessage into exactly one InterrogationIntent and extract matchedKeywords.\n" +
            "Output ONLY valid JSON: {\"intent\": string, \"matchedKeywords\": string[], \"targetDealId\": string, \"proposedPrice\": int, \"needsClarification\": bool, \"confidence\": float}.";

        [Serializable]
        private class IntentResponseDto
        {
            public string intent = "Unknown";
            public string[] matchedKeywords = null;
            public string targetDealId = string.Empty;
            public int proposedPrice = -1;
            public bool needsClarification = false;
            public float confidence = 0.5f;
        }

        private readonly ILlmChatClient _chatClient;
        private readonly AISettingsSO _aiSettings;

        public IntentAnalyzer(ILlmChatClient chatClient, AISettingsSO aiSettings)
        {
            _chatClient = chatClient ?? throw new ArgumentNullException(nameof(chatClient));
            _aiSettings = aiSettings;
        }

        public async Task<IntentResult> AnalyzeAsync(
            IntentRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            if (string.IsNullOrWhiteSpace(request.playerMessage))
            {
                return new IntentResult
                {
                    intent = InterrogationIntent.Unknown,
                    needsClarification = true,
                    confidence = 0f
                };
            }

            string systemPrompt = _aiSettings?.prompts?.intentAnalyzerPrompt != null &&
                                  !string.IsNullOrWhiteSpace(_aiSettings.prompts.intentAnalyzerPrompt.text)
                ? _aiSettings.prompts.intentAnalyzerPrompt.text
                : DefaultSystemPrompt;

            string userPrompt = BuildUserPrompt(request);
            float temperature = _aiSettings?.llm != null ? _aiSettings.llm.intentTemperature : 0.1f;
            int maxTokens = _aiSettings?.llm != null ? Mathf.Min(_aiSettings.llm.maxOutputTokens, 200) : 180;

            string raw = await _chatClient.CompleteJsonAsync(
                systemPrompt,
                userPrompt,
                temperature,
                maxTokens,
                cancellationToken);

            return ParseIntentResult(raw);
        }

        private static string BuildUserPrompt(IntentRequest request)
        {
            var sb = new StringBuilder(512);
            sb.AppendLine("Valid intents: AskInformation, Empathy, Flatter, Reassure, Pressure, Accuse, PresentRelevantEvidence, ChallengeTestimony, OfferRelevantBenefit, FulfillPromise, BreakPromise, Unknown");
            sb.Append("CaseId: ").AppendLine(request.caseId ?? string.Empty);
            sb.Append("NPCId: ").AppendLine(request.npcId ?? string.Empty);

            if (!string.IsNullOrWhiteSpace(request.activeEvidenceId))
            {
                sb.Append("ActiveEvidenceId: ").AppendLine(request.activeEvidenceId);
            }

            if (request.availableKeywords != null && request.availableKeywords.Length > 0)
            {
                sb.Append("KnownKeywords: ").AppendLine(string.Join(", ", request.availableKeywords));
            }

            if (request.availableDeals != null && request.availableDeals.Count > 0)
            {
                sb.AppendLine("AvailableDeals (match targetDealId + OfferRelevantBenefit when player offers/agrees to these terms in English or Vietnamese):");
                for (int i = 0; i < request.availableDeals.Count; i++)
                {
                    IntentDealHint d = request.availableDeals[i];
                    if (d == null) continue;
                    string pricePart = d.benefitType == DealBenefitType.Money ? $" price={d.price}" : "";
                    sb.AppendLine($"- {d.dealId} [{d.benefitType}{pricePart} | status={d.status} | ready={d.requirementsMet}]: {d.title} — {d.description}");
                }
            }

            if (request.recentTurns != null && request.recentTurns.Count > 0)
            {
                sb.AppendLine("RecentTurns:");
                int start = Mathf.Max(0, request.recentTurns.Count - 3);
                for (int i = start; i < request.recentTurns.Count; i++)
                {
                    SessionTurnSummary t = request.recentTurns[i];
                    if (t == null) continue;
                    sb.Append("- P: ").AppendLine(t.PlayerMessage ?? string.Empty);
                    sb.Append("  N: ").AppendLine(t.NPCReply ?? string.Empty);
                }
            }

            sb.Append("PlayerMessage: ").AppendLine(request.playerMessage);
            sb.AppendLine("Respond with valid JSON only. Use proposedPrice = -1 if no price is mentioned.");
            return sb.ToString();
        }

        private static IntentResult ParseIntentResult(string raw)
        {
            string json = LlmJsonUtility.ExtractJsonObject(raw);
            if (string.IsNullOrWhiteSpace(json))
            {
                return FallbackUnknown();
            }

            try
            {
                var dto = JsonUtility.FromJson<IntentResponseDto>(json);
                if (dto == null)
                {
                    return FallbackUnknown();
                }

                InterrogationIntent parsedIntent = InterrogationIntent.Unknown;
                bool validIntent = !string.IsNullOrWhiteSpace(dto.intent) &&
                                   Enum.TryParse(dto.intent.Trim(), ignoreCase: true, out parsedIntent);

                var cleanedKeywords = new List<string>();
                if (dto.matchedKeywords != null)
                {
                    for (int i = 0; i < dto.matchedKeywords.Length; i++)
                    {
                        string kw = dto.matchedKeywords[i];
                        if (!string.IsNullOrWhiteSpace(kw))
                        {
                            cleanedKeywords.Add(kw.Trim());
                        }
                    }
                }

                return new IntentResult
                {
                    intent = validIntent ? parsedIntent : InterrogationIntent.Unknown,
                    matchedKeywords = cleanedKeywords.ToArray(),
                    targetDealId = string.IsNullOrWhiteSpace(dto.targetDealId) ? null : dto.targetDealId.Trim(),
                    proposedPrice = dto.proposedPrice >= 0 ? (int?)dto.proposedPrice : null,
                    needsClarification = !validIntent || dto.needsClarification,
                    confidence = Mathf.Clamp01(dto.confidence)
                };
            }
            catch (Exception)
            {
                return FallbackUnknown();
            }
        }

        private static IntentResult FallbackUnknown()
        {
            return new IntentResult
            {
                intent = InterrogationIntent.Unknown,
                matchedKeywords = Array.Empty<string>(),
                needsClarification = true,
                confidence = 0f
            };
        }
    }
}
