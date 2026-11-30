using System;
using System.Collections.Generic;
using System.Text;

namespace PoliceSimulation.Interrogation
{
    public interface IInterrogationRules
    {
        TurnPlan Evaluate(TurnSnapshot snapshot, ValidatedPlayerAction action, string turnId);
    }

    public class InterrogationDirector : IInterrogationRules
    {
        public TurnPlan Evaluate(TurnSnapshot snapshot, ValidatedPlayerAction action, string turnId)
        {
            var plan = new TurnPlan
            {
                decisionId = $"dec_{turnId}",
                outputPolicy = snapshot.npcProfile != null ? snapshot.npcProfile.defaultCasePolicy : OutputPolicy.Authored
            };

            var npc = snapshot.npcStateClone;
            var profile = snapshot.npcProfile;
            int currentTrust = npc.GetTrust(snapshot.session.playerPersistentId, profile != null ? profile.initialTrust : 40);

            // 1. Ambiguous / unknown -> Clarify, no psychological delta
            if (action.needsClarification || action.intent == PlayerIntent.unknown && action.commandType == TurnCommandType.Chat)
            {
                plan.strategy = DirectorStrategy.Clarify;
                plan.outputPolicy = OutputPolicy.Guided;
                plan.behaviorDescription = BuildBehaviorDescription(npc.fear, currentTrust, npc.anger, profile);
                plan.responsePlanSummary = "Yêu cầu người chơi nói rõ ý hơn; không cung cấp thông tin mới.";
                return plan;
            }

            // 2. Validate evidence presentation
            bool isFirstPres = false;
            bool isRelevantEv = false;
            string contradictedClaimId = null;
            EvidencePresentationEntry presEntry = null;

            if (action.commandType == TurnCommandType.PresentEvidence)
            {
                if (!EvidenceRules.TryEvaluatePresentation(
                    snapshot,
                    action.presentedEvidenceId,
                    turnId,
                    out isFirstPres,
                    out isRelevantEv,
                    out contradictedClaimId,
                    out presEntry,
                    out string evErr))
                {
                    plan.strategy = DirectorStrategy.Refuse;
                    plan.outputPolicy = OutputPolicy.Authored;
                    plan.behaviorDescription = BuildBehaviorDescription(npc.fear, currentTrust, npc.anger, profile);
                    plan.responsePlanSummary = $"Từ chối bằng chứng không hợp lệ: {evErr}";
                    return plan;
                }
            }

            // 3. Validate deal commands / offers
            DealInstance updatedDeal = null;
            bool isFirstValidOffer = false;
            DealData dealDef = null;

            if (action.commandType == TurnCommandType.ProposeDeal ||
                (action.commandType == TurnCommandType.Chat && action.intent == PlayerIntent.offer_deal && !string.IsNullOrEmpty(action.dealDefinitionId) && action.dealDefinitionId != "none"))
            {
                dealDef = NegotiationRules.FindDealDefinition(snapshot.caseData, action.dealDefinitionId);
                if (dealDef != null)
                {
                    var existing = NegotiationRules.FindActiveDeal(snapshot.caseStateClone, npc.npcPersistentId, dealDef.dealDefinitionId);
                    if (existing == null)
                    {
                        isFirstValidOffer = true;
                        bool canAccept = NegotiationRules.CanAcceptDeal(dealDef, snapshot, currentTrust, out _);
                        updatedDeal = new DealInstance
                        {
                            dealInstanceId = $"deal_{npc.npcPersistentId}_{dealDef.dealDefinitionId}_{snapshot.versions.sequenceNumber}",
                            dealDefinitionId = dealDef.dealDefinitionId,
                            npcPersistentId = npc.npcPersistentId,
                            proposerPlayerId = snapshot.session.playerPersistentId,
                            targetId = action.targetId,
                            status = canAccept ? DealStatus.Accepted : DealStatus.Rejected,
                            createdAtGameTime = snapshot.currentGameTime,
                            updatedAtGameTime = snapshot.currentGameTime
                        };
                        plan.allowDealAcceptance = canAccept;
                        plan.dealIdInvolved = dealDef.dealDefinitionId;
                    }
                    else
                    {
                        updatedDeal = existing;
                        plan.allowDealAcceptance = existing.status == DealStatus.Accepted;
                        plan.dealIdInvolved = dealDef.dealDefinitionId;
                    }
                }
            }
            else if (action.commandType == TurnCommandType.FulfillDeal)
            {
                string evtId = $"fulfill_{action.dealInstanceId}";
                if (NegotiationRules.TryFulfillDeal(
                    snapshot.caseStateClone,
                    snapshot.caseData,
                    action.dealInstanceId,
                    evtId,
                    snapshot.currentGameTime,
                    out updatedDeal,
                    out int fTrust,
                    out int fFear,
                    out int fAnger,
                    out _))
                {
                    plan.stateDelta.trustDelta += fTrust;
                    plan.stateDelta.fearDelta += fFear;
                    plan.stateDelta.angerDelta += fAnger;
                    plan.stateDelta.dealUpsert = updatedDeal;
                    plan.stateDelta.processedEventId = evtId;
                    plan.dealIdInvolved = updatedDeal.dealDefinitionId;
                }
            }

            // 4. Compute social psychology delta (if not FulfillDeal which already applied its delta)
            if (action.commandType != TurnCommandType.FulfillDeal)
            {
                var socialDelta = PsychologyRules.ComputeSocialDelta(
                    snapshot, action, isFirstPres, isRelevantEv, isFirstValidOffer);
                plan.stateDelta.fearDelta += socialDelta.fearDelta;
                plan.stateDelta.trustDelta += socialDelta.trustDelta;
                plan.stateDelta.angerDelta += socialDelta.angerDelta;
                plan.stateDelta.repeatActionKey = socialDelta.repeatActionKey;
                plan.stateDelta.incrementRepeatCount = socialDelta.incrementRepeatCount;
                plan.stateDelta.repeatMultiplierUsed = socialDelta.repeatMultiplierUsed;
            }

            if (presEntry != null)
            {
                plan.stateDelta.newEvidencePresentationId = presEntry.presentationEventId;
                plan.stateDelta.evidencePresentationEntry = presEntry;
            }
            if (!string.IsNullOrEmpty(contradictedClaimId))
            {
                plan.stateDelta.verifiedContradictionClaimId = contradictedClaimId;
            }
            if (updatedDeal != null && plan.stateDelta.dealUpsert == null)
            {
                plan.stateDelta.dealUpsert = updatedDeal;
            }

            int effectiveFear = Math.Clamp(npc.fear + plan.stateDelta.fearDelta, 0, 100);
            int effectiveTrust = Math.Clamp(currentTrust + plan.stateDelta.trustDelta, 0, 100);
            int effectiveAnger = Math.Clamp(npc.anger + plan.stateDelta.angerDelta, 0, 100);

            string activeTopic = !string.IsNullOrEmpty(action.topicId) && action.topicId != "none"
                ? action.topicId
                : npc.lastTopicId;
            plan.stateDelta.newTopicId = activeTopic;

            // 5. Compute EligibleClaimIds
            var eligibleClaims = new List<ClaimData>();
            if (snapshot.caseData != null && snapshot.caseData.claims != null)
            {
                foreach (var claim in snapshot.caseData.claims)
                {
                    if (profile != null && profile.knownClaimIds != null && !profile.knownClaimIds.Contains(claim.claimId))
                        continue;

                    if (ConditionEvaluator.IsClaimEligible(
                        claim,
                        snapshot,
                        effectiveFear,
                        effectiveTrust,
                        effectiveAnger,
                        action.commandType == TurnCommandType.PresentEvidence ? action.presentedEvidenceId : null,
                        contradictedClaimId,
                        updatedDeal,
                        out _))
                    {
                        eligibleClaims.Add(claim);
                        plan.eligibleClaimIds.Add(claim.claimId);
                    }
                }
            }

            // 6. Select strategy and at most 1 claim
            plan.behaviorDescription = BuildBehaviorDescription(effectiveFear, effectiveTrust, effectiveAnger, profile);

            // Check if player mentions evidence without presenting it
            if (action.commandType == TurnCommandType.Chat && action.intent == PlayerIntent.mention_evidence)
            {
                plan.strategy = DirectorStrategy.RequestProof;
                plan.outputPolicy = OutputPolicy.Guided;
                plan.responsePlanSummary = "Người chơi mới chỉ nhắc đến bằng chứng qua lời nói; yêu cầu trình vật chứng thực tế.";
                return plan;
            }

            // Deal negotiation turn
            if (updatedDeal != null && (action.commandType == TurnCommandType.ProposeDeal || action.intent == PlayerIntent.offer_deal))
            {
                plan.strategy = DirectorStrategy.Negotiate;
                plan.outputPolicy = OutputPolicy.Authored;
                plan.responsePlanSummary = plan.allowDealAcceptance
                    ? "NPC đồng ý điều kiện thỏa thuận nhưng yêu cầu thực hiện trước."
                    : "NPC từ chối thỏa thuận vì chưa đủ tin tưởng hoặc thiếu điều kiện.";
                return plan;
            }

            // Check if topic is known by NPC
            bool topicKnownByNpc = IsTopicKnownByNpc(snapshot, activeTopic);
            if (!string.IsNullOrEmpty(activeTopic) && activeTopic != "none" && !topicKnownByNpc &&
                (action.intent == PlayerIntent.ask_information || action.intent == PlayerIntent.accuse))
            {
                plan.strategy = DirectorStrategy.AdmitIgnorance;
                plan.isIgnorance = true;
                plan.outputPolicy = OutputPolicy.Guided;
                plan.responsePlanSummary = "NPC không biết về chủ đề này; thừa nhận không biết và không đoán.";
                return plan;
            }

            // Social intents without a specific case topic should not pull a random case claim
            bool isPureSocial = action.commandType == TurnCommandType.Chat &&
                (action.intent == PlayerIntent.small_talk || action.intent == PlayerIntent.empathy || action.intent == PlayerIntent.reassure) &&
                (string.IsNullOrEmpty(activeTopic) || activeTopic == "none");

            // Pick best eligible claim for active topic (preferring progression-critical undisclosed Truthful, then Hint, then Cover)
            ClaimData chosen = isPureSocial ? null : PickClaimForTurn(eligibleClaims, npc, activeTopic, contradictedClaimId);
            if (chosen != null)
            {
                plan.selectedClaimId = chosen.claimId;
                plan.selectedClaim = chosen;
                plan.outputPolicy = OutputPolicy.Authored;

                if (chosen.retractsClaimIds != null && chosen.retractsClaimIds.Count > 0)
                {
                    plan.strategy = DirectorStrategy.RetractAndReveal;
                    foreach (var t in npc.testimonies)
                    {
                        if (chosen.retractsClaimIds.Contains(t.claimId))
                            plan.retractsTestimonyIds.Add(t.testimonyId);
                    }
                    plan.responsePlanSummary = $"Rút lại lời khai cũ và tiết lộ claim {chosen.claimId}.";
                }
                else if (chosen.assertionKind == AssertionKind.DeliberateLie)
                {
                    plan.strategy = DirectorStrategy.DenyWithAuthoredClaim;
                    plan.responsePlanSummary = $"Dùng lời khai ngụy tạo {chosen.claimId}.";
                }
                else
                {
                    plan.strategy = DirectorStrategy.Answer;
                    plan.responsePlanSummary = $"Trả lời theo claim {chosen.claimId}.";
                }
                return plan;
            }

            // No claim selected -> social / evade / refuse
            if (effectiveAnger >= 80)
            {
                plan.strategy = DirectorStrategy.Refuse;
                plan.outputPolicy = OutputPolicy.Guided;
                plan.responsePlanSummary = "NPC đang rất tức giận, từ chối hợp tác thêm.";
            }
            else if (action.intent == PlayerIntent.empathy || action.intent == PlayerIntent.reassure || action.intent == PlayerIntent.small_talk)
            {
                plan.strategy = DirectorStrategy.Answer;
                plan.outputPolicy = OutputPolicy.Guided;
                plan.responsePlanSummary = "Phản hồi giao tiếp xã hội phù hợp tính cách và tâm lý hiện tại.";
            }
            else
            {
                plan.strategy = DirectorStrategy.Evade;
                plan.outputPolicy = OutputPolicy.Guided;
                plan.responsePlanSummary = "Né tránh hoặc giữ im lặng về chủ đề chưa đủ điều kiện tiết lộ.";
            }

            return plan;
        }

