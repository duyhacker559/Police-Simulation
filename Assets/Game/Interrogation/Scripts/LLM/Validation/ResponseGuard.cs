using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace PoliceInterrogation
{
    /// <summary>
    /// Deterministic pure-C# guard on Call 2 output.
    /// Filters citedClaimIds to authorized claims, blocks leaks of undisclosed structured secrets
    /// (passwords, codes, identities), trims to maxResponseSentences, and falls back safely.
    /// </summary>
    public sealed class ResponseGuard
    {
        // Matches "$200", "$ 200", "200$", "200 đô", "200 đô la", "200 USD", "200 dollars", "200 bucks"
        private static readonly Regex CurrencyAmountRegex = new Regex(
            @"(?<prefix>\$\s*)(?<num>\d+)|(?<num2>\d+)(?<suffix>\s*(?:\$|đô la\b|đô\b|do la\b|usd\b|dollars?\b|bucks?\b))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public ActorResponse ValidateAndSanitize(
            ActorResponse rawResponse,
            ActorContext context,
            DirectorDecision decision,
            CaseDataRepository repository,
            CaseState caseState)
        {
            string fallback = !string.IsNullOrWhiteSpace(decision?.fallbackResponse)
                ? decision.fallbackResponse
                : "I have nothing more to say.";

            if (rawResponse == null || string.IsNullOrWhiteSpace(rawResponse.npcReply))
            {
                UnityEngine.Debug.LogWarning($"[ResponseGuard] Empty npcReply from LLM; using fallback. Raw: {rawResponse?.rawModelOutput}");
                return BuildFallback(fallback, rawResponse?.rawModelOutput);
            }

            string reply = rawResponse.npcReply.Trim();

            if (ContainsUndisclosedSecret(reply, context, repository, caseState, out string leakedFactId))
            {
                UnityEngine.Debug.LogWarning($"[ResponseGuard] Blocked undisclosed secret '{leakedFactId}' in reply; using fallback.");
                return BuildFallback(fallback, rawResponse.rawModelOutput);
            }

            if (!ValidateAndCorrectDealPrice(ref reply, context))
            {
                UnityEngine.Debug.LogWarning($"[ResponseGuard] Blocked hallucinated price outside deal directive in reply: '{reply}'. Using fallback.");
                return BuildFallback(fallback, rawResponse.rawModelOutput);
            }

            int maxSentences = context?.npc != null && context.npc.maxResponseSentences > 0
                ? context.npc.maxResponseSentences
                : 3;
            reply = EnforceSentenceLimit(reply, maxSentences);

            if (string.IsNullOrWhiteSpace(reply))
            {
                return BuildFallback(fallback, rawResponse.rawModelOutput);
            }

            string[] filteredClaims = FilterCitedClaimIds(rawResponse.citedClaimIds, context);

            return new ActorResponse
            {
                npcReply = reply,
                citedClaimIds = filteredClaims,
                usedFallback = false,
                rawModelOutput = rawResponse.rawModelOutput
            };
        }

        private static bool ValidateAndCorrectDealPrice(ref string reply, ActorContext context)
        {
            if (string.IsNullOrWhiteSpace(reply)) return true;

            ActorDealDirective directive = context?.validatedDealDirective;
            MatchCollection matches = CurrencyAmountRegex.Matches(reply);

            if (directive == null)
            {
                // No deal directive this turn: block LLM from hallucinating arbitrary prices.
                return matches.Count == 0;
            }

            int expectedPrice = directive.counterOfferPrice.HasValue && directive.counterOfferPrice.Value > 0
                ? directive.counterOfferPrice.Value
                : directive.proposedPrice;

            if (expectedPrice <= 0 || matches.Count == 0)
            {
                return true;
            }

            // If reply already mentions the exact expected price anywhere, keep it intact (e.g. "$50 is too low, I need $100").
            for (int i = 0; i < matches.Count; i++)
            {
                string rawNum = matches[i].Groups["num"].Success ? matches[i].Groups["num"].Value : matches[i].Groups["num2"].Value;
                if (int.TryParse(rawNum, out int parsed) && parsed == expectedPrice)
                {
                    return true;
                }
            }

            // None of the mentioned prices matched expectedPrice: replace them deterministically while keeping unit formatting.
            string original = reply;
            reply = CurrencyAmountRegex.Replace(reply, m =>
            {
                if (m.Groups["num"].Success)
                {
                    return m.Groups["prefix"].Value + expectedPrice.ToString();
                }
                return expectedPrice.ToString() + m.Groups["suffix"].Value;
            });

            UnityEngine.Debug.LogWarning($"[ResponseGuard] Corrected mismatched deal price in NPC reply to ${expectedPrice}. Before: '{original}' -> After: '{reply}'");
            return true;
        }

        private static bool ContainsUndisclosedSecret(
            string reply,
            ActorContext context,
            CaseDataRepository repository,
            CaseState caseState,
            out string leakedFactId)
        {
            leakedFactId = string.Empty;
            if (repository?.AllFacts == null)
            {
                return false;
            }

            var allowedFactIds = new HashSet<string>(StringComparer.Ordinal);
            if (context?.allowedClaims != null)
            {
                for (int i = 0; i < context.allowedClaims.Count; i++)
                {
                    AllowedClaim claim = context.allowedClaims[i];
                    if (claim != null && !string.IsNullOrWhiteSpace(claim.factId) && claim.disclosureLevel != DisclosureLevel.None)
                    {
                        allowedFactIds.Add(claim.factId);
                    }
                }
            }

            foreach (CaseFactSO fact in repository.AllFacts)
            {
                if (fact == null || fact.structuredValue == null) continue;
                if (fact.structuredValue.valueType == StructuredValueType.None) continue;

                string exactValue = fact.structuredValue.exactValue;
                if (string.IsNullOrWhiteSpace(exactValue)) continue;

                bool alreadyDiscovered = caseState?.PlayerKnowledge != null &&
                                         caseState.PlayerKnowledge.GetDisclosureLevel(fact.Id) != DisclosureLevel.None;
                bool isAuthorizedThisTurn = allowedFactIds.Contains(fact.Id);

                if (!alreadyDiscovered && !isAuthorizedThisTurn)
                {
                    if (reply.IndexOf(exactValue.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        leakedFactId = fact.Id;
                        return true;
                    }
                }
            }

            return false;
        }

        private static string[] FilterCitedClaimIds(string[] citedClaimIds, ActorContext context)
        {
            if (citedClaimIds == null || citedClaimIds.Length == 0 || context?.allowedClaims == null)
            {
                return Array.Empty<string>();
            }

            var validIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < context.allowedClaims.Count; i++)
            {
                AllowedClaim claim = context.allowedClaims[i];
                if (claim == null) continue;
                if (!string.IsNullOrWhiteSpace(claim.claimId)) validIds.Add(claim.claimId);
                if (!string.IsNullOrWhiteSpace(claim.factId)) validIds.Add(claim.factId);
            }

            var filtered = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < citedClaimIds.Length; i++)
            {
                string id = citedClaimIds[i];
                if (!string.IsNullOrWhiteSpace(id) && validIds.Contains(id) && seen.Add(id))
                {
                    filtered.Add(id);
                }
            }

            return filtered.ToArray();
        }

        private static string EnforceSentenceLimit(string text, int maxSentences)
        {
            if (maxSentences <= 0 || string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            int sentenceCount = 0;
            var sb = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                char ch = text[i];
                sb.Append(ch);

                if (ch == '.' || ch == '!' || ch == '?' || ch == '…')
                {
                    // Consume any consecutive punctuation run (e.g. "...", "?!", "!!") as one unit.
                    int runStart = i;
                    while (i + 1 < text.Length &&
                           (text[i + 1] == '.' || text[i + 1] == '!' || text[i + 1] == '?' || text[i + 1] == '…'))
                    {
                        i++;
                        sb.Append(text[i]);
                    }

                    int runLength = i - runStart + 1;
                    bool isEllipsis = ch == '…' || (ch == '.' && runLength >= 2);
                    bool isDecimal = ch == '.' && runLength == 1 &&
                                     runStart > 0 && char.IsDigit(text[runStart - 1]) &&
                                     i + 1 < text.Length && char.IsDigit(text[i + 1]);
                    bool isAbbreviation = ch == '.' && runLength == 1 && IsCommonAbbreviation(text, runStart);
                    bool followedBySpaceOrEnd = i + 1 >= text.Length || char.IsWhiteSpace(text[i + 1]);

                    if (!isEllipsis && !isDecimal && !isAbbreviation && followedBySpaceOrEnd)
                    {
                        sentenceCount++;
                        if (sentenceCount >= maxSentences)
                        {
                            break;
                        }
                    }
                }

                i++;
            }

            return sb.ToString().Trim();
        }

        private static bool IsCommonAbbreviation(string text, int dotIndex)
        {
            if (dotIndex <= 0) return false;
            int start = dotIndex - 1;
            while (start > 0 && char.IsLetter(text[start - 1])) start--;
            string word = text.Substring(start, dotIndex - start);
            return string.Equals(word, "Mr", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(word, "Mrs", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(word, "Ms", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(word, "Dr", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(word, "St", StringComparison.OrdinalIgnoreCase);
        }

        private static ActorResponse BuildFallback(string fallback, string rawOutput)
        {
            return new ActorResponse
            {
                npcReply = fallback,
                citedClaimIds = Array.Empty<string>(),
                usedFallback = true,
                rawModelOutput = rawOutput
            };
        }
    }
}
