namespace PoliceSimulation.Interrogation
{
    public enum NpcTrait
    {
        FamilyProtective,
        Defiant,
        Greedy,
        Distrustful
    }

    public enum PlayerIntent
    {
        ask_information,
        empathy,
        reassure,
        threaten,
        accuse,
        mention_evidence,
        offer_deal,
        accept_deal,
        reject_deal,
        challenge_testimony,
        small_talk,
        unknown
    }

    public enum DirectorStrategy
    {
        Answer,
        DenyWithAuthoredClaim,
        Evade,
        Clarify,
        RequestProof,
        Negotiate,
        RetractAndReveal,
        AdmitIgnorance,
        Refuse
    }

    public enum OutputPolicy
    {
        Authored,
        Guided
    }

    public enum AssertionKind
    {
        Truthful,
        Mistaken,
        DeliberateLie
    }

    public enum DisclosureLevel
    {
        Hint,
        Partial,
        Full
    }

    public enum DealScope
    {
        Team,
        Personal
    }

    public enum DealStatus
    {
        Proposed,
        Accepted,
        Fulfilled,
        Rejected,
        Cancelled,
        Broken
    }

    public enum ConditionKind
    {
        Public,
        MinTrust,
        MinFear,
        MaxAnger,
        EvidencePresented,
        EvidenceCollected,
        DealState,
        ClaimDisclosed,
        ContradictionVerified
    }

    public enum InfoSource
    {
        PlayerSaid,
        NpcSaid,
        GameVerified,
        Authored
    }

    public enum TurnStage
    {
        Queued,
        Analyzing,
        Planned,
        Generating,
        Checked,
        Committed,
        Cancelled,
        Failed
    }

    public enum NpcEmotion
    {
        guarded,
        nervous,
        angry,
        calm
    }

    public enum NpcAnimation
    {
        none,
        look_away,
        nod
    }

    public enum TurnCommandType
    {
        Chat,
        PresentEvidence,
        ProposeDeal,
        AcceptDeal,
        RejectDeal,
        CancelDeal,
        FulfillDeal
    }
}
