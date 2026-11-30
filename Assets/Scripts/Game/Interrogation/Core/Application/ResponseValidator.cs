using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PoliceSimulation.Interrogation
{
    public static class ResponseValidator
    {
        private static readonly Regex InternalIdRegex = new Regex(@"\b(F\d{3}|C\d{3}_[A-Z]+|E\d{3}|D_[A-Z_]+|V\d{3}_[A-Z0-9]+)\b", RegexOptions.Compiled);

        public static ValidatedPlayerAction ValidateIntentAnalysis(
            IntentAnalysisResult raw,
            AnalyzerContext candidateCtx,
            TurnRequest request)
        {
            var action = new ValidatedPlayerAction
            {
                commandType = request.commandType
            };

            if (request.commandType != TurnCommandType.Chat)
            {
                action.intent = request.commandType switch
                {
                    TurnCommandType.PresentEvidence => PlayerIntent.mention_evidence,
                    TurnCommandType.ProposeDeal => PlayerIntent.offer_deal,
                    TurnCommandType.AcceptDeal => PlayerIntent.accept_deal,
                    TurnCommandType.RejectDeal => PlayerIntent.reject_deal,
                    _ => PlayerIntent.unknown
                };
                if (request.commandType == TurnCommandType.PresentEvidence)
                    action.presentedEvidenceId = request.commandTargetId;
                else if (request.commandType == TurnCommandType.ProposeDeal)
                    action.dealDefinitionId = request.commandTargetId;
                else if (request.commandType == TurnCommandType.FulfillDeal ||
                         request.commandType == TurnCommandType.AcceptDeal ||
                         request.commandType == TurnCommandType.RejectDeal ||
                         request.commandType == TurnCommandType.CancelDeal)
                    action.dealInstanceId = request.commandTargetId;

                return action;
            }

            if (raw == null)
            {
                action.intent = PlayerIntent.unknown;
                action.needsClarification = true;
                action.validationNote = "Null IntentAnalysisResult.";
                return action;
            }

            action.intent = raw.primaryIntent;
            action.needsClarification = raw.needsClarification;

            // Topic allowlist check
            if (!string.IsNullOrEmpty(raw.topicId) &&
                candidateCtx.candidateTopicIds.Contains(raw.topicId))
            {
                action.topicId = raw.topicId;
            }
            else
            {
                action.topicId = "none";
                if (!string.IsNullOrEmpty(raw.topicId) && raw.topicId != "none")
                    action.validationNote += $"Rejected out-of-allowlist topicId '{raw.topicId}'. ";
            }

            // Target allowlist check
            action.targetId = !string.IsNullOrEmpty(raw.targetId) && candidateCtx.candidateTargetIds.Contains(raw.targetId)
                ? raw.targetId
                : "none";

            // Deal ID only meaningful for deal intents
            bool isDealIntent = raw.primaryIntent == PlayerIntent.offer_deal ||
                                raw.primaryIntent == PlayerIntent.accept_deal ||
                                raw.primaryIntent == PlayerIntent.reject_deal;
            if (isDealIntent && !string.IsNullOrEmpty(raw.proposedDealId) && candidateCtx.candidateDealIds.Contains(raw.proposedDealId))
            {
                action.dealDefinitionId = raw.proposedDealId;
            }
            else
            {
                action.dealDefinitionId = "none";
            }

            // Mentioned evidence IDs (strictly allowlist, never grants ownership)
            if (raw.mentionedEvidenceIds != null)
            {
                foreach (var evId in raw.mentionedEvidenceIds)
                {
                    if (candidateCtx.candidateEvidenceIds.Contains(evId) && !action.mentionedEvidenceIds.Contains(evId))
                        action.mentionedEvidenceIds.Add(evId);
                }
            }

            return action;
        }

        public static bool TryValidateGuidedOutput(
            string dialogue,
            NpcEmotion emotion,
            NpcAnimation animation,
            ActorContext ctx,
            out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(dialogue))
            {
                error = "Guided dialogue is empty.";
                return false;
            }

            if (dialogue.Length > 600)
            {
                error = "Guided dialogue exceeds 600 characters.";
                return false;
            }

            if (InternalIdRegex.IsMatch(dialogue))
            {
                error = "Guided dialogue leaked internal ID.";
                return false;
            }

            if (ctx.allowedEmotions != null && ctx.allowedEmotions.Count > 0 && !ctx.allowedEmotions.Contains(emotion))
            {
                error = $"Emotion '{emotion}' not in allowed list.";
                return false;
            }

            if (ctx.allowedAnimations != null && ctx.allowedAnimations.Count > 0 && !ctx.allowedAnimations.Contains(animation))
            {
                error = $"Animation '{animation}' not in allowed list.";
                return false;
            }

            return true;
        }

        public static bool TryValidateAuthoredSelection(
            string variantId,
            TurnPlan plan,
            out ClaimVariantData selectedVariant,
            out string error)
        {
            selectedVariant = null;
            error = null;

            if (plan.selectedClaim == null || plan.selectedClaim.authoredVariants == null || plan.selectedClaim.authoredVariants.Count == 0)
            {
                error = "No authored variants available in plan.";
                return false;
            }

            selectedVariant = plan.selectedClaim.authoredVariants.Find(v => v.variantId == variantId);
            if (selectedVariant == null)
            {
                error = $"VariantId '{variantId}' is not in plan allowlist.";
                return false;
            }

            return true;
        }
    }
}
