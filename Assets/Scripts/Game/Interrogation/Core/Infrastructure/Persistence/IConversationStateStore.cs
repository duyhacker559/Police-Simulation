namespace PoliceSimulation.Interrogation
{
    public interface IConversationStateStore
    {
        CaseData CaseData { get; }
        TuningData Tuning { get; }

        bool TryGetCommittedTurn(string turnId, out TurnResult result);
        TurnSnapshot ReadSnapshot(SessionKey session, int sessionGeneration, float gameTime);
        CommitResult TryCommit(SessionKey session, ExpectedVersions expected, TurnRequest request, TurnPlan plan, TurnResult result);

        void EnsureNpcState(string npcPersistentId, string npcDefinitionId);
        bool TryCollectEvidence(string evidenceId, string playerId, string eventId, float gameTime);
        bool HasEvidence(string evidenceId);
        void GrantCapability(string capability);
        bool TryFulfillDeal(string dealInstanceId, string eventId, float gameTime, out string error);

        InterrogationSaveRoot ExportSave();
        void ImportSave(InterrogationSaveRoot save);
    }
}
