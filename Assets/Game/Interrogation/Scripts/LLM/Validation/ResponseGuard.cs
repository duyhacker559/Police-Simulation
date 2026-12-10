using System;
using System.Collections.Generic;
using System.Text;

namespace PoliceInterrogation
{
    /// <summary>
    /// Deterministic pure-C# guard on Call 2 output.
    /// Filters citedClaimIds to authorized claims, blocks leaks of undisclosed structured secrets
    /// (passwords, codes, identities), trims to maxResponseSentences, and falls back safely.
    /// </summary>
    public sealed class ResponseGuard
    {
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
                return BuildFallback(fallback, rawResponse?.rawModelOutput);
            }

            string reply = rawResponse.npcReply.Trim();

            if (ContainsUndisclosedSecret(reply, context, repository, caseState))
            {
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

        private static bool ContainsUndisclosedSecret(
            string reply,
            ActorContext context,
            CaseDataRepository repository,
            CaseState caseState)
        {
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
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                sb.Append(ch);

                if (ch == '.' || ch == '!' || ch == '?' || ch == '…')
                {
                    sentenceCount++;
                    if (sentenceCount >= maxSentences)
                    {
                        break;
                    }
                }
            }

            return sb.ToString().Trim();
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
