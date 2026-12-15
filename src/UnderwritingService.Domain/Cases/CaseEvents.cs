using UnderwritingService.Domain.Common;

namespace UnderwritingService.Domain.Cases;

// Integration events of the underwriting case (outbox → SNS insurance-<env>-underwriting-events). They carry ids, codes,
// statuses and scores only: never the snapshot, medical details or an underwriter's note (business document 8.3).
// Names follow what Quotation's consumer handles (UnderwritingStarted/Approved/Rejected/MoreInformationRequired/Referred);
// every event carries applicationId, which Quotation keys on.

public abstract record UnderwritingCaseEvent(
    Guid UnderwritingCaseId,
    Guid TenantId,
    Guid QuotationId,
    Guid? ApplicationId,
    Guid CustomerId,
    Guid ProductId,
    DateTime OccurredOnUtc)
    : TenantDomainEvent(TenantId, OccurredOnUtc);

/// <summary>A case was created (business document: UnderwritingRequested).</summary>
public sealed record UnderwritingRequestedDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    string? ApplicationNumber, int AttemptNumber, SubmissionChannel Channel, DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);

/// <summary>An assessment started. Quotation moves the application to UNDER_REVIEW.</summary>
public sealed record UnderwritingStartedDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    Guid AssessmentId, int AssessmentNumber, DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);

public sealed record UnderwritingAssessmentCompletedDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    Guid AssessmentId, int AssessmentNumber, decimal RiskScore, RiskLevel RiskLevel, string RuleSetVersion, DecisionType Outcome,
    DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);

/// <summary>
/// Approved, with or without conditions (<see cref="DecisionType"/> tells which; the business document's
/// UnderwritingApprovedWithConditions). Quotation approves the application; Policy issues it.
/// </summary>
public sealed record UnderwritingApprovedDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    Guid DecisionId, DecisionType DecisionType, DecisionSource DecisionSource, IReadOnlyList<string> ConditionCodes,
    IReadOnlyList<string> ReasonCodes, string DecisionReason, DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);

/// <summary>Declined (the business document's UnderwritingDeclined). Quotation rejects the application.</summary>
public sealed record UnderwritingRejectedDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    Guid DecisionId, DecisionSource DecisionSource, IReadOnlyList<string> ReasonCodes, string DecisionReason, DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);

/// <summary>More information is needed (the business document's UnderwritingInformationRequested).</summary>
public sealed record UnderwritingMoreInformationRequiredDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    Guid DecisionId, DecisionSource DecisionSource, IReadOnlyList<string> RequestedItems, IReadOnlyList<string> ReasonCodes,
    string DecisionReason, DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);

/// <summary>Referred to a human underwriter.</summary>
public sealed record UnderwritingReferredDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    Guid ReferralId, IReadOnlyList<string> ReasonCodes, string DecisionReason, DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);

public sealed record UnderwriterAssignedDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    Guid ReferralId, string UnderwriterId, DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);

public sealed record UnderwritingCancelledDomainEvent(
    Guid UnderwritingCaseId, Guid TenantId, Guid QuotationId, Guid? ApplicationId, Guid CustomerId, Guid ProductId,
    UnderwritingCaseStatus PreviousStatus, DateTime OccurredOnUtc)
    : UnderwritingCaseEvent(UnderwritingCaseId, TenantId, QuotationId, ApplicationId, CustomerId, ProductId, OccurredOnUtc);
