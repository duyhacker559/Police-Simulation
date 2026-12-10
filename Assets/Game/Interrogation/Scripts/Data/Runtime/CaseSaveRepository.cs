using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// JSON persistence for CaseState plus runtime MemoryRecord and TestimonyRecord lists per SaveGameId.
    /// Uses list-based DTOs so UnityEngine.JsonUtility serializes Dictionary/HashSet collections cleanly.
    /// </summary>
    public sealed class CaseSaveRepository
    {
        [Serializable]
        private class SavePayloadDto
        {
            public string caseId = string.Empty;
            public string saveGameId = "default";
            public int playerCurrency = 0;

            public List<FactLevelDto> discoveredFacts = new List<FactLevelDto>();
            public List<EvidenceSaveDto> evidenceStates = new List<EvidenceSaveDto>();
            public List<NPCSaveDto> npcStates = new List<NPCSaveDto>();
            public List<DealSaveDto> dealStates = new List<DealSaveDto>();

            public List<string> unlockedNPCs = new List<string>();
            public List<string> unlockedLocations = new List<string>();
            public List<string> visitedLocations = new List<string>();
            public List<string> unlockedInteractions = new List<string>();
            public List<string> completedInteractions = new List<string>();
            public List<string> completedObjectives = new List<string>();
            public List<string> executedProgressionRules = new List<string>();
            public List<string> playerAbilities = new List<string>();
            public List<KeyIntDto> customResources = new List<KeyIntDto>();

            public List<MemoryRecord> memories = new List<MemoryRecord>();
            public List<TestimonyRecord> testimonies = new List<TestimonyRecord>();
        }

        [Serializable]
        private class FactLevelDto
        {
            public string factId = string.Empty;
            public int level = 0;
        }

        [Serializable]
        private class EvidenceSaveDto
        {
            public string evidenceId = string.Empty;
            public bool isCollected = false;
            public string currentStageId = string.Empty;
            public List<string> completedAnalysisStages = new List<string>();
            public List<string> presentedToNpcIds = new List<string>();
        }

        [Serializable]
        private class NPCSaveDto
        {
            public string npcId = string.Empty;
            public float fear = 0f;
            public float trust = 0f;
            public int interactionCount = 0;
            public string currentBehaviorState = string.Empty;
            public int previousDialogueStrategy = 0;
            public List<string> presentedEvidenceIds = new List<string>();
            public List<FactLevelDto> disclosedFactLevels = new List<FactLevelDto>();
            public List<string> activeDealIds = new List<string>();
            public List<IntentCountDto> actionRepetitionCounters = new List<IntentCountDto>();
        }

        [Serializable]
        private class IntentCountDto
        {
            public int intent = 0;
            public int count = 0;
        }

        [Serializable]
        private class DealSaveDto
        {
            public string dealId = string.Empty;
            public string npcId = string.Empty;
            public int status = 0;
            public string agreedTerms = string.Empty;
            public int agreedPrice = 0;
            public bool isPaymentProcessed = false;
            public bool isFulfilled = false;
            public bool isRewarded = false;
        }

        [Serializable]
        private class KeyIntDto
        {
            public string key = string.Empty;
            public int value = 0;
        }

        private readonly string _saveRootDirectory;

        public CaseSaveRepository(string saveRootDirectory = null)
        {
            _saveRootDirectory = !string.IsNullOrWhiteSpace(saveRootDirectory)
                ? saveRootDirectory
                : Path.Combine(Application.persistentDataPath, "InterrogationSaves");
        }

        public string GetSaveFilePath(string saveGameId)
        {
            string safeId = SanitizeFileName(string.IsNullOrWhiteSpace(saveGameId) ? "default" : saveGameId);
            return Path.Combine(_saveRootDirectory, safeId + ".json");
        }

        public void Save(
            CaseState caseState,
            IReadOnlyList<MemoryRecord> memories = null,
            IReadOnlyList<TestimonyRecord> testimonies = null)
        {
            if (caseState == null) throw new ArgumentNullException(nameof(caseState));

            Directory.CreateDirectory(_saveRootDirectory);
            string json = SerializeToJson(caseState, memories, testimonies);
            File.WriteAllText(GetSaveFilePath(caseState.SaveGameId), json);
        }

        public bool TryLoad(
            string saveGameId,
            out CaseState caseState,
            out List<MemoryRecord> memories,
            out List<TestimonyRecord> testimonies)
        {
            caseState = null;
            memories = new List<MemoryRecord>();
            testimonies = new List<TestimonyRecord>();

            string path = GetSaveFilePath(saveGameId);
            if (!File.Exists(path))
            {
                return false;
            }

            string json = File.ReadAllText(path);
            return TryDeserializeFromJson(json, out caseState, out memories, out testimonies);
        }

        public bool Delete(string saveGameId)
        {
            string path = GetSaveFilePath(saveGameId);
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }

        public string SerializeToJson(
            CaseState caseState,
            IReadOnlyList<MemoryRecord> memories = null,
            IReadOnlyList<TestimonyRecord> testimonies = null)
        {
            if (caseState == null) throw new ArgumentNullException(nameof(caseState));

            var dto = new SavePayloadDto
            {
                caseId = caseState.CaseId ?? string.Empty,
                saveGameId = string.IsNullOrWhiteSpace(caseState.SaveGameId) ? "default" : caseState.SaveGameId,
                playerCurrency = caseState.PlayerCurrency,
                unlockedNPCs = new List<string>(caseState.UnlockedNPCs),
                unlockedLocations = new List<string>(caseState.UnlockedLocations),
                visitedLocations = new List<string>(caseState.VisitedLocations),
                unlockedInteractions = new List<string>(caseState.UnlockedInteractions),
                completedInteractions = new List<string>(caseState.CompletedInteractions),
                completedObjectives = new List<string>(caseState.CompletedObjectives),
                executedProgressionRules = new List<string>(caseState.ExecutedProgressionRules),
                playerAbilities = new List<string>(caseState.PlayerAbilities)
            };

            if (caseState.PlayerKnowledge?.DiscoveredFacts != null)
            {
                foreach (KeyValuePair<string, DisclosureLevel> kvp in caseState.PlayerKnowledge.DiscoveredFacts)
                {
                    dto.discoveredFacts.Add(new FactLevelDto { factId = kvp.Key, level = (int)kvp.Value });
                }
            }

            if (caseState.EvidenceStates != null)
            {
                foreach (KeyValuePair<string, EvidenceState> kvp in caseState.EvidenceStates)
                {
                    EvidenceState ev = kvp.Value;
                    if (ev == null) continue;
                    dto.evidenceStates.Add(new EvidenceSaveDto
                    {
                        evidenceId = ev.EvidenceId,
                        isCollected = ev.IsCollected,
                        currentStageId = ev.CurrentStageId,
                        completedAnalysisStages = new List<string>(ev.CompletedAnalysisStages),
                        presentedToNpcIds = new List<string>(ev.PresentedToNpcIds)
                    });
                }
            }

            if (caseState.NPCStates != null)
            {
                foreach (KeyValuePair<string, NPCState> kvp in caseState.NPCStates)
                {
                    NPCState npc = kvp.Value;
                    if (npc == null) continue;
                    var npcDto = new NPCSaveDto
                    {
                        npcId = npc.NPCId,
                        fear = npc.Fear,
                        trust = npc.Trust,
                        interactionCount = npc.InteractionCount,
                        currentBehaviorState = npc.CurrentBehaviorState,
                        previousDialogueStrategy = (int)npc.PreviousDialogueStrategy,
                        presentedEvidenceIds = new List<string>(npc.PresentedEvidenceIds),
                        activeDealIds = new List<string>(npc.ActiveDealIds)
                    };

                    foreach (KeyValuePair<string, DisclosureLevel> f in npc.DisclosedFactLevels)
                    {
                        npcDto.disclosedFactLevels.Add(new FactLevelDto { factId = f.Key, level = (int)f.Value });
                    }

                    foreach (KeyValuePair<InterrogationIntent, int> c in npc.ActionRepetitionCounters)
                    {
                        npcDto.actionRepetitionCounters.Add(new IntentCountDto { intent = (int)c.Key, count = c.Value });
                    }

                    dto.npcStates.Add(npcDto);
                }
            }

            if (caseState.DealStates != null)
            {
                foreach (KeyValuePair<string, DealState> kvp in caseState.DealStates)
                {
                    DealState ds = kvp.Value;
                    if (ds == null) continue;
                    dto.dealStates.Add(new DealSaveDto
                    {
                        dealId = ds.DealId,
                        npcId = ds.NPCId,
                        status = (int)ds.Status,
                        agreedTerms = ds.AgreedTerms,
                        agreedPrice = ds.AgreedPrice,
                        isPaymentProcessed = ds.IsPaymentProcessed,
                        isFulfilled = ds.IsFulfilled,
                        isRewarded = ds.IsRewarded
                    });
                }
            }

            if (caseState.CustomResources != null)
            {
                foreach (KeyValuePair<string, int> kvp in caseState.CustomResources)
                {
                    dto.customResources.Add(new KeyIntDto { key = kvp.Key, value = kvp.Value });
                }
            }

            if (memories != null)
            {
                for (int i = 0; i < memories.Count; i++)
                {
                    MemoryRecord mem = memories[i];
                    if (mem == null) continue;
                    if (string.IsNullOrWhiteSpace(mem.SaveGameId) ||
                        string.Equals(mem.SaveGameId, dto.saveGameId, StringComparison.Ordinal))
                    {
                        dto.memories.Add(mem);
                    }
                }
            }

            if (testimonies != null)
            {
                for (int i = 0; i < testimonies.Count; i++)
                {
                    if (testimonies[i] != null)
                    {
                        dto.testimonies.Add(testimonies[i]);
                    }
                }
            }

            return JsonUtility.ToJson(dto, true);
        }

        public bool TryDeserializeFromJson(
            string json,
            out CaseState caseState,
            out List<MemoryRecord> memories,
            out List<TestimonyRecord> testimonies)
        {
            caseState = null;
            memories = new List<MemoryRecord>();
            testimonies = new List<TestimonyRecord>();

            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            SavePayloadDto dto = JsonUtility.FromJson<SavePayloadDto>(json);
            if (dto == null || string.IsNullOrWhiteSpace(dto.caseId))
            {
                return false;
            }

            caseState = new CaseState
            {
                CaseId = dto.caseId,
                SaveGameId = dto.saveGameId,
                PlayerCurrency = dto.playerCurrency,
                UnlockedNPCs = new HashSet<string>(dto.unlockedNPCs ?? new List<string>()),
                UnlockedLocations = new HashSet<string>(dto.unlockedLocations ?? new List<string>()),
                VisitedLocations = new HashSet<string>(dto.visitedLocations ?? new List<string>()),
                UnlockedInteractions = new HashSet<string>(dto.unlockedInteractions ?? new List<string>()),
                CompletedInteractions = new HashSet<string>(dto.completedInteractions ?? new List<string>()),
                CompletedObjectives = new HashSet<string>(dto.completedObjectives ?? new List<string>()),
                ExecutedProgressionRules = new HashSet<string>(dto.executedProgressionRules ?? new List<string>()),
                PlayerAbilities = new HashSet<string>(dto.playerAbilities ?? new List<string>())
            };

            if (dto.discoveredFacts != null)
            {
                for (int i = 0; i < dto.discoveredFacts.Count; i++)
                {
                    FactLevelDto f = dto.discoveredFacts[i];
                    if (f != null && !string.IsNullOrWhiteSpace(f.factId))
                    {
                        caseState.PlayerKnowledge.DiscoverFact(f.factId, (DisclosureLevel)f.level);
                    }
                }
            }

            if (dto.evidenceStates != null)
            {
                for (int i = 0; i < dto.evidenceStates.Count; i++)
                {
                    EvidenceSaveDto ev = dto.evidenceStates[i];
                    if (ev == null || string.IsNullOrWhiteSpace(ev.evidenceId)) continue;
                    caseState.EvidenceStates[ev.evidenceId] = new EvidenceState(ev.evidenceId)
                    {
                        IsCollected = ev.isCollected,
                        CurrentStageId = ev.currentStageId,
                        CompletedAnalysisStages = new HashSet<string>(ev.completedAnalysisStages ?? new List<string>()),
                        PresentedToNpcIds = new HashSet<string>(ev.presentedToNpcIds ?? new List<string>())
                    };
                }
            }

            if (dto.npcStates != null)
            {
                for (int i = 0; i < dto.npcStates.Count; i++)
                {
                    NPCSaveDto n = dto.npcStates[i];
                    if (n == null || string.IsNullOrWhiteSpace(n.npcId)) continue;
                    var npcState = new NPCState
                    {
                        NPCId = n.npcId,
                        Fear = Mathf.Clamp(n.fear, 0f, 100f),
                        Trust = Mathf.Clamp(n.trust, 0f, 100f),
                        InteractionCount = n.interactionCount,
                        CurrentBehaviorState = n.currentBehaviorState,
                        PreviousDialogueStrategy = (DialogueStrategy)n.previousDialogueStrategy,
                        PresentedEvidenceIds = new HashSet<string>(n.presentedEvidenceIds ?? new List<string>()),
                        ActiveDealIds = new HashSet<string>(n.activeDealIds ?? new List<string>())
                    };

                    if (n.disclosedFactLevels != null)
                    {
                        for (int j = 0; j < n.disclosedFactLevels.Count; j++)
                        {
                            FactLevelDto fl = n.disclosedFactLevels[j];
                            if (fl != null && !string.IsNullOrWhiteSpace(fl.factId))
                            {
                                npcState.RecordDisclosedFact(fl.factId, (DisclosureLevel)fl.level);
                            }
                        }
                    }

                    if (n.actionRepetitionCounters != null)
                    {
                        for (int j = 0; j < n.actionRepetitionCounters.Count; j++)
                        {
                            IntentCountDto ic = n.actionRepetitionCounters[j];
                            if (ic != null)
                            {
                                npcState.ActionRepetitionCounters[(InterrogationIntent)ic.intent] = ic.count;
                            }
                        }
                    }

                    caseState.NPCStates[n.npcId] = npcState;
                }
            }

            if (dto.dealStates != null)
            {
                for (int i = 0; i < dto.dealStates.Count; i++)
                {
                    DealSaveDto d = dto.dealStates[i];
                    if (d == null || string.IsNullOrWhiteSpace(d.dealId)) continue;
                    caseState.DealStates[d.dealId] = new DealState
                    {
                        DealId = d.dealId,
                        NPCId = d.npcId,
                        Status = (DealStatus)d.status,
                        AgreedTerms = d.agreedTerms,
                        AgreedPrice = d.agreedPrice,
                        IsPaymentProcessed = d.isPaymentProcessed,
                        IsFulfilled = d.isFulfilled,
                        IsRewarded = d.isRewarded
                    };
                }
            }

            if (dto.customResources != null)
            {
                for (int i = 0; i < dto.customResources.Count; i++)
                {
                    KeyIntDto r = dto.customResources[i];
                    if (r != null && !string.IsNullOrWhiteSpace(r.key))
                    {
                        caseState.CustomResources[r.key] = r.value;
                    }
                }
            }

            if (dto.memories != null)
            {
                memories.AddRange(dto.memories);
            }

            if (dto.testimonies != null)
            {
                testimonies.AddRange(dto.testimonies);
            }

            return true;
        }

        private static string SanitizeFileName(string value)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string cleaned = value.Trim();
            for (int i = 0; i < invalid.Length; i++)
            {
                cleaned = cleaned.Replace(invalid[i], '_');
            }
            return string.IsNullOrWhiteSpace(cleaned) ? "default" : cleaned;
        }
    }
}
