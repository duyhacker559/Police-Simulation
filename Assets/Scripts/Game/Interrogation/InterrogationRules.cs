using System;
using UnityEngine;

namespace GameInterrogation
{
    public static class InterrogationRules
    {
        public const string EvidenceCameraLog = "E001";
        public const string EvidenceTruckPhoto = "E002";

        public static bool IsKnownTopic(string topicId)
        {
            switch (topicId)
            {
                case "camera":
                case "truck":
                case "family":
                case "background":
                case "other":
                case "none":
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsEvidenceValidForNpc(NpcInterrogationProfile profile, string evidenceId)
        {
            if (profile == null || string.IsNullOrEmpty(evidenceId)) return false;
            string key = (profile.npcKey ?? "").Trim().ToLowerInvariant();
            if (evidenceId == EvidenceCameraLog) return key == "minh";
            if (evidenceId == EvidenceTruckPhoto) return key == "hung";
            return false;
        }

        public static void Evaluate(
            NpcInterrogationProfile profile,
            InterrogationState currentState,
            AnalyzerResult analyzer,
            string presentedEvidenceId,
            out InterrogationState nextState,
            out ReplyPlan plan)
        {
            nextState = currentState != null ? currentState.Clone() : InterrogationState.CreateInitial(profile);
            plan = new ReplyPlan();

            bool hasEvidenceCommand = !string.IsNullOrEmpty(presentedEvidenceId);
            if (hasEvidenceCommand)
            {
                plan.presentedEvidenceId = presentedEvidenceId;
                if (nextState.presentedEvidenceIds.Add(presentedEvidenceId))
                    nextState.fear = Mathf.Clamp(nextState.fear + 5, 0, 100);
            }

            InterrogationIntent intent = analyzer != null ? analyzer.ParsedIntent : InterrogationIntent.unknown;
            string topicId = analyzer != null && IsKnownTopic(analyzer.topicId) ? analyzer.topicId : "none";
            bool needsClarification = analyzer == null || analyzer.needsClarification;

            // Khi người chơi bấm Trình bằng chứng, nếu Analyzer trả về none/other thì ánh xạ về chủ đề của vật chứng đó.
            if (hasEvidenceCommand && (topicId == "none" || topicId == "other"))
            {
                if (presentedEvidenceId == EvidenceCameraLog) topicId = "camera";
                else if (presentedEvidenceId == EvidenceTruckPhoto) topicId = "truck";
            }

            if (intent == InterrogationIntent.unknown)
            {
                plan.reaction = InterrogationReaction.Unknown;
                plan.allowedContext = "Không hiểu rõ câu hỏi của người chơi; hỏi lại ngắn gọn, không tiết lộ thông tin mới.";
                plan.fallbackText = "Anh nói rõ hơn được không?";
                return;
            }

            if (needsClarification)
            {
                plan.reaction = InterrogationReaction.Clarify;
                plan.allowedContext = hasEvidenceCommand
                    ? "Người chơi vừa đưa vật chứng nhưng câu hỏi chưa rõ; yêu cầu làm rõ họ muốn hỏi điều gì."
                    : "Câu hỏi của người chơi còn mơ hồ hoặc có ý mâu thuẫn; đề nghị làm rõ.";
                plan.fallbackText = "Anh muốn hỏi cụ thể điều gì?";
                return;
            }

            if (topicId != "none" && topicId != "other")
                nextState.lastTopicId = topicId;

            bool isCautious = profile.personality == NpcPersonality.Cautious;

            switch (intent)
            {
                case InterrogationIntent.empathy:
                    if (nextState.rewardedSocialActions.Add(InterrogationIntent.empathy))
                        nextState.trust = Mathf.Clamp(nextState.trust + (isCautious ? 10 : 5), 0, 100);
                    break;

                case InterrogationIntent.threaten:
                    if (nextState.rewardedSocialActions.Add(InterrogationIntent.threaten))
                        nextState.fear = Mathf.Clamp(nextState.fear + (isCautious ? 10 : 5), 0, 100);
                    nextState.trust = Mathf.Clamp(nextState.trust - (isCautious ? 5 : 10), 0, 100);
                    break;

                case InterrogationIntent.address_weakness:
                    if (profile.weakness != null && profile.weakness.hasWeakness)
                    {
                        if (nextState.weaknessSatisfied)
                        {
                            plan.reaction = InterrogationReaction.Answer;
                            plan.allowedContext = "Điểm yếu đã được giải quyết trước đó; ghi nhận ngắn gọn.";
                            plan.fallbackText = "Tôi đã nghe anh nói về chuyện đó rồi.";
                            return;
                        }

                        if (nextState.trust < profile.weakness.minTrustToSatisfy)
                        {
                            plan.reaction = InterrogationReaction.Refuse;
                            plan.allowedContext = "Chưa đủ tin tưởng để chấp nhận lời cam kết về điểm yếu của bản thân; từ chối dè chừng.";
                            plan.fallbackText = "Tôi chưa thể tin lời anh lúc này.";
                            return;
                        }

                        nextState.weaknessSatisfied = true;
                        nextState.trust = Mathf.Clamp(nextState.trust + profile.weakness.trustDelta, 0, 100);
                        nextState.fear = Mathf.Clamp(nextState.fear + profile.weakness.fearDelta, 0, 100);
                        plan.weaknessNewlySatisfied = true;
                        plan.reaction = InterrogationReaction.Answer;
                        plan.allowedContext = "Người chơi vừa đưa ra cam kết chạm đúng điểm yếu của NPC; NPC nhẹ nhõm và chấp nhận hợp tác hơn, nhưng chưa tự khai thêm bí mật nếu chưa được hỏi.";
                        plan.fallbackText = "Nếu anh thật sự đảm bảo điều đó, tôi sẽ hợp tác với anh.";
                        return;
                    }
                    break;
            }

            if (topicId == "other")
            {
                plan.reaction = InterrogationReaction.Evade;
                plan.allowedContext = "Chủ đề nằm ngoài thông tin NPC biết (ví dụ điểm giao hàng cuối); trả lời thẳng là không biết.";
                plan.fallbackText = "Tôi không biết gì về chuyện đó.";
                return;
            }

            InterrogationStatement selected = SelectBestStatement(profile, nextState, topicId);
            if (selected != null)
            {
                bool firstTimeDisclosed = nextState.disclosedStatementIds.Add(selected.id);
                if (!string.IsNullOrEmpty(selected.replacesStatementId))
                    nextState.supersededStatementIds.Add(selected.replacesStatementId);

                plan.reaction = InterrogationReaction.Answer;
                plan.selectedStatementId = selected.id;
                plan.requiredStatementText = selected.text;
                plan.fallbackText = selected.text;
                plan.allowedContext = firstTimeDisclosed
                    ? $"Tiết lộ lời khai chuẩn về chủ đề '{topicId}'. Bắt buộc giữ nguyên câu REQUIRED_STATEMENT."
                    : $"Nhắc lại lời khai đã nói về chủ đề '{topicId}'. Bắt buộc giữ nguyên câu REQUIRED_STATEMENT.";
                return;
            }

            if (intent == InterrogationIntent.empathy)
            {
                plan.reaction = InterrogationReaction.Answer;
                plan.allowedContext = "Đáp lại thái độ đồng cảm/trấn an một cách chừng mực; không tiết lộ bí mật mới.";
                plan.fallbackText = isCautious ? "Cảm ơn anh... tôi cũng chỉ muốn mọi chuyện yên ổn." : "Anh không cần nói kiểu đó đâu.";
                return;
            }

            if (intent == InterrogationIntent.threaten)
            {
                plan.reaction = InterrogationReaction.Refuse;
                plan.allowedContext = isCautious
                    ? "Phản ứng lo lắng, né tránh trước lời đe dọa; không khai thêm."
                    : "Phản ứng cứng rắn, bất hợp tác trước lời đe dọa; không khai thêm.";
                plan.fallbackText = isCautious ? "Đừng ép tôi... tôi không biết gì thêm đâu." : "Anh dọa tôi cũng vô ích thôi.";
                return;
            }

            if (intent == InterrogationIntent.mention_evidence && !hasEvidenceCommand)
            {
                plan.reaction = InterrogationReaction.Evade;
                plan.allowedContext = "Người chơi chỉ nhắc tới bằng chứng bằng lời, chưa trình vật chứng thật; yêu cầu đưa bằng chứng ra hoặc né tránh.";
                plan.fallbackText = "Anh nói vậy thì tôi biết thế nào được, bằng chứng đâu?";
                return;
            }

            plan.reaction = InterrogationReaction.Evade;
            plan.allowedContext = $"Chưa đủ điều kiện tiết lộ thêm hoặc không có lời khai mới cho chủ đề '{topicId}'; né tránh tự nhiên.";
            plan.fallbackText = "Tôi không có gì để nói về chuyện đó.";
        }

        private static InterrogationStatement SelectBestStatement(
            NpcInterrogationProfile profile,
            InterrogationState state,
            string topicId)
        {
            if (profile == null || profile.statements == null || string.IsNullOrEmpty(topicId) || topicId == "none")
                return null;

            InterrogationStatement best = null;
            int bestPriority = -1;

            for (int i = 0; i < profile.statements.Count; i++)
            {
                var st = profile.statements[i];
                if (st == null || st.topicId != topicId) continue;
                if (!IsStatementUnlocked(st, state)) continue;
                if (st.kind == StatementKind.Cover && IsCoverRefutedOrSuperseded(st, profile, state)) continue;

                int priority = GetKindPriority(st.kind);
                if (priority > bestPriority)
                {
                    bestPriority = priority;
                    best = st;
                }
            }

            return best;
        }

        private static int GetKindPriority(StatementKind kind)
        {
            switch (kind)
            {
                case StatementKind.Truth: return 4;
                case StatementKind.Hint: return 3;
                case StatementKind.Cover: return 2;
                case StatementKind.Public: return 1;
                default: return 0;
            }
        }

        private static bool IsCoverRefutedOrSuperseded(
            InterrogationStatement cover,
            NpcInterrogationProfile profile,
            InterrogationState state)
        {
            if (state.supersededStatementIds.Contains(cover.id)) return true;

            // E001 bác bỏ câu che giấu về camera
            if (cover.topicId == "camera" && state.presentedEvidenceIds.Contains(EvidenceCameraLog))
                return true;

            // Nếu đã có lời khai khác thay thế cover này được mở/nói
            for (int i = 0; i < profile.statements.Count; i++)
            {
                var other = profile.statements[i];
                if (other != null && other.replacesStatementId == cover.id && state.disclosedStatementIds.Contains(other.id))
                    return true;
            }

            return false;
        }

        public static bool IsStatementUnlocked(InterrogationStatement st, InterrogationState state)
        {
            switch (st.unlockRule)
            {
                case StatementUnlockRule.Always:
                    return true;
                case StatementUnlockRule.CameraEvidencePresented:
                    return state.presentedEvidenceIds.Contains(EvidenceCameraLog);
                case StatementUnlockRule.CameraEvidenceAndWeakness:
                    return state.presentedEvidenceIds.Contains(EvidenceCameraLog)
                           && state.weaknessSatisfied
                           && state.trust >= 60;
                case StatementUnlockRule.TruckEvidencePresented:
                    return state.presentedEvidenceIds.Contains(EvidenceTruckPhoto);
                default:
                    return false;
            }
        }
    }
}
