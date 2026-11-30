using System;
using System.Collections.Generic;
using System.Text;

namespace PoliceSimulation.Interrogation
{
    public class AnalyzerContext
    {
        public string playerInput;
        public string lastTopicId;
        public List<string> candidateTopicIds = new List<string>();
        public List<string> topicDescriptions = new List<string>();
        public List<string> candidateDealIds = new List<string>();
        public List<string> dealDescriptions = new List<string>();
        public List<string> candidateEvidenceIds = new List<string>();
        public List<string> evidenceDescriptions = new List<string>();
        public List<string> candidateTargetIds = new List<string> { "none", "family" };
        public List<string> recentTurns = new List<string>();
    }

    public class ActorContext
    {
        public string npcDisplayName;
        public string pronounSelf;
        public string pronounOther;
        public string publicRole;
        public string behaviorDescription;
        public string responsePlanSummary;
        public DirectorStrategy strategy;
        public OutputPolicy outputPolicy;
        public string playerInput;
        public List<string> approvedContextLines = new List<string>();
        public List<string> recentTurns = new List<string>();
        public List<ClaimVariantData> candidateVariants = new List<ClaimVariantData>();
        public List<NpcEmotion> allowedEmotions = new List<NpcEmotion>();
        public List<NpcAnimation> allowedAnimations = new List<NpcAnimation>();
    }

    public static class ContextBuilder
    {
        /// <summary>
        /// Conservative Vietnamese token estimator (~2.5 chars per token + overhead).
        /// </summary>
        public static int EstimateTokens(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return (int)Math.Ceiling(text.Length / 2.2) + 8;
        }

        public static AnalyzerContext BuildAnalyzerContext(TurnSnapshot snapshot, string normalizedInput)
        {
            var ctx = new AnalyzerContext
            {
                playerInput = normalizedInput,
                lastTopicId = string.IsNullOrEmpty(snapshot.npcStateClone.lastTopicId) ? "none" : snapshot.npcStateClone.lastTopicId
            };

            string lower = (normalizedInput ?? string.Empty).ToLowerInvariant();

            ctx.candidateTopicIds.Add("none");
            if (snapshot.caseData?.topics != null)
            {
                foreach (var t in snapshot.caseData.topics)
                {
                    if (!t.isPublic) continue;
                    ctx.candidateTopicIds.Add(t.topicId);
                    ctx.topicDescriptions.Add($"{t.topicId}: {t.displayName} ({t.publicDescription})");
                }
            }

            ctx.candidateDealIds.Add("none");
            if (snapshot.caseData?.deals != null)
            {
                foreach (var d in snapshot.caseData.deals)
                {
                    ctx.candidateDealIds.Add(d.dealDefinitionId);
                    ctx.dealDescriptions.Add($"{d.dealDefinitionId}: {d.displayName}");
                }
            }

            if (snapshot.caseData?.evidences != null)
            {
                foreach (var e in snapshot.caseData.evidences)
                {
                    // Only include public evidence descriptions; never include secret contradictsClaimIds
                    ctx.candidateEvidenceIds.Add(e.evidenceId);
                    ctx.evidenceDescriptions.Add($"{e.evidenceId}: {e.displayName}");
                }
            }

            // Recent transcript (public chat history only, capped)
            var tuning = snapshot.tuning ?? new TuningData();
            int budget = Math.Max(256, tuning.loadedContextLength - tuning.reservedOutputTokens - tuning.safetyMarginTokens - 800);
            int used = EstimateTokens(normalizedInput);

            var history = snapshot.npcStateClone.recentTranscript;
            int maxTurns = Math.Min(6, tuning.maxRecentTranscriptTurns);
            var selected = new List<string>();
            for (int i = history.Count - 1; i >= 0 && selected.Count < maxTurns; i--)
            {
                var h = history[i];
                string line = $"[{h.speakerRole}]: {h.text}";
                int tok = EstimateTokens(line);
                if (used + tok > budget) break;
                used += tok;
                selected.Add(line);
            }
            selected.Reverse();
            ctx.recentTurns = selected;

            return ctx;
        }

        public static ActorContext BuildActorContext(TurnSnapshot snapshot, TurnPlan plan, string normalizedInput)
        {
            var profile = snapshot.npcProfile;
            var ctx = new ActorContext
            {
                npcDisplayName = profile != null ? profile.displayName : "NPC",
                pronounSelf = profile != null ? profile.pronounSelf : "tôi",
                pronounOther = profile != null ? profile.pronounOther : "anh",
                publicRole = profile != null ? profile.publicRoleDescription : string.Empty,
                behaviorDescription = plan.behaviorDescription,
                responsePlanSummary = plan.responsePlanSummary,
                strategy = plan.strategy,
                outputPolicy = plan.outputPolicy,
                playerInput = normalizedInput,
                allowedEmotions = new List<NpcEmotion>(plan.allowedEmotions),
                allowedAnimations = new List<NpcAnimation>(plan.allowedAnimations)
            };

            // Only include ALREADY disclosed claims or the selected claim for this turn (never undisclosed secrets or raw facts)
            if (snapshot.caseData?.claims != null)
            {
                foreach (var c in snapshot.caseData.claims)
                {
                    if (snapshot.npcStateClone.disclosedClaimIds.Contains(c.claimId))
                    {
                        ctx.approvedContextLines.Add($"[Đã nói trước đó]: {c.canonicalText}");
                    }
                }
            }

            // Active deals (public status only)
            foreach (var d in snapshot.caseStateClone.dealInstances)
            {
                if (d.npcPersistentId == snapshot.npcStateClone.npcPersistentId)
                {
                    ctx.approvedContextLines.Add($"[Thỏa thuận {d.dealDefinitionId}]: trạng thái {d.status}");
                }
            }

            if (plan.selectedClaim != null && plan.selectedClaim.authoredVariants != null)
            {
                ctx.candidateVariants.AddRange(plan.selectedClaim.authoredVariants);
            }

            // Recent transcript within budget
            var tuning = snapshot.tuning ?? new TuningData();
            int budget = Math.Max(256, tuning.loadedContextLength - tuning.reservedOutputTokens - tuning.safetyMarginTokens - 1000);
            int used = EstimateTokens(normalizedInput) + EstimateTokens(plan.behaviorDescription) + EstimateTokens(plan.responsePlanSummary);

            var history = snapshot.npcStateClone.recentTranscript;
            var selected = new List<string>();
            for (int i = history.Count - 1; i >= 0 && selected.Count < tuning.maxRecentTranscriptTurns; i--)
            {
                var h = history[i];
                string tag = h.source == InfoSource.PlayerSaid ? "PlayerSaid" : "NpcSaid";
                string line = $"[{tag}] {h.speakerRole}: {h.text}";
                int tok = EstimateTokens(line);
                if (used + tok > budget) break;
                used += tok;
                selected.Add(line);
            }
            selected.Reverse();
            ctx.recentTurns = selected;

            return ctx;
        }
    }
}
