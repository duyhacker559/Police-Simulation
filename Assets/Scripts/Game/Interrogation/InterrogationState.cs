using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameInterrogation
{
    public enum InterrogationIntent
    {
        ask = 0,
        empathy = 1,
        threaten = 2,
        mention_evidence = 3,
        address_weakness = 4,
        unknown = 5
    }

    public enum InterrogationReaction
    {
        Answer = 0,
        Evade = 1,
        Clarify = 2,
        Refuse = 3,
        Unknown = 4
    }

    [Serializable]
    public struct DialogueTurn
    {
        public string playerText;
        public string npcText;
    }

    public sealed class ReplyPlan
    {
        public InterrogationReaction reaction;
        public string allowedContext = "";
        public string requiredStatementText = "";
        public string selectedStatementId = "";
        public string fallbackText = "";
        public string presentedEvidenceId = "";
        public bool weaknessNewlySatisfied;
    }

    public sealed class InterrogationState
    {
        public const int MaxRecentTurns = 6;

        public int trust;
        public int fear;
        public bool weaknessSatisfied;
        public string lastTopicId = "none";

        public readonly HashSet<string> presentedEvidenceIds = new HashSet<string>();
        public readonly HashSet<string> disclosedStatementIds = new HashSet<string>();
        public readonly HashSet<string> supersededStatementIds = new HashSet<string>();
        public readonly HashSet<InterrogationIntent> rewardedSocialActions = new HashSet<InterrogationIntent>();
        public readonly List<DialogueTurn> recentTurns = new List<DialogueTurn>();

        public static InterrogationState CreateInitial(NpcInterrogationProfile profile)
        {
            return new InterrogationState
            {
                trust = profile != null ? Mathf.Clamp(profile.initialTrust, 0, 100) : 0,
                fear = profile != null ? Mathf.Clamp(profile.initialFear, 0, 100) : 0,
                weaknessSatisfied = false,
                lastTopicId = "none"
            };
        }

        public InterrogationState Clone()
        {
            var copy = new InterrogationState
            {
                trust = trust,
                fear = fear,
                weaknessSatisfied = weaknessSatisfied,
                lastTopicId = lastTopicId
            };
            copy.presentedEvidenceIds.UnionWith(presentedEvidenceIds);
            copy.disclosedStatementIds.UnionWith(disclosedStatementIds);
            copy.supersededStatementIds.UnionWith(supersededStatementIds);
            copy.rewardedSocialActions.UnionWith(rewardedSocialActions);
            copy.recentTurns.AddRange(recentTurns);
            return copy;
        }

        public void AppendTurn(string playerText, string npcText)
        {
            recentTurns.Add(new DialogueTurn
            {
                playerText = playerText ?? "",
                npcText = npcText ?? ""
            });
            while (recentTurns.Count > MaxRecentTurns)
                recentTurns.RemoveAt(0);
        }
    }
}
