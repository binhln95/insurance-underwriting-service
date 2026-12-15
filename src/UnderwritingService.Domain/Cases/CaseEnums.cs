namespace UnderwritingService.Domain.Cases;

/// <summary>Lifecycle of an underwriting case (business document 5.1).</summary>
public enum UnderwritingCaseStatus
{
    /// <summary>Created but not submitted for assessment.</summary>
    Draft,

    /// <summary>Submitted for evaluation (also after additional information arrived).</summary>
    Submitted,

    /// <summary>A risk assessment is running.</summary>
    Assessing,

    /// <summary>Waiting for additional information from the customer.</summary>
    PendingInformation,

    /// <summary>Waiting for a human underwriter.</summary>
    Referred,

    /// <summary>A final decision (approved, approved with conditions, declined) was made.</summary>
    Completed,

    /// <summary>Cancelled, e.g. the application was withdrawn.</summary>
    Cancelled,
}

/// <summary>Underwriting outcomes (business document 5.2). Only the first three are final.</summary>
public enum DecisionType
{
    Approved,
    ApprovedWithConditions,
    Declined,
    MoreInformationRequired,
    Referred,
}

public enum DecisionSource
{
    Automated,
    Manual,
}

/// <summary>Risk classification of an assessment, from its risk score.</summary>
public enum RiskLevel
{
    Low,
    Moderate,
    High,
    VeryHigh,
}

public enum AssessmentStatus
{
    Completed,
}

public enum ReferralReviewStatus
{
    /// <summary>Referred; no underwriter yet.</summary>
    PendingAssignment,

    /// <summary>An underwriter owns the review.</summary>
    Assigned,

    /// <summary>A manual decision closed the review.</summary>
    Completed,

    /// <summary>The case was cancelled or reassessed before a manual decision.</summary>
    Withdrawn,
}

/// <summary>Kinds of conditions attached to an approval (business document 4.3).</summary>
public enum ConditionType
{
    /// <summary>A specific condition (e.g. a declared illness) is not covered.</summary>
    Exclusion,

    /// <summary>Extra premium; Quotation owns the price, this only recommends the loading.</summary>
    PremiumLoading,

    /// <summary>Lower sum insured than requested.</summary>
    ReducedCoverage,

    /// <summary>Documents to provide before or after issuance.</summary>
    AdditionalDocumentation,
}

/// <summary>Where a case or a snapshot came from.</summary>
public enum SubmissionChannel
{
    /// <summary>GraphQL <c>submitUnderwritingRequest</c> / <c>reassessUnderwritingCase</c>: full risk details.</summary>
    Api,

    /// <summary>Quotation's <c>ApplicationSubmitted</c> event: references and terms only, no personal data.</summary>
    Event,
}
