using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PoliceSimulation.Interrogation
{
    public class ActiveSessionInfo
    {
        public SessionKey key;
        public int sessionGeneration;
        public long nextSequenceNumber = 1;
        public bool isTurnInFlight;
        public CancellationTokenSource pendingTurnCts;
    }

    public class InterrogationController
    {
        private readonly InMemoryConversationStateStore _store;
        private readonly TurnCoordinator _coordinator;
        private readonly Dictionary<string, ActiveSessionInfo> _activeByNpc = new Dictionary<string, ActiveSessionInfo>();
        private readonly object _sessionGate = new object();

        public IConversationStateStore Store => _store;
        public TurnCoordinator Coordinator => _coordinator;

        public InterrogationController(
            InMemoryConversationStateStore store,
            ILlmClient llmClient,
            StructuredLogger logger = null,
            bool skipAuthoredLlmSelector = false)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _coordinator = new TurnCoordinator(
                store,
                new InterrogationDirector(),
                llmClient,
                logger,
                skipAuthoredLlmSelector);
        }

        public bool TryOpenSession(
            string caseInstanceId,
            string npcPersistentId,
            string npcDefinitionId,
            string playerPersistentId,
            out ActiveSessionInfo session,
            out string busyReason)
        {
            session = null;
            busyReason = null;

            lock (_sessionGate)
            {
                if (_activeByNpc.TryGetValue(npcPersistentId, out var existing))
                {
                    if (existing.key.playerPersistentId != playerPersistentId)
                    {
                        busyReason = "NPC đang nói chuyện với điều tra viên khác.";
                        return false;
                    }
                    session = existing;
                    return true;
                }

                _store.EnsureNpcState(npcPersistentId, npcDefinitionId);
                int gen = _store.GetOrInitSessionGeneration(npcPersistentId);

                session = new ActiveSessionInfo
                {
                    key = new SessionKey
                    {
                        caseInstanceId = caseInstanceId,
                        npcPersistentId = npcPersistentId,
                        playerPersistentId = playerPersistentId,
                        sessionId = $"sess_{npcPersistentId}_{Guid.NewGuid():N}".Substring(0, 24)
                    },
                    sessionGeneration = gen
                };
                _activeByNpc[npcPersistentId] = session;
                return true;
            }
        }

        public void CloseSession(string npcPersistentId)
        {
            lock (_sessionGate)
            {
                if (_activeByNpc.TryGetValue(npcPersistentId, out var session))
                {
                    session.pendingTurnCts?.Cancel();
                    session.pendingTurnCts?.Dispose();
                    _activeByNpc.Remove(npcPersistentId);
                    _store.BumpSessionGeneration(npcPersistentId);
                }
            }
        }

        public void CloseAllSessions()
        {
            lock (_sessionGate)
            {
                foreach (var kv in _activeByNpc)
                {
                    kv.Value.pendingTurnCts?.Cancel();
                    kv.Value.pendingTurnCts?.Dispose();
                    _store.BumpSessionGeneration(kv.Key);
                }
                _activeByNpc.Clear();
            }
        }

        public bool TryGetSession(string npcPersistentId, out ActiveSessionInfo session)
        {
            lock (_sessionGate)
            {
                return _activeByNpc.TryGetValue(npcPersistentId, out session);
            }
        }

        public async Task<TurnResult> SubmitTurnAsync(
            string npcPersistentId,
            string playerPersistentId,
            TurnCommandType commandType,
            string inputText,
            string commandTargetId,
            float gameTime,
            string explicitTurnId = null)
        {
            ActiveSessionInfo session;
            CancellationToken ct;
            long seq;
            string turnId;

            lock (_sessionGate)
            {
                if (!_activeByNpc.TryGetValue(npcPersistentId, out session) ||
                    session.key.playerPersistentId != playerPersistentId)
                {
                    return new TurnResult
                    {
                        turnId = explicitTurnId,
                        isError = true,
                        errorMessage = "Không có phiên thẩm vấn hợp lệ."
                    };
                }

                if (session.isTurnInFlight)
                {
                    return new TurnResult
                    {
                        turnId = explicitTurnId,
                        isError = true,
                        errorMessage = "Đang xử lý lượt trước, vui lòng chờ."
                    };
                }

                session.isTurnInFlight = true;
                session.pendingTurnCts?.Dispose();
                session.pendingTurnCts = new CancellationTokenSource(TimeSpan.FromSeconds(40));
                ct = session.pendingTurnCts.Token;
                seq = session.nextSequenceNumber++;
                turnId = !string.IsNullOrEmpty(explicitTurnId)
                    ? explicitTurnId
                    : $"turn_{session.key.sessionId}_{seq}";
            }

            try
            {
                var req = new TurnRequest
                {
                    session = session.key,
                    turnId = turnId,
                    sequenceNumber = seq,
                    commandType = commandType,
                    inputText = inputText,
                    commandTargetId = commandTargetId,
                    gameTime = gameTime
                };

                return await _coordinator.ExecuteTurnAsync(
                    req,
                    session.sessionGeneration,
                    () =>
                    {
                        lock (_sessionGate)
                        {
                            return _activeByNpc.TryGetValue(npcPersistentId, out var cur) &&
                                   cur.key.sessionId == session.key.sessionId &&
                                   cur.sessionGeneration == session.sessionGeneration;
                        }
                    },
                    ct);
            }
            finally
            {
                lock (_sessionGate)
                {
                    if (_activeByNpc.TryGetValue(npcPersistentId, out var cur) &&
                        cur.key.sessionId == session.key.sessionId)
                    {
                        cur.isTurnInFlight = false;
                    }
                }
            }
        }
    }
}
