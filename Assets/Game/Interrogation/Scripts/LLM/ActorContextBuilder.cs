using System;
using System.Collections.Generic;

namespace Game.Interrogation
{
    /// <summary>
    /// Assembles a strictly filtered ActorContext from authorized claims, cover stories,
    /// runtime Fear/Trust, and persona metadata within the configured token budget.
    /// Never leaks raw searchText, unverified beliefs, vulnerabilities, or condition trees.
    /// </summary>
    public sealed class ActorContextBuilder
    {
        private const int ApproxCharsPerToken = 4;
        private readonly int _contextTokenBudget;

        public ActorContextBuilder(int contextTokenBudget = 1500)
        {
            _contextTokenBudget = Math.Max(128, contextTokenBudget);
        }

        public ActorContext Build(
            NPCProfileSO profile,
            NPCState npcState,
            AuthorizedContext authorizedContext,
            DirectorDecision decision,
            InterrogationSessionState sessionState,
            string playerMessage)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            float fear = npcState != null ? npcState.Fear : profile.initialPsychology.fear;
            float trust = npcState != null ? npcState.Trust : profile.initialPsychology.trust;

            DialogueStrategy strategy = decision != null
                ? decision.selectedStrategy
                : (profile.behaviorSettings != null ? profile.behaviorSettings.defaultStrategy : DialogueStrategy.Evade);

            string emotion = decision != null && !string.IsNullOrWhiteSpace(decision.derivedEmotion)
                ? decision.derivedEmotion
                : DeriveEmotion(profile, fear, trust);

            var context = new ActorContext
            {
                npc = new ActorPersonaInfo
                {
                    npcId = profile.Id,
                    name = profile.DisplayName,
                    occupation = profile.occupation ?? string.Empty,
                    personalityDescription = profile.personalityDescription ?? string.Empty,
                    traits = profile.traits != null ? profile.traits.ToArray() : Array.Empty<NPCTrait>(),
                    motivation = profile.motivation ?? string.Empty,
                    speechStyle = profile.speechStyle ?? string.Empty,
                    selfPronoun = profile.selfPronoun ?? "I",
                    playerPronoun = profile.playerPronoun ?? "you",
                    maxResponseSentences = Math.Max(1, profile.maxResponseSentences)
                },
                psychology = new ActorPsychologyInfo
                {
                    fear = fear,
                    trust = trust
                },
                strategy = strategy,
                emotion = emotion,
                validatedDealDirective = decision?.dealDirective,
                playerMessage = playerMessage ?? string.Empty
            };

            int charBudget = _contextTokenBudget * ApproxCharsPerToken;
            int usedChars = EstimateBaseChars(context);

            // 1. Authorized claims (prioritize DirectorDecision overrides if supplied, else AuthorizedContext)
            List<AllowedClaim> sourceClaims = decision?.authorizedClaims != null && decision.authorizedClaims.Count > 0
                ? decision.authorizedClaims
                : authorizedContext?.allowedClaims;

            if (sourceClaims != null)
            {
                for (int i = 0; i < sourceClaims.Count; i++)
                {
                    AllowedClaim claim = sourceClaims[i];
                    if (claim == null || string.IsNullOrWhiteSpace(claim.content)) continue;

                    int len = claim.content.Length + 24;
                    if (usedChars + len > charBudget && context.allowedClaims.Count > 0) break;

                    context.allowedClaims.Add(claim);
                    usedChars += len;
                }
            }

            // 2. Authorized cover story
            if (decision != null && !string.IsNullOrWhiteSpace(decision.authorizedCoverStory))
            {
                context.authorizedCoverStory = decision.authorizedCoverStory.Trim();
                usedChars += context.authorizedCoverStory.Length;
            }
            else if (authorizedContext?.authorizedCoverStories != null && authorizedContext.authorizedCoverStories.Count > 0)
            {
                context.authorizedCoverStory = authorizedContext.authorizedCoverStories[0];
                usedChars += context.authorizedCoverStory.Length;
            }

            // 3. Authorized memories within remaining budget
            if (authorizedContext?.authorizedMemorySnippets != null)
            {
                for (int i = 0; i < authorizedContext.authorizedMemorySnippets.Count; i++)
                {
                    string mem = authorizedContext.authorizedMemorySnippets[i];
                    if (string.IsNullOrWhiteSpace(mem)) continue;
                    if (usedChars + mem.Length > charBudget) break;

                    context.relevantMemories.Add(mem);
                    usedChars += mem.Length;
                }
            }

            // 4. Recent turns (most recent first within remaining budget, keeping chronological order)
            if (sessionState?.RecentTurns != null && sessionState.RecentTurns.Count > 0)
            {
                var selectedTurns = new List<SessionTurnSummary>();
                for (int i = sessionState.RecentTurns.Count - 1; i >= 0; i--)
                {
                    SessionTurnSummary turn = sessionState.RecentTurns[i];
                    if (turn == null) continue;
                    int turnChars = (turn.PlayerMessage?.Length ?? 0) + (turn.NPCReply?.Length ?? 0) + 16;
                    if (usedChars + turnChars > charBudget) break;

                    selectedTurns.Add(turn);
                    usedChars += turnChars;
                }

                selectedTurns.Reverse();
                context.recentConversation.AddRange(selectedTurns);
            }

            return context;
        }

        public static string DeriveEmotion(NPCProfileSO profile, float fear, float trust)
        {
            if (fear >= 75f)
            {
                return profile.traits != null && profile.traits.Contains(NPCTrait.Aggressive)
                    ? "hostile_cornered"
                    : "panicked";
            }
            if (fear >= 45f)
            {
                return trust >= 50f ? "nervous_cooperative" : "nervous";
            }
            if (trust >= 65f)
            {
                return "cooperative";
            }
            if (profile.traits != null && profile.traits.Contains(NPCTrait.Arrogant) && trust < 30f)
            {
                return "dismissive";
            }
            return "guarded";
        }

        private static int EstimateBaseChars(ActorContext ctx)
        {
            int len = 128;
            len += ctx.npc.name?.Length ?? 0;
            len += ctx.npc.personalityDescription?.Length ?? 0;
            len += ctx.npc.motivation?.Length ?? 0;
            len += ctx.npc.speechStyle?.Length ?? 0;
            len += ctx.playerMessage?.Length ?? 0;
            return len;
        }
    }
}
