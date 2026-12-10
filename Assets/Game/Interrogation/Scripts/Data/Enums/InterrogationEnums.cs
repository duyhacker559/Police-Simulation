namespace PoliceInterrogation
{
    public enum PsychologicalStatType
    {
        Fear = 0,
        Trust = 1
    }

    public enum NPCTrait
    {
        Greedy = 0,
        Pragmatic = 1,
        Gentle = 2,
        Evasive = 3,
        Aggressive = 4,
        Tough = 5,
        Arrogant = 6,
        Opportunistic = 7,
        Manipulative = 8,
        FamilyProtective = 9,
        Loyal = 10
    }

    public enum FactCategory
    {
        Identity = 0,
        Location = 1,
        Event = 2,
        Relationship = 3,
        Secret = 4,
        Financial = 5,
        GeneralKnowledge = 6
    }

    public enum StructuredValueType
    {
        None = 0,
        Password = 1,
        Identity = 2,
        LocationReference = 3,
        Code = 4,
        Number = 5,
        Custom = 6
    }

    public enum KnowledgeType
    {
        DirectKnowledge = 0,
        Witnessed = 1,
        Hearsay = 2,
        Belief = 3,
        FalseBelief = 4
    }

    public enum DisclosureLevel
    {
        None = 0,
        Hint = 1,
        Partial = 2,
        Full = 3
    }

    public enum ConditionType
    {
        Always = 0,
        MinimumFear = 1,
        MaximumFear = 2,
        MinimumTrust = 3,
        MaximumTrust = 4,
        HasEvidence = 5,
        EvidencePresented = 6,
        EvidenceAnalyzed = 7,
        DealAccepted = 8,
        DealFulfilled = 9,
        FactDiscovered = 10,
        HasCurrency = 11,
        HasAbility = 12,
        ObjectiveCompleted = 13,
        LocationVisited = 14,
        InteractionCompleted = 15
    }

    public enum EvidenceType
    {
        Photograph = 0,
        Video = 1,
        Document = 2,
        PhysicalObject = 3,
        DigitalRecord = 4
    }

    public enum NegotiationInitiative
    {
        PlayerInitiated = 0,
        NPCInitiated = 1,
        Either = 2
    }

    public enum DealBenefitType
    {
        Money = 0,
        FamilyProtection = 1,
        SentenceReduction = 2,
        CooperationAgreement = 3,
        ReputationProtection = 4
    }

    public enum DealStatus
    {
        Available = 0,
        Proposed = 1,
        Negotiating = 2,
        Accepted = 3,
        Fulfilled = 4,
        Rewarded = 5,
        Rejected = 6,
        Cancelled = 7,
        Expired = 8,
        BrokenPromise = 9
    }

    public enum InterrogationIntent
    {
        AskInformation = 0,
        Empathy = 1,
        Flatter = 2,
        Reassure = 3,
        Pressure = 4,
        Accuse = 5,
        PresentRelevantEvidence = 6,
        ChallengeTestimony = 7,
        OfferRelevantBenefit = 8,
        FulfillPromise = 9,
        BreakPromise = 10,
        Unknown = 11
    }

    public enum DialogueStrategy
    {
        AnswerTruth = 0,
        Deny = 1,
        Lie = 2,
        Evade = 3,
        GiveHint = 4,
        ProposeDeal = 5,
        CounterOffer = 6,
        AcceptDeal = 7,
        RejectDeal = 8,
        PartialDisclosure = 9,
        FullDisclosure = 10,
        EndConversation = 11
    }

    public enum VulnerabilityType
    {
        SecretRelationship = 0,
        IllegalActivity = 1,
        FamilyThreat = 2,
        FinancialDebt = 3,
        ReputationRisk = 4,
        BribeSusceptibility = 5,
        Other = 6
    }

    public enum GameplayEffectType
    {
        UnlockNPC = 0,
        UnlockLocation = 1,
        UnlockInteraction = 2,
        UnlockObjective = 3,
        GrantEvidenceAccess = 4,
        AuthorizeFactDisclosure = 5,
        CompleteObjective = 6,
        ModifyCurrency = 7,
        GrantAbility = 8,
        ReputationDelta = 9,
        Custom = 10
    }

    public enum EndingCategory
    {
        CompleteInvestigation = 0,
        PartialSuccess = 1,
        FinancialEvidenceOnly = 2,
        InsufficientEvidence = 3,
        Custom = 4
    }

    public enum MemoryType
    {
        ConversationTurn = 0,
        FactDisclosed = 1,
        EvidencePresented = 2,
        DealProposed = 3,
        DealAccepted = 4,
        DealFulfilled = 5,
        DealBroken = 6,
        Observation = 7,
        Other = 8
    }

    public enum TruthStatus
    {
        Canonical = 0,
        Partial = 1,
        Belief = 2,
        FalseBelief = 3,
        CoverStory = 4,
        Unverified = 5
    }

    public enum VerificationStatus
    {
        Unverified = 0,
        Confirmed = 1,
        Contradicted = 2,
        Retracted = 3
    }

    public enum RAGDocumentType
    {
        CaseKnowledge = 0,
        EvidenceObservation = 1,
        CoverStory = 2,
        DialogueExample = 3,
        Memory = 4,
        Testimony = 5
    }

    public enum EmbeddingProviderType
    {
        LMStudio = 0,
        OpenAICompatible = 1,
        LocalCustom = 2
    }

    public enum LLMProviderType
    {
        LMStudio = 0,
        OpenAICompatible = 1,
        LocalCustom = 2
    }

    public enum SpeechVerbosity
    {
        Terse = 0,
        Concise = 1,
        Moderate = 2,
        Verbose = 3
    }

    public enum ValidationSeverity
    {
        Info = 0,
        Warning = 1,
        Error = 2
    }
}
