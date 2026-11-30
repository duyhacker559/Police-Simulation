using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace PoliceSimulation.Interrogation
{
    public class InMemoryConversationStateStore : IConversationStateStore
    {
        private const int MaxCommittedTurnCache = 200;
        private const int MaxRecentTranscript = 30;

        private readonly object _gate = new object();
        private readonly CaseData _caseData;
        private readonly TuningData _tuning;
        private CaseRuntimeState _caseState;
        private readonly Dictionary<string, int> _sessionGenerations = new Dictionary<string, int>();

        public CaseData CaseData => _caseData;
        public TuningData Tuning => _tuning;

        public InMemoryConversationStateStore(CaseData caseData, TuningData tuning = null, string caseInstanceId = "case_inst_01")
        {
            _caseData = caseData ?? throw new ArgumentNullException(nameof(caseData));
            _tuning = tuning ?? new TuningData();
            _caseState = new CaseRuntimeState
            {
                caseInstanceId = caseInstanceId,
                caseDefinitionId = caseData.caseDefinitionId,
                caseStateVersion = 1
            };
        }

        public int GetOrInitSessionGeneration(string npcPersistentId)
        {
            lock (_gate)
            {
                if (!_sessionGenerations.TryGetValue(npcPersistentId, out int gen))
                {
                    gen = 1;
                    _sessionGenerations[npcPersistentId] = gen;
                }
                return gen;
            }
        }

        public int BumpSessionGeneration(string npcPersistentId)
        {
            lock (_gate)
            {
                int gen = _sessionGenerations.TryGetValue(npcPersistentId, out int cur) ? cur + 1 : 2;
                _sessionGenerations[npcPersistentId] = gen;
                return gen;
            }
        }

        public void EnsureNpcState(string npcPersistentId, string npcDefinitionId)
        {
            lock (_gate)
            {
                EnsureNpcStateUnlocked(npcPersistentId, npcDefinitionId);
            }
        }

        private NpcRuntimeState EnsureNpcStateUnlocked(string npcPersistentId, string npcDefinitionId)
        {
            if (_caseState.npcs.TryGetValue(npcPersistentId, out var existing))
                return existing;

            var profile = _caseData.npcProfiles.Find(p => p.npcDefinitionId == npcDefinitionId);
            var state = new NpcRuntimeState
            {
                npcPersistentId = npcPersistentId,
                npcDefinitionId = npcDefinitionId,
                stateVersion = 1,
                toughness = profile != null ? profile.initialToughness : 50,
                fear = profile != null ? profile.initialFear : 20,
                anger = profile != null ? profile.initialAnger : 10
            };
            _caseState.npcs[npcPersistentId] = state;
            return state;
        }

        public bool TryCollectEvidence(string evidenceId, string playerId, string eventId, float gameTime)
        {
            lock (_gate)
            {
                if (string.IsNullOrEmpty(evidenceId)) return false;
                if (!string.IsNullOrEmpty(eventId) && _caseState.processedEventIds.Contains(eventId))
                    return false;
                if (_caseState.collectedEvidence.ContainsKey(evidenceId))
                    return false;

                _caseState.collectedEvidence[evidenceId] = new EvidenceLedgerEntry
                {
                    evidenceId = evidenceId,
                    collectedByPlayerId = playerId,
                    collectedEventId = eventId,
                    collectedAtGameTime = gameTime
                };
                if (!string.IsNullOrEmpty(eventId))
                    _caseState.processedEventIds.Add(eventId);

                _caseState.caseStateVersion++;
                return true;
            }
        }

        public bool HasEvidence(string evidenceId)
        {
            lock (_gate)
            {
                return !string.IsNullOrEmpty(evidenceId) && _caseState.collectedEvidence.ContainsKey(evidenceId);
            }
        }

        public void GrantCapability(string capability)
        {
            lock (_gate)
            {
                if (!string.IsNullOrEmpty(capability) && _caseState.playerCapabilities.Add(capability))
                    _caseState.caseStateVersion++;
            }
        }

        public bool TryFulfillDeal(string dealInstanceId, string eventId, float gameTime, out string error)
        {
            lock (_gate)
            {
                if (!NegotiationRules.TryFulfillDeal(
                    _caseState,
                    _caseData,
                    dealInstanceId,
                    eventId,
                    gameTime,
                    out var updatedDeal,
                    out int tDelta,
                    out int fDelta,
                    out int aDelta,
                    out error))
                {
                    return false;
                }

                if (_caseState.npcs.TryGetValue(updatedDeal.npcPersistentId, out var npc))
                {
                    var profile = _caseData.npcProfiles.Find(p => p.npcDefinitionId == npc.npcDefinitionId);
                    int defTrust = profile != null ? profile.initialTrust : 40;
                    int curTrust = npc.GetTrust(updatedDeal.proposerPlayerId, defTrust);
                    npc.SetTrust(updatedDeal.proposerPlayerId, curTrust + tDelta);
                    npc.fear = Math.Clamp(npc.fear + fDelta, 0, 100);
                    npc.anger = Math.Clamp(npc.anger + aDelta, 0, 100);
                    npc.stateVersion++;
                }

                _caseState.caseStateVersion++;
                return true;
            }
        }

        public bool TryGetCommittedTurn(string turnId, out TurnResult result)
        {
            lock (_gate)
            {
                return _caseState.committedTurnCache.TryGetValue(turnId, out result);
            }
        }

        public TurnSnapshot ReadSnapshot(SessionKey session, int sessionGeneration, float gameTime)
        {
            lock (_gate)
            {
                var npc = EnsureNpcStateUnlocked(session.npcPersistentId, ResolveDefinitionId(session.npcPersistentId));
                var profile = _caseData.npcProfiles.Find(p => p.npcDefinitionId == npc.npcDefinitionId);

                var caseClone = DeepClone(_caseState);
                var npcClone = caseClone.npcs[session.npcPersistentId];

                return new TurnSnapshot
                {
                    session = session,
                    versions = new ExpectedVersions
                    {
                        sessionGeneration = sessionGeneration,
                        npcStateVersion = npc.stateVersion,
                        caseStateVersion = _caseState.caseStateVersion
                    },
                    caseData = _caseData,
                    npcProfile = profile,
                    tuning = _tuning,
                    npcStateClone = npcClone,
                    caseStateClone = caseClone,
                    currentGameTime = gameTime
                };
            }
        }

        public CommitResult TryCommit(SessionKey session, ExpectedVersions expected, TurnRequest request, TurnPlan plan, TurnResult result)
        {
            lock (_gate)
            {
                if (_caseState.committedTurnCache.TryGetValue(request.turnId, out var cached))
                {
                    return new CommitResult
                    {
                        success = true,
                        wasDeduplicated = true,
                        committedResult = cached
                    };
                }

                int liveGen = _sessionGenerations.TryGetValue(session.npcPersistentId, out int g) ? g : 1;
                if (expected.sessionGeneration != liveGen)
                {
                    return new CommitResult
                    {
                        success = false,
                        versionConflict = true,
                        failureReason = $"Session generation mismatch: expected {expected.sessionGeneration}, live {liveGen}."
                    };
                }

                if (!_caseState.npcs.TryGetValue(session.npcPersistentId, out var npc))
                {
                    return new CommitResult
                    {
                        success = false,
                        versionConflict = true,
                        failureReason = $"NPC '{session.npcPersistentId}' state missing."
                    };
                }

                if (npc.stateVersion != expected.npcStateVersion || _caseState.caseStateVersion != expected.caseStateVersion)
                {
                    return new CommitResult
                    {
                        success = false,
                        versionConflict = true,
                        failureReason = $"Version conflict (npc {expected.npcStateVersion}/{npc.stateVersion}, case {expected.caseStateVersion}/{_caseState.caseStateVersion})."
                    };
                }

                var profile = _caseData.npcProfiles.Find(p => p.npcDefinitionId == npc.npcDefinitionId);
                int defaultTrust = profile != null ? profile.initialTrust : 40;

                // Apply validated delta
                var d = result.validatedStateDelta ?? plan.stateDelta ?? new StateDelta();
                npc.fear = Math.Clamp(npc.fear + d.fearDelta, 0, 100);
                npc.anger = Math.Clamp(npc.anger + d.angerDelta, 0, 100);
                int curTrust = npc.GetTrust(session.playerPersistentId, defaultTrust);
                npc.SetTrust(session.playerPersistentId, curTrust + d.trustDelta);

                if (!string.IsNullOrEmpty(d.repeatActionKey) && d.incrementRepeatCount)
                {
                    npc.actionRepeatCounts[d.repeatActionKey] =
                        npc.actionRepeatCounts.TryGetValue(d.repeatActionKey, out int c) ? c + 1 : 1;
                }

                if (!string.IsNullOrEmpty(d.newTopicId))
                    npc.lastTopicId = d.newTopicId;

                if (d.evidencePresentationEntry != null &&
                    !string.IsNullOrEmpty(d.newEvidencePresentationId) &&
                    !_caseState.processedEventIds.Contains(d.newEvidencePresentationId))
                {
                    _caseState.evidencePresentations.Add(d.evidencePresentationEntry);
                    _caseState.processedEventIds.Add(d.newEvidencePresentationId);
                    result.verifiedEvents.Add(d.newEvidencePresentationId);
                }

                if (!string.IsNullOrEmpty(d.verifiedContradictionClaimId))
                {
                    if (npc.verifiedContradictionClaimIds.Add(d.verifiedContradictionClaimId))
                        result.verifiedEvents.Add($"contradiction_{d.verifiedContradictionClaimId}");
                }

                if (d.dealUpsert != null)
                {
                    int idx = _caseState.dealInstances.FindIndex(x => x.dealInstanceId == d.dealUpsert.dealInstanceId);
                    if (idx >= 0) _caseState.dealInstances[idx] = d.dealUpsert;
                    else _caseState.dealInstances.Add(d.dealUpsert);
                    result.verifiedEvents.Add($"deal_{d.dealUpsert.dealDefinitionId}_{d.dealUpsert.status}");
                }

                if (!string.IsNullOrEmpty(d.processedEventId))
                    _caseState.processedEventIds.Add(d.processedEventId);

                // Testimony ledger (authored claims only)
                if (result.authoredTestimonyEntries != null)
                {
                    foreach (var t in result.authoredTestimonyEntries)
                    {
                        npc.testimonies.Add(t);
                        npc.disclosedClaimIds.Add(t.claimId);
                    }
                }

                // Transcript
                if (!string.IsNullOrEmpty(request.inputText))
                {
                    npc.recentTranscript.Add(new TranscriptEntry
                    {
                        turnId = request.turnId,
                        speakerRole = "player",
                        playerPersistentId = session.playerPersistentId,
                        source = InfoSource.PlayerSaid,
                        text = request.inputText,
                        topicId = d.newTopicId,
                        gameTime = request.gameTime
                    });
                }

                npc.recentTranscript.Add(new TranscriptEntry
                {
                    turnId = request.turnId,
                    speakerRole = "npc",
                    playerPersistentId = session.playerPersistentId,
                    source = result.outputPolicy == OutputPolicy.Authored ? InfoSource.Authored : InfoSource.NpcSaid,
                    text = result.finalDialogue,
                    topicId = d.newTopicId,
                    gameTime = request.gameTime
                });

                while (npc.recentTranscript.Count > MaxRecentTranscript)
                    npc.recentTranscript.RemoveAt(0);

                // Cache committed result
                _caseState.committedTurnCache[request.turnId] = result;
                _caseState.committedTurnOrder.Add(request.turnId);
                while (_caseState.committedTurnOrder.Count > MaxCommittedTurnCache)
                {
                    string oldest = _caseState.committedTurnOrder[0];
                    _caseState.committedTurnOrder.RemoveAt(0);
                    _caseState.committedTurnCache.Remove(oldest);
                }

                npc.stateVersion++;
                _caseState.caseStateVersion++;

                return new CommitResult
                {
                    success = true,
                    committedResult = result
                };
            }
        }

        public InterrogationSaveRoot ExportSave()
        {
            lock (_gate)
            {
                return new InterrogationSaveRoot
                {
                    schemaVersion = 1,
                    contentVersion = _caseData.contentVersion,
                    savedAtUtc = DateTime.UtcNow.ToString("O"),
                    caseState = DeepClone(_caseState)
                };
            }
        }

        public void ImportSave(InterrogationSaveRoot save)
        {
            if (save == null || save.caseState == null)
                throw new ArgumentNullException(nameof(save));

            lock (_gate)
            {
                _caseState = DeepClone(save.caseState);
                // Bump all session generations so old in-flight requests cannot commit after load
                var keys = new List<string>(_sessionGenerations.Keys);
                foreach (var k in keys)
                    _sessionGenerations[k] = _sessionGenerations[k] + 1;
            }
        }

        public CaseRuntimeState GetReadOnlyStateCopy()
        {
            lock (_gate)
            {
                return DeepClone(_caseState);
            }
        }

        private string ResolveDefinitionId(string npcPersistentId)
        {
            if (_caseState.npcs.TryGetValue(npcPersistentId, out var existing))
                return existing.npcDefinitionId;
            // Fallback: if persistent ID starts with a known definition ID
            foreach (var p in _caseData.npcProfiles)
            {
                if (npcPersistentId.StartsWith(p.npcDefinitionId, StringComparison.Ordinal))
                    return p.npcDefinitionId;
            }
            return _caseData.npcProfiles.Count > 0 ? _caseData.npcProfiles[0].npcDefinitionId : string.Empty;
        }

        private static T DeepClone<T>(T obj)
        {
            string json = JsonConvert.SerializeObject(obj);
            return JsonConvert.DeserializeObject<T>(json);
        }
    }
}
