using System;

namespace PoliceSimulation.Interrogation
{
    public static class PsychologyRules
    {
        public static string BuildRepeatKey(
            string caseInstanceId,
            string npcPersistentId,
            string playerPersistentId,
            PlayerIntent intent,
            string topicId,
            string targetId)
        {
            string t = string.IsNullOrEmpty(topicId) ? "none" : topicId;
            string tg = string.IsNullOrEmpty(targetId) ? "none" : targetId;
            return $"{caseInstanceId}|{npcPersistentId}|{playerPersistentId}|{intent}|{t}|{tg}";
        }

        public static StateDelta ComputeSocialDelta(
            TurnSnapshot snapshot,
            ValidatedPlayerAction action,
            bool isFirstEvidencePresentation,
            bool isEvidenceRelevant,
            bool isFirstValidOffer)
        {
            var delta = new StateDelta();
            var tuning = snapshot.tuning ?? new TuningData();
            var profile = snapshot.npcProfile;
            var npc = snapshot.npcStateClone;

            if (action.needsClarification)
                return delta;

            int baseFear = 0;
            int baseTrust = 0;
            int baseAnger = 0;
            bool isSocialRepeatable = false;
            bool isThreat = false;

            if (action.commandType == TurnCommandType.PresentEvidence)
            {
                if (isFirstEvidencePresentation && isEvidenceRelevant)
                {
                    baseFear = tuning.presentRelevantEvidenceFear;
                    baseTrust = tuning.presentRelevantEvidenceTrust;
                    baseAnger = tuning.presentRelevantEvidenceAnger;
                }
            }
            else if (action.commandType == TurnCommandType.ProposeDeal || action.intent == PlayerIntent.offer_deal)
            {
                if (isFirstValidOffer)
                {
                    baseFear = tuning.validOfferFear;
                    baseTrust = tuning.validOfferTrust;
                    baseAnger = tuning.validOfferAnger;
                }
            }
            else
            {
                switch (action.intent)
                {
                    case PlayerIntent.empathy:
                        baseFear = tuning.empathyFear;
                        baseTrust = tuning.empathyTrust;
                        baseAnger = tuning.empathyAnger;
                        isSocialRepeatable = true;
                        break;
                    case PlayerIntent.reassure:
                        baseFear = tuning.reassureFear;
                        baseTrust = tuning.reassureTrust;
                        baseAnger = tuning.reassureAnger;
                        isSocialRepeatable = true;
                        break;
                    case PlayerIntent.threaten:
                        baseFear = tuning.threatenFear;
                        baseTrust = tuning.threatenTrust;
                        baseAnger = tuning.threatenAnger;
                        isSocialRepeatable = true;
                        isThreat = true;
                        break;
                    case PlayerIntent.accuse:
                        baseFear = tuning.accuseNoProofFear;
                        baseTrust = tuning.accuseNoProofTrust;
                        baseAnger = tuning.accuseNoProofAnger;
                        isSocialRepeatable = true;
                        break;
                    default:
                        return delta;
                }
            }

            // Trait modifiers
            if (profile != null && profile.traits != null)
            {
                if (profile.traits.Contains(NpcTrait.Defiant))
                {
                    if (isThreat)
                    {
                        baseFear = Math.Max(0, baseFear / 2);
                        baseAnger += 4;
                    }
                }
                if (profile.traits.Contains(NpcTrait.Distrustful))
                {
                    if (baseTrust > 0)
                        baseTrust = Math.Max(1, baseTrust / 2);
                }
            }

            // Toughness pressure modifier ONLY on positive Fear deltas from pressure
            if (baseFear > 0)
            {
                float mult = Math.Max(0.1f, 1f - tuning.toughnessPressureFactor * npc.toughness);
                baseFear = (int)Math.Round(baseFear * mult);
            }

            // Repeat dampening
            if (isSocialRepeatable)
            {
                string key = BuildRepeatKey(
                    snapshot.session.caseInstanceId,
                    snapshot.session.npcPersistentId,
                    snapshot.session.playerPersistentId,
                    action.intent,
                    action.topicId,
                    action.targetId);

                delta.repeatActionKey = key;
                delta.incrementRepeatCount = true;

                int count = npc.actionRepeatCounts.TryGetValue(key, out int c) ? c : 0;
                float[] mults = tuning.socialRepeatMultipliers != null && tuning.socialRepeatMultipliers.Length > 0
                    ? tuning.socialRepeatMultipliers
                    : new float[] { 1.0f, 0.25f, 0.0f };

                float repeatMult = count < mults.Length ? mults[count] : mults[mults.Length - 1];
                delta.repeatMultiplierUsed = repeatMult;

                if (isThreat)
                {
                    // Repeated threat does not farm infinite Fear; still can raise Anger up to cap
                    if (count > 0)
                    {
                        baseFear = 0;
                        baseAnger = Math.Min(baseAnger, tuning.repeatedThreatMaxAngerPerTurn);
                        baseTrust = (int)Math.Round(baseTrust * repeatMult);
                    }
                }
                else
                {
                    // Dampen beneficial deltas (Trust up, Fear down, Anger down)
                    if (baseTrust > 0) baseTrust = (int)Math.Round(baseTrust * repeatMult);
                    if (baseFear < 0) baseFear = (int)Math.Round(baseFear * repeatMult);
                    if (baseAnger < 0) baseAnger = (int)Math.Round(baseAnger * repeatMult);
                }
            }

            delta.fearDelta = baseFear;
            delta.trustDelta = baseTrust;
            delta.angerDelta = baseAnger;
            return delta;
        }
    }
}
