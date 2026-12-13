using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// LLM Call 2: Generates the NPC's in-character English dialogue strictly bounded
    /// by ActorContext (allowedClaims, authorizedCoverStory, validatedDealDirective).
    /// </summary>
    public sealed class NPCActorService
    {
        private const string DefaultSystemPrompt =
            "You roleplay an NPC during a police interrogation.\n" +
            "Express ONLY facts inside allowedClaims or authorizedCoverStory, matching the NPC's pronouns, speechStyle, and maxResponseSentences.\n" +
            "If dealDirective has directiveType 'fulfilled_and_rewarded', confirm the deal AND reveal the facts in allowedClaims.\n" +
            "If dealDirective has directiveType 'propose_offer' or 'counter_offer', clearly state the offer and price.\n" +
            "Never invent suspects, evidence, locations, passwords, or deals. Output ONLY valid JSON: {\"npcReply\": string, \"citedClaimIds\": string[]}.";

        [Serializable]
        private class ActorPromptPayloadDto
        {
            public ActorPersonaInfo npc = null;
            public string strategy = string.Empty;
            public List<AllowedClaim> allowedClaims = null;
            public string authorizedCoverStory = string.Empty;
            public DealDirectiveDto dealDirective = null;
            public List<string> relevantMemories = null;
            public List<TurnDto> recentConversation = null;
            public string playerMessage = string.Empty;
        }

        [Serializable]
        private class DealDirectiveDto
        {
            public string dealId = string.Empty;
            public string currentStatus = string.Empty;
            public string directiveType = string.Empty;
            public string offerSummary = string.Empty;
            public int proposedPrice = -1;
            public int counterOfferPrice = -1;
        }

        [Serializable]
        private class TurnDto
        {
            public int turnId = 0;
            public string player = string.Empty;
            public string npc = string.Empty;
            public string strategy = string.Empty;
        }

        [Serializable]
        private class ActorResponseDto
        {
            public string npcReply = string.Empty;
            public string[] citedClaimIds = null;
        }

        private readonly ILlmChatClient _chatClient;
        private readonly AISettingsSO _aiSettings;

        public NPCActorService(ILlmChatClient chatClient, AISettingsSO aiSettings)
        {
            _chatClient = chatClient ?? throw new ArgumentNullException(nameof(chatClient));
            _aiSettings = aiSettings;
        }

        public async Task<ActorResponse> GenerateReplyAsync(
            ActorContext context,
            CancellationToken cancellationToken = default)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));

            string systemPrompt = _aiSettings?.prompts?.npcActorPrompt != null &&
                                  !string.IsNullOrWhiteSpace(_aiSettings.prompts.npcActorPrompt.text)
                ? _aiSettings.prompts.npcActorPrompt.text
                : DefaultSystemPrompt;

            string userPrompt = SerializeContext(context);
            float temperature = _aiSettings?.llm != null ? _aiSettings.llm.actorTemperature : 0.65f;
            int maxTokens = _aiSettings?.llm != null ? _aiSettings.llm.maxOutputTokens : 256;

            string raw = await _chatClient.CompleteJsonAsync(
                systemPrompt,
                userPrompt,
                temperature,
                maxTokens,
                cancellationToken);

            return ParseActorResponse(raw);
        }

        private static string SerializeContext(ActorContext context)
        {
            var payload = new ActorPromptPayloadDto
            {
                npc = context.npc,
                strategy = context.strategy.ToString(),
                allowedClaims = context.allowedClaims ?? new List<AllowedClaim>(),
                authorizedCoverStory = context.authorizedCoverStory ?? string.Empty,
                relevantMemories = context.relevantMemories ?? new List<string>(),
                recentConversation = new List<TurnDto>(),
                playerMessage = context.playerMessage ?? string.Empty
            };

            if (context.validatedDealDirective != null)
            {
                payload.dealDirective = new DealDirectiveDto
                {
                    dealId = context.validatedDealDirective.dealId ?? string.Empty,
                    currentStatus = context.validatedDealDirective.currentStatus.ToString(),
                    directiveType = context.validatedDealDirective.directiveType ?? string.Empty,
                    offerSummary = context.validatedDealDirective.offerSummary ?? string.Empty,
                    proposedPrice = context.validatedDealDirective.proposedPrice > 0 ? context.validatedDealDirective.proposedPrice : -1,
                    counterOfferPrice = context.validatedDealDirective.counterOfferPrice ?? -1
                };
            }

            if (context.recentConversation != null)
            {
                for (int i = 0; i < context.recentConversation.Count; i++)
                {
                    SessionTurnSummary t = context.recentConversation[i];
                    if (t == null) continue;
                    payload.recentConversation.Add(new TurnDto
                    {
                        turnId = t.TurnId,
                        player = t.PlayerMessage ?? string.Empty,
                        npc = t.NPCReply ?? string.Empty,
                        strategy = t.StrategyUsed.ToString()
                    });
                }
            }

            return "ActorContext JSON:\n" + JsonUtility.ToJson(payload, true);
        }

        private static ActorResponse ParseActorResponse(string raw)
        {
            string json = LlmJsonUtility.ExtractJsonObject(raw);
            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    var dto = JsonUtility.FromJson<ActorResponseDto>(json);
                    if (dto != null && !string.IsNullOrWhiteSpace(dto.npcReply))
                    {
                        return new ActorResponse
                        {
                            npcReply = dto.npcReply.Trim(),
                            citedClaimIds = dto.citedClaimIds ?? Array.Empty<string>(),
                            usedFallback = false,
                            rawModelOutput = raw
                        };
                    }
                }
                catch (Exception)
                {
                    // Fall through to resilient regex / plain-text extraction (handles truncated JSON or raw newlines).
                }
            }

            // Resilient fallback: extract "npcReply": "..." even if JSON was truncated or had unescaped newlines.
            string extracted = TryExtractNpcReplyField(raw);
            if (!string.IsNullOrWhiteSpace(extracted))
            {
                return new ActorResponse
                {
                    npcReply = extracted,
                    citedClaimIds = Array.Empty<string>(),
                    usedFallback = false,
                    rawModelOutput = raw
                };
            }

            // If model answered in plain text without JSON braces, use it directly so ResponseGuard can still validate it.
            string plain = StripCodeFences(raw);
            if (!string.IsNullOrWhiteSpace(plain) && !plain.StartsWith("{", StringComparison.Ordinal))
            {
                return new ActorResponse
                {
                    npcReply = plain,
                    citedClaimIds = Array.Empty<string>(),
                    usedFallback = false,
                    rawModelOutput = raw
                };
            }

            Debug.LogWarning($"[NPCActorService] Failed to parse npcReply from raw LLM output: {raw}");
            return new ActorResponse
            {
                npcReply = string.Empty,
                citedClaimIds = Array.Empty<string>(),
                usedFallback = false,
                rawModelOutput = raw
            };
        }

        private static string TryExtractNpcReplyField(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            int keyIdx = raw.IndexOf("\"npcReply\"", StringComparison.OrdinalIgnoreCase);
            if (keyIdx < 0) return string.Empty;
            int colonIdx = raw.IndexOf(':', keyIdx + 10);
            if (colonIdx < 0) return string.Empty;
            int startQuote = raw.IndexOf('"', colonIdx + 1);
            if (startQuote < 0) return string.Empty;

            var sb = new System.Text.StringBuilder();
            bool escaped = false;
            for (int i = startQuote + 1; i < raw.Length; i++)
            {
                char c = raw[i];
                if (escaped)
                {
                    switch (c)
                    {
                        case 'n': sb.Append(' '); break;
                        case 'r': break;
                        case 't': sb.Append(' '); break;
                        default: sb.Append(c); break;
                    }
                    escaped = false;
                    continue;
                }
                if (c == '\\') { escaped = true; continue; }
                if (c == '"') break;
                if (c == '\r' || c == '\n') { sb.Append(' '); continue; }
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static string StripCodeFences(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim();
            if (s.StartsWith("```", StringComparison.Ordinal))
            {
                int nl = s.IndexOf('\n');
                if (nl >= 0) s = s.Substring(nl + 1);
                int end = s.LastIndexOf("```", StringComparison.Ordinal);
                if (end >= 0) s = s.Substring(0, end);
            }
            return s.Trim();
        }
    }
}
