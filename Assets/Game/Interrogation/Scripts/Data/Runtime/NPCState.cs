using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// Ordinary C# runtime state for one NPC within an active playthrough.
    /// Fear and Trust are the only dynamic numerical psychological attributes.
    /// </summary>
    [Serializable]
    public class NPCState
    {
        public string NPCId;
        public float Fear;
        public float Trust;
        public int InteractionCount;
        public string CurrentBehaviorState;
        public DialogueStrategy PreviousDialogueStrategy;

        public HashSet<string> PresentedEvidenceIds = new HashSet<string>();
        public Dictionary<string, DisclosureLevel> DisclosedFactLevels = new Dictionary<string, DisclosureLevel>();
        public HashSet<string> ActiveDealIds = new HashSet<string>();
        public Dictionary<InterrogationIntent, int> ActionRepetitionCounters = new Dictionary<InterrogationIntent, int>();

        public NPCState()
        {
        }

        public NPCState(NPCProfileSO profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            NPCId = profile.Id;
            Fear = profile.initialPsychology != null
                ? Mathf.Clamp(profile.initialPsychology.fear, 0f, 100f)
                : 0f;
            Trust = profile.initialPsychology != null
                ? Mathf.Clamp(profile.initialPsychology.trust, 0f, 100f)
                : 0f;
            PreviousDialogueStrategy = profile.behaviorSettings != null
                ? profile.behaviorSettings.defaultStrategy
                : DialogueStrategy.Evade;
            CurrentBehaviorState = PreviousDialogueStrategy.ToString();
        }

        public void SetFear(float value)
        {
            Fear = Mathf.Clamp(value, 0f, 100f);
        }

        public void SetTrust(float value)
        {
            Trust = Mathf.Clamp(value, 0f, 100f);
        }

        public void AdjustFear(float delta)
        {
            Fear = Mathf.Clamp(Fear + delta, 0f, 100f);
        }

        public void AdjustTrust(float delta)
        {
            Trust = Mathf.Clamp(Trust + delta, 0f, 100f);
        }

        public void RecordPresentedEvidence(string evidenceId)
        {
            if (!string.IsNullOrWhiteSpace(evidenceId))
            {
                PresentedEvidenceIds.Add(evidenceId);
            }
        }

        public bool HasPresentedEvidence(string evidenceId)
        {
            return !string.IsNullOrWhiteSpace(evidenceId) && PresentedEvidenceIds.Contains(evidenceId);
        }

        public void RecordDisclosedFact(string factId, DisclosureLevel level)
        {
            if (string.IsNullOrWhiteSpace(factId)) return;
            if (!DisclosedFactLevels.TryGetValue(factId, out DisclosureLevel existing) || level > existing)
            {
                DisclosedFactLevels[factId] = level;
            }
        }

        public DisclosureLevel GetDisclosedLevel(string factId)
        {
            if (string.IsNullOrWhiteSpace(factId)) return DisclosureLevel.None;
            return DisclosedFactLevels.TryGetValue(factId, out DisclosureLevel level)
                ? level
                : DisclosureLevel.None;
        }

        public int IncrementActionCount(InterrogationIntent intent)
        {
            int next = ActionRepetitionCounters.TryGetValue(intent, out int current) ? current + 1 : 1;
            ActionRepetitionCounters[intent] = next;
            return next;
        }
    }
}
