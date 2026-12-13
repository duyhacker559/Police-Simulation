namespace PoliceInterrogation
{
    /// <summary>
    /// Read-only runtime evaluation context passed to ConditionEvaluator.
    /// Conditions must never mutate game state through this context.
    /// </summary>
    public sealed class RuleContext
    {
        private readonly CaseState _caseState;
        private readonly NPCState _npcState;
        private readonly InterrogationSessionState _sessionState;

        public string CurrentNPCId { get; }
        public string CurrentTopicId { get; }
        public string CurrentLocationId { get; }
        public string CurrentInteractionId { get; }
        public int TurnNumber { get; }
        public bool IsNodeLocked { get; }
        public string LockedCoverLine { get; }
        public string VerifiedLeadFact { get; }

        public float CurrentFear => _npcState != null ? _npcState.Fear : 0f;
        public float CurrentTrust => _npcState != null ? _npcState.Trust : 0f;
        public int Currency => _caseState != null ? _caseState.PlayerCurrency : 0;

        public CaseState CaseState => _caseState;
        public NPCState CurrentNPCState => _npcState;
        public PlayerKnowledgeState PlayerKnowledge => _caseState?.PlayerKnowledge;
        public InterrogationSessionState SessionState => _sessionState;

        public RuleContext(
            CaseState caseState,
            NPCState npcState = null,
            InterrogationSessionState sessionState = null,
            string currentTopicId = null,
            string currentLocationId = null,
            string currentInteractionId = null,
            bool isNodeLocked = false,
            string lockedCoverLine = null,
            string verifiedLeadFact = null)
        {
            _caseState = caseState;
            _npcState = npcState;
            _sessionState = sessionState;

            CurrentNPCId = npcState != null
                ? npcState.NPCId
                : (sessionState != null ? sessionState.NPCId : string.Empty);
            CurrentTopicId = currentTopicId ?? sessionState?.ActiveTopicId ?? string.Empty;
            CurrentLocationId = currentLocationId ?? string.Empty;
            CurrentInteractionId = currentInteractionId ?? string.Empty;
            TurnNumber = sessionState != null ? sessionState.TurnNumber : 0;
            IsNodeLocked = isNodeLocked;
            LockedCoverLine = lockedCoverLine ?? string.Empty;
            VerifiedLeadFact = verifiedLeadFact ?? string.Empty;
        }

        public float GetStat(PsychologicalStatType stat)
        {
            return stat == PsychologicalStatType.Fear ? CurrentFear : CurrentTrust;
        }

        public bool HasEvidence(string evidenceId)
        {
            return _caseState != null && _caseState.HasEvidence(evidenceId);
        }

        public bool IsEvidencePresentedTo(string evidenceId, string npcId)
        {
            return _caseState != null && _caseState.IsEvidencePresentedTo(evidenceId, npcId);
        }

        public bool IsEvidenceAnalyzed(string evidenceId, string requiredStageId = null)
        {
            return _caseState != null && _caseState.IsEvidenceAnalyzed(evidenceId, requiredStageId);
        }

        public bool IsFactDiscovered(string factId, DisclosureLevel minimumLevel = DisclosureLevel.Hint)
        {
            return _caseState?.PlayerKnowledge != null &&
                   _caseState.PlayerKnowledge.IsFactDiscovered(factId, minimumLevel);
        }

        public bool TryGetDealStatus(string dealId, out DealStatus status)
        {
            status = DealStatus.Available;
            if (_caseState == null || string.IsNullOrWhiteSpace(dealId)) return false;
            if (_caseState.DealStates.TryGetValue(dealId, out DealState dealState) && dealState != null)
            {
                status = dealState.Status;
                return true;
            }
            return false;
        }

        public bool HasAbility(string abilityId)
        {
            return _caseState != null &&
                   !string.IsNullOrWhiteSpace(abilityId) &&
                   _caseState.PlayerAbilities.Contains(abilityId);
        }

        public bool IsObjectiveCompleted(string objectiveId)
        {
            return _caseState != null &&
                   !string.IsNullOrWhiteSpace(objectiveId) &&
                   _caseState.CompletedObjectives.Contains(objectiveId);
        }

        public bool IsLocationVisited(string locationId)
        {
            return _caseState != null &&
                   !string.IsNullOrWhiteSpace(locationId) &&
                   _caseState.VisitedLocations.Contains(locationId);
        }

        public bool IsInteractionCompleted(string interactionId)
        {
            return _caseState != null &&
                   !string.IsNullOrWhiteSpace(interactionId) &&
                   _caseState.CompletedInteractions.Contains(interactionId);
        }

        public bool IsNPCDiscoveredOrUnlocked(string npcId)
        {
            return _caseState != null &&
                   !string.IsNullOrWhiteSpace(npcId) &&
                   _caseState.UnlockedNPCs.Contains(npcId);
        }
    }
}
