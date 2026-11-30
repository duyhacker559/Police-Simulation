namespace PoliceSimulation.Interrogation
{
    public static class FallbackLibrary
    {
        public static (string dialogue, NpcEmotion emotion, NpcAnimation animation) GetFallback(TurnPlan plan, NpcProfileData profile)
        {
            string self = profile != null && !string.IsNullOrEmpty(profile.pronounSelf) ? profile.pronounSelf : "tôi";
            string other = profile != null && !string.IsNullOrEmpty(profile.pronounOther) ? profile.pronounOther : "anh";

            if (plan == null)
                return ($"{Capitalize(self)} chưa nghe rõ, {other} nói lại được không?", NpcEmotion.guarded, NpcAnimation.none);

            if (plan.selectedClaim != null && plan.selectedClaim.authoredVariants != null && plan.selectedClaim.authoredVariants.Count > 0)
            {
                var v = plan.selectedClaim.authoredVariants[0];
                return (v.text, v.emotion, v.animation);
            }

            switch (plan.strategy)
            {
                case DirectorStrategy.Clarify:
                    return ($"{Capitalize(other)} nói rõ hơn xem nào, {self} chưa hiểu ý {other}.", NpcEmotion.guarded, NpcAnimation.none);

                case DirectorStrategy.RequestProof:
                    return ($"{Capitalize(other)} nói vậy thì ai tin? Có bằng chứng thì đưa ra đây.", NpcEmotion.guarded, NpcAnimation.look_away);

                case DirectorStrategy.Negotiate:
                    if (plan.allowDealAcceptance)
                        return ($"Được, {self} tạm tin {other}. Nhưng {other} phải làm đúng lời hứa trước đã.", NpcEmotion.nervous, NpcAnimation.nod);
                    return ($"{Capitalize(self)} chưa thể tin lời {other} lúc này được.", NpcEmotion.guarded, NpcAnimation.look_away);

                case DirectorStrategy.AdmitIgnorance:
                    return ($"Chuyện đó {self} thật sự không biết, {other} hỏi người khác xem.", NpcEmotion.guarded, NpcAnimation.none);

                case DirectorStrategy.Refuse:
                    return ($"{Capitalize(self)} không có gì để nói với {other} nữa đâu.", NpcEmotion.angry, NpcAnimation.look_away);

                case DirectorStrategy.Evade:
                    return ($"{Capitalize(self)} không rõ chuyện đó lắm...", NpcEmotion.nervous, NpcAnimation.look_away);

                default:
                    return ($"{Capitalize(self)} đang nghe đây, {other} muốn hỏi gì?", NpcEmotion.calm, NpcAnimation.none);
            }
        }

        private static string Capitalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return char.ToUpper(s[0]) + s.Substring(1);
        }
    }
}