        private static bool IsTopicKnownByNpc(TurnSnapshot snapshot, string topicId)
        {
            if (string.IsNullOrEmpty(topicId) || topicId == "none") return true;
            if (snapshot.caseData == null || snapshot.npcProfile == null) return false;

            foreach (var fact in snapshot.caseData.facts)
            {
                if (fact.topicIds != null && fact.topicIds.Contains(topicId))
                {
                    if (snapshot.npcProfile.knownFactIds != null && snapshot.npcProfile.knownFactIds.Contains(fact.factId))
                        return true;
                }
            }
            return false;
        }

        private static ClaimData PickClaimForTurn(
            List<ClaimData> eligible,
            NpcRuntimeState npc,
            string topicId,
            string contradictedClaimId)
        {
            ClaimData best = null;
            int bestScore = int.MinValue;

            foreach (var c in eligible)
            {
                bool topicMatch = string.IsNullOrEmpty(topicId) || topicId == "none" || c.topicId == topicId;
                if (!topicMatch && string.IsNullOrEmpty(contradictedClaimId))
                    continue;

                bool alreadyDisclosed = npc.disclosedClaimIds.Contains(c.claimId);
                int score = 0;

                if (!alreadyDisclosed) score += 100;
                if (c.assertionKind == AssertionKind.Truthful && c.disclosureLevel == DisclosureLevel.Full) score += 50;
                else if (c.assertionKind == AssertionKind.Truthful && c.disclosureLevel == DisclosureLevel.Hint) score += 30;
                else if (c.assertionKind == AssertionKind.DeliberateLie) score += 10;

                if (c.isProgressionCritical && !alreadyDisclosed) score += 20;
                if (topicMatch) score += 15;

                // If contradicting an already-disclosed lie, don't re-pick the lie itself
                if (!string.IsNullOrEmpty(contradictedClaimId) && c.claimId == contradictedClaimId)
                    continue;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            return best;
        }

        private static string BuildBehaviorDescription(int fear, int trust, int anger, NpcProfileData profile)
        {
            var sb = new StringBuilder();
            if (fear >= 65) sb.Append("rất lo lắng, căng thẳng; ");
            else if (fear >= 35) sb.Append("hơi bất an nhưng cố giữ bình tĩnh; ");
            else sb.Append("tương đối bình tĩnh; ");

            if (trust >= 65) sb.Append("khá tin tưởng người đối diện; ");
            else if (trust >= 40) sb.Append("còn dè dặt, chưa hoàn toàn tin; ");
            else sb.Append("rất nghi ngờ, không tin lời hứa; ");

            if (anger >= 65) sb.Append("bực bội, phòng thủ gay gắt.");
            else if (anger >= 35) sb.Append("hơi khó chịu.");
            else sb.Append("giữ thái độ chừng mực.");

            if (profile != null && !string.IsNullOrEmpty(profile.speechStyleDescription))
            {
                sb.Append(" Phong cách: ").Append(profile.speechStyleDescription);
            }
            return sb.ToString().Trim();
        }
    }
}
