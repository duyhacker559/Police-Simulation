using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    /// <summary>
    /// Authoritative runtime state for a case instance. Never mutates ScriptableObject assets.
    /// </summary>
    [Serializable]
    public class CaseState
    {
        public string CaseId;
        public string SaveGameId;

        public PlayerKnowledgeState PlayerKnowledge = new PlayerKnowledgeState();
        public Dictionary<string, EvidenceState> EvidenceStates = new Dictionary<string, EvidenceState>();
        public Dictionary<string, NPCState> NPCStates = new Dictionary<string, NPCState>();
        public Dictionary<string, DealState> DealStates = new Dictionary<string, DealState>();

        public HashSet<string> UnlockedNPCs = new HashSet<string>();
        public HashSet<string> UnlockedLocations = new HashSet<string>();
        public HashSet<string> VisitedLocations = new HashSet<string>();
        public HashSet<string> UnlockedInteractions = new HashSet<string>();
        public HashSet<string> CompletedInteractions = new HashSet<string>();
        public HashSet<string> CompletedObjectives = new HashSet<string>();
        public HashSet<string> ExecutedProgressionRules = new HashSet<string>();

        public int PlayerCurrency;
        public HashSet<string> PlayerAbilities = new HashSet<string>();
        public Dictionary<string, int> CustomResources = new Dictionary<string, int>();

        public static CaseState CreateFromCase(CaseDefinitionSO caseDefinition, string saveGameId = "default")
        {
            if (caseDefinition == null) throw new ArgumentNullException(nameof(caseDefinition));

            var state = new CaseState
            {
                CaseId = caseDefinition.Id,
                SaveGameId = saveGameId ?? "default",
                PlayerCurrency = caseDefinition.initialPlayerResources != null
                    ? caseDefinition.initialPlayerResources.initialCurrency
                    : 0
            };

            if (caseDefinition.initialPlayerResources?.initialAbilities != null)
            {
                foreach (string ability in caseDefinition.initialPlayerResources.initialAbilities)
                {
                    if (!string.IsNullOrWhiteSpace(ability))
                    {
                        state.PlayerAbilities.Add(ability);
                    }
                }
            }

            if (caseDefinition.npcs != null)
            {
                for (int i = 0; i < caseDefinition.npcs.Count; i++)
                {
                    NPCProfileSO npc = caseDefinition.npcs[i];
                    if (npc != null && !string.IsNullOrWhiteSpace(npc.Id) && !state.NPCStates.ContainsKey(npc.Id))
                    {
                        state.NPCStates[npc.Id] = new NPCState(npc);
                    }
                }
            }

            if (caseDefinition.deals != null)
            {
                for (int i = 0; i < caseDefinition.deals.Count; i++)
                {
                    DealSO deal = caseDefinition.deals[i];
                    if (deal != null && !string.IsNullOrWhiteSpace(deal.Id) && !state.DealStates.ContainsKey(deal.Id))
                    {
                        state.DealStates[deal.Id] = new DealState(deal);
                    }
                }
            }

            if (caseDefinition.evidence != null)
            {
                for (int i = 0; i < caseDefinition.evidence.Count; i++)
                {
                    EvidenceSO ev = caseDefinition.evidence[i];
                    if (ev != null && !string.IsNullOrWhiteSpace(ev.Id) && !state.EvidenceStates.ContainsKey(ev.Id))
                    {
                        state.EvidenceStates[ev.Id] = new EvidenceState(ev.Id);
                    }
                }
            }

            if (caseDefinition.initialNPCs != null)
            {
                for (int i = 0; i < caseDefinition.initialNPCs.Count; i++)
                {
                    NPCProfileSO npc = caseDefinition.initialNPCs[i];
                    if (npc != null && !string.IsNullOrWhiteSpace(npc.Id))
                    {
                        state.UnlockedNPCs.Add(npc.Id);
                    }
                }
            }

            if (caseDefinition.initialLocationIds != null)
            {
                for (int i = 0; i < caseDefinition.initialLocationIds.Count; i++)
                {
                    string locId = caseDefinition.initialLocationIds[i];
                    if (!string.IsNullOrWhiteSpace(locId))
                    {
                        state.UnlockedLocations.Add(locId.Trim());
                    }
                }
            }

            return state;
        }

        public NPCState GetOrCreateNPCState(NPCProfileSO profile)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.Id)) return null;
            if (!NPCStates.TryGetValue(profile.Id, out NPCState npcState))
            {
                npcState = new NPCState(profile);
                NPCStates[profile.Id] = npcState;
            }
            return npcState;
        }

        public EvidenceState GetOrCreateEvidenceState(string evidenceId)
        {
            if (string.IsNullOrWhiteSpace(evidenceId)) return null;
            if (!EvidenceStates.TryGetValue(evidenceId, out EvidenceState evState))
            {
                evState = new EvidenceState(evidenceId);
                EvidenceStates[evidenceId] = evState;
            }
            return evState;
        }

        public void CollectEvidence(string evidenceId, string initialStageId = null)
        {
            EvidenceState evState = GetOrCreateEvidenceState(evidenceId);
            evState?.MarkCollected(initialStageId);
        }

        public bool HasEvidence(string evidenceId)
        {
            return !string.IsNullOrWhiteSpace(evidenceId) &&
                   EvidenceStates.TryGetValue(evidenceId, out EvidenceState evState) &&
                   evState.IsCollected;
        }

        public void MarkEvidenceAnalyzed(string evidenceId, string stageId)
        {
            EvidenceState evState = GetOrCreateEvidenceState(evidenceId);
            evState?.MarkAnalyzed(stageId);
        }

        public bool IsEvidenceAnalyzed(string evidenceId, string stageId = null)
        {
            return !string.IsNullOrWhiteSpace(evidenceId) &&
                   EvidenceStates.TryGetValue(evidenceId, out EvidenceState evState) &&
                   evState.IsAnalyzed(stageId);
        }

        public bool PresentEvidenceToNPC(string evidenceId, string npcId)
        {
            if (!HasEvidence(evidenceId) || string.IsNullOrWhiteSpace(npcId))
            {
                return false;
            }

            GetOrCreateEvidenceState(evidenceId).MarkPresentedTo(npcId);
            if (NPCStates.TryGetValue(npcId, out NPCState npcState))
            {
                npcState.RecordPresentedEvidence(evidenceId);
            }
            return true;
        }

        public bool IsEvidencePresentedTo(string evidenceId, string npcId)
        {
            if (string.IsNullOrWhiteSpace(evidenceId) || string.IsNullOrWhiteSpace(npcId))
            {
                return false;
            }

            if (EvidenceStates.TryGetValue(evidenceId, out EvidenceState evState) && evState.WasPresentedTo(npcId))
            {
                return true;
            }

            return NPCStates.TryGetValue(npcId, out NPCState npcState) && npcState.HasPresentedEvidence(evidenceId);
        }

        public void MarkInteractionCompleted(string interactionId)
        {
            if (!string.IsNullOrWhiteSpace(interactionId))
            {
                CompletedInteractions.Add(interactionId.Trim());
            }
        }

        public bool TryProcessDealPayment(string dealId, int price)
        {
            if (string.IsNullOrWhiteSpace(dealId) || price < 0) return false;
            if (!DealStates.TryGetValue(dealId, out DealState dealState)) return false;
            if (dealState.IsPaymentProcessed) return false;
            if (PlayerCurrency < price) return false;

            if (!dealState.TryMarkPaymentProcessed()) return false;
            PlayerCurrency -= price;
            return true;
        }

        public bool TrySettleDealReward(string dealId, DealSO dealDefinition, bool allowUnfulfilled = false)
        {
            if (string.IsNullOrWhiteSpace(dealId) || dealDefinition == null) return false;
            if (!DealStates.TryGetValue(dealId, out DealState dealState)) return false;
            if (!dealState.TryMarkRewarded(allowUnfulfilled)) return false;

            if (dealDefinition.rewards != null)
            {
                for (int i = 0; i < dealDefinition.rewards.Count; i++)
                {
                    ApplyEffect(dealDefinition.rewards[i]);
                }
            }

            return true;
        }

        public void ApplyEffect(GameplayEffect effect)
        {
            if (effect == null) return;
            string targetId = effect.ResolveTargetId();

            switch (effect.effectType)
            {
                case GameplayEffectType.UnlockNPC:
                    if (!string.IsNullOrWhiteSpace(targetId)) UnlockedNPCs.Add(targetId);
                    break;
                case GameplayEffectType.UnlockLocation:
                    if (!string.IsNullOrWhiteSpace(targetId)) UnlockedLocations.Add(targetId);
                    break;
                case GameplayEffectType.UnlockInteraction:
                    if (!string.IsNullOrWhiteSpace(targetId)) UnlockedInteractions.Add(targetId);
                    break;
                case GameplayEffectType.GrantEvidenceAccess:
                    if (!string.IsNullOrWhiteSpace(targetId)) CollectEvidence(targetId);
                    break;
                case GameplayEffectType.CompleteObjective:
                    if (!string.IsNullOrWhiteSpace(targetId)) CompletedObjectives.Add(targetId);
                    break;
                case GameplayEffectType.ModifyCurrency:
                    PlayerCurrency = Math.Max(0, PlayerCurrency + effect.intAmount);
                    break;
                case GameplayEffectType.GrantAbility:
                    if (!string.IsNullOrWhiteSpace(targetId)) PlayerAbilities.Add(targetId);
                    break;
            }
        }
    }
}
