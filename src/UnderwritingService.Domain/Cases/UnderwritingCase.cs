using UnderwritingService.Domain.Common;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Domain.Cases;

/// <summary>
/// The underwriting lifecycle of one attempt at insuring a quotation (business document 4.2): snapshots, assessments,
/// decisions, referral and history. The aggregate enforces the state machine of section 5.3 and keeps every
/// assessment and decision: nothing historical is overwritten.
/// </summary>
/// <remarks>
/// <code>
/// Draft ──► Submitted ──► Assessing ──┬──► Completed       (approved, approved with conditions, declined)
///   │          ▲  │          ▲        ├──► Referred ──► (manual decision) ──► Completed / PendingInformation
///   │          │  │          └────────┼──── Referred    (reassessment)
///   │          │  │                   └──► PendingInformation ──► Submitted (information provided)
///   └──────────┴──┴──► Cancelled      (also from PendingInformation and Referred: the application was withdrawn)
/// </code>
/// A completed case is final. Underwriting the quotation again opens a new case with the next attempt number.
/// </remarks>
public sealed class UnderwritingCase : AggregateRoot<UnderwritingCaseId>
{
    private readonly List<CaseSnapshot> _snapshots = [];
    private readonly List<RiskAssessment> _assessments = [];
    private readonly List<UnderwritingDecision> _decisions = [];
    private readonly List<UnderwritingReferral> _referrals = [];
    private readonly List<CaseHistoryEntry> _history = [];

    private UnderwritingCase()
    {
    }

    private UnderwritingCase(UnderwritingCaseId id) : base(id)
    {
    }

    public Guid TenantId { get; private set; }

    public Guid QuotationId { get; private set; }

    /// <summary>Quotation's insurance application, when the case is for one (it is for every event-created case).</summary>
    public Guid? ApplicationId { get; private set; }

    public string? ApplicationNumber { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid ProductId { get; private set; }

    /// <summary>1 for the quotation's first case, then 2, 3... Earlier attempts stay queryable.</summary>
    public int AttemptNumber { get; private set; }

    public UnderwritingCaseStatus Status { get; private set; }

    public SubmissionChannel Channel { get; private set; }

    /// <summary>The submitter's key: resending the same request returns this case.</summary>
    public string? IdempotencyKey { get; private set; }

    public Guid? CurrentAssessmentId { get; private set; }

    public Guid? CurrentDecisionId { get; private set; }

    public DateTime SubmittedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public string? CreatedBy { get; private set; }

    public IReadOnlyList<CaseSnapshot> Snapshots => _snapshots.AsReadOnly();

    public IReadOnlyList<RiskAssessment> Assessments => _assessments.AsReadOnly();

    public IReadOnlyList<UnderwritingDecision> Decisions => _decisions.AsReadOnly();

    public IReadOnlyList<UnderwritingReferral> Referrals => _referrals.AsReadOnly();

    public IReadOnlyList<CaseHistoryEntry> History => _history.AsReadOnly();

    public CaseSnapshot CurrentSnapshot => _snapshots.MaxBy(s => s.Version)!;

    public RiskAssessment? CurrentAssessment => _assessments.FirstOrDefault(a => a.Id == CurrentAssessmentId);

    public UnderwritingDecision? CurrentDecision => _decisions.FirstOrDefault(d => d.Id == CurrentDecisionId);

    public UnderwritingReferral? OpenReferral => _referrals.FirstOrDefault(r => r.IsOpen);

    public bool IsOpen => Status is not (UnderwritingCaseStatus.Completed or UnderwritingCaseStatus.Cancelled);

    /// <summary>Statuses of an open case (one per quotation at a time; a unique index enforces it).</summary>
    public static readonly IReadOnlyList<UnderwritingCaseStatus> OpenStatuses =
    [
        UnderwritingCaseStatus.Draft, UnderwritingCaseStatus.Submitted, UnderwritingCaseStatus.Assessing,
        UnderwritingCaseStatus.PendingInformation, UnderwritingCaseStatus.Referred,
    ];

    // ---- Creation --------------------------------------------------------------------------------------------

    /// <summary>Opens a case and submits it for assessment.</summary>
    public static UnderwritingCase Submit(
        Guid tenantId,
        Guid quotationId,
        Guid? applicationId,
        string? applicationNumber,
        Guid customerId,
        Guid productId,
        int attemptNumber,
        ApplicationSnapshot snapshot,
        SubmissionChannel channel,
        string? idempotencyKey,
        string? actorId,
        DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        Guard.NotEmpty(tenantId, "underwriting.invalid", "Tenant");
        Guard.NotEmpty(quotationId, "underwriting.invalid", "Quotation id");
        Guard.NotEmpty(customerId, "underwriting.invalid", "Customer id");
        Guard.NotEmpty(productId, "underwriting.invalid", "Product id");
        ArgumentNullException.ThrowIfNull(snapshot);
        if (attemptNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(attemptNumber));
        }

        var underwritingCase = new UnderwritingCase(UnderwritingCaseId.New())
        {
            TenantId = tenantId,
            QuotationId = quotationId,
            ApplicationId = applicationId == Guid.Empty ? null : applicationId,
            ApplicationNumber = Guard.Optional(applicationNumber, "underwriting.invalid", "Application number", 30),
            CustomerId = customerId,
            ProductId = productId,
            AttemptNumber = attemptNumber,
            Channel = channel,
            IdempotencyKey = Guard.Optional(idempotencyKey, "underwriting.invalid", "Idempotency key", 100),
            CreatedBy = actorId,
            Status = UnderwritingCaseStatus.Draft,
            SubmittedAt = utcNow,
        };

        underwritingCase.AddSnapshot(snapshot, channel, actorId, utcNow);
        underwritingCase.ChangeStatus(UnderwritingCaseStatus.Submitted, "submitted", actorId, null, utcNow);
        underwritingCase.Raise(c => new UnderwritingRequestedDomainEvent(
            c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId,
            c.ApplicationNumber, c.AttemptNumber, c.Channel, utcNow));
        return underwritingCase;
    }

    // ---- Automated assessment --------------------------------------------------------------------------------

    /// <summary>
    /// Records an assessment of the current snapshot (computed by <see cref="UnderwritingRuleEngine"/>) and applies the
    /// decision it recommends. Allowed on a submitted case and, as a reassessment, on a referred one.
    /// </summary>
    public RiskAssessment RecordAssessment(AssessmentResult result, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        ArgumentNullException.ThrowIfNull(result);
        if (Status is not (UnderwritingCaseStatus.Submitted or UnderwritingCaseStatus.Referred))
        {
            throw InvalidState("assess");
        }

        // A reassessment supersedes the pending manual review.
        OpenReferral?.Close(ReferralReviewStatus.Withdrawn, utcNow);

        var assessment = new RiskAssessment(_assessments.Count + 1, CurrentSnapshot.Version, result, utcNow);
        _assessments.Add(assessment);
        CurrentAssessmentId = assessment.Id;

        ChangeStatus(UnderwritingCaseStatus.Assessing, "assessment_started", null, $"assessment #{assessment.AssessmentNumber}", utcNow);
        Raise(c => new UnderwritingStartedDomainEvent(
            c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId,
            assessment.Id, assessment.AssessmentNumber, utcNow));
        Raise(c => new UnderwritingAssessmentCompletedDomainEvent(
            c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId,
            assessment.Id, assessment.AssessmentNumber, assessment.RiskScore, assessment.RiskLevel, assessment.RuleSetVersion,
            assessment.Outcome, utcNow));

        var decision = new UnderwritingDecision(
            assessment.Id, result.Outcome, DecisionSource.Automated, null, result.ReasonCodes, result.Conditions, result.RequestedItems,
            null, utcNow);
        ApplyDecision(decision, "assessment_completed", null, utcNow);
        return assessment;
    }

    // ---- Information and reassessment ------------------------------------------------------------------------

    /// <summary>
    /// The requested information arrived (resubmission): PendingInformation → Submitted, with the new snapshot if one
    /// was given. The caller then assesses the case again.
    /// </summary>
    public void Resubmit(ApplicationSnapshot? snapshot, SubmissionChannel channel, string? actorId, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        if (Status != UnderwritingCaseStatus.PendingInformation)
        {
            throw InvalidState("resubmit");
        }

        if (snapshot is not null)
        {
            AddSnapshot(snapshot, channel, actorId, utcNow);
        }

        ChangeStatus(UnderwritingCaseStatus.Submitted, "information_provided", actorId, null, utcNow);
    }

    /// <summary>
    /// Prepares a reassessment by a user: of a referred case (optionally with corrected or completed risk details) or
    /// of a case waiting for information. The caller then runs <see cref="RecordAssessment"/>.
    /// </summary>
    public void PrepareReassessment(ApplicationSnapshot? snapshot, string? actorId, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        switch (Status)
        {
            case UnderwritingCaseStatus.PendingInformation:
                Resubmit(snapshot, SubmissionChannel.Api, actorId, utcNow);
                break;
            case UnderwritingCaseStatus.Referred or UnderwritingCaseStatus.Submitted:
                if (snapshot is not null)
                {
                    AddSnapshot(snapshot, SubmissionChannel.Api, actorId, utcNow);
                }

                _history.Add(new CaseHistoryEntry(Status, Status, "reassessment_requested", actorId, null, utcNow));
                break;
            default:
                throw InvalidState("reassess");
        }
    }

    // ---- Manual underwriting ---------------------------------------------------------------------------------

    public UnderwritingReferral AssignUnderwriter(string underwriterId, string? actorId, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        var underwriter = Guard.NotEmpty(underwriterId, "underwriting.invalid", "Underwriter id", 100);
        if (Status != UnderwritingCaseStatus.Referred || OpenReferral is not { } referral)
        {
            throw InvalidState("assign an underwriter to");
        }

        referral.Assign(underwriter, actorId, utcNow);
        _history.Add(new CaseHistoryEntry(Status, Status, "underwriter_assigned", actorId, $"underwriter {underwriter}", utcNow));
        Raise(c => new UnderwriterAssignedDomainEvent(
            c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId, referral.Id, underwriter, utcNow));
        return referral;
    }

    /// <summary>
    /// An underwriter decides a referred case. Approving with conditions needs conditions, declining needs reason codes,
    /// requesting information needs the requested items.
    /// </summary>
    /// <param name="mayOverrideAssignment">
    /// The caller may decide a case assigned to another underwriter (a supervisor). Otherwise only the assignee may.
    /// </param>
    public UnderwritingDecision RecordManualDecision(
        DecisionType decisionType,
        IReadOnlyList<string>? reasonCodes,
        IReadOnlyList<ConditionSpec>? conditions,
        IReadOnlyList<string>? requestedItems,
        string? note,
        string underwriterId,
        bool mayOverrideAssignment,
        DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        var underwriter = Guard.NotEmpty(underwriterId, "underwriting.invalid", "Underwriter id", 100);
        if (Status != UnderwritingCaseStatus.Referred || OpenReferral is not { } referral)
        {
            throw InvalidState("decide");
        }

        if (referral.AssignedUnderwriterId is { } assignee && assignee != underwriter && !mayOverrideAssignment)
        {
            throw new DomainException("underwriting.not_assigned_underwriter",
                "The case is assigned to another underwriter. Reassign it before deciding.");
        }

        var codes = Guard.Codes(reasonCodes, "decision.invalid", "Reason code");
        var items = Guard.Codes(requestedItems, "decision.invalid", "Requested item", 200);
        var attached = conditions ?? [];

        switch (decisionType)
        {
            case DecisionType.Referred:
                throw new DomainException("decision.invalid", "A manual decision cannot refer the case again.");
            case DecisionType.Approved when attached.Count > 0:
                throw new DomainException("decision.invalid", "Use APPROVED_WITH_CONDITIONS to attach conditions.");
            case DecisionType.ApprovedWithConditions when attached.Count == 0:
                throw new DomainException("decision.invalid", "Approving with conditions needs at least one condition.");
            case DecisionType.Declined when codes.Count == 0:
                throw new DomainException("decision.invalid", "Declining needs at least one reason code.");
            case DecisionType.MoreInformationRequired when items.Count == 0:
                throw new DomainException("decision.invalid", "Requesting information needs at least one requested item.");
        }

        if (decisionType is not DecisionType.ApprovedWithConditions && attached.Count > 0)
        {
            throw new DomainException("decision.invalid", "Only APPROVED_WITH_CONDITIONS carries conditions.");
        }

        referral.Close(ReferralReviewStatus.Completed, utcNow);
        var decision = new UnderwritingDecision(
            CurrentAssessmentId, decisionType, DecisionSource.Manual, underwriter, codes, attached,
            decisionType == DecisionType.MoreInformationRequired ? items : [],
            Guard.Optional(note, "decision.invalid", "Note", 2000), utcNow);
        ApplyDecision(decision, "manual_decision", underwriter, utcNow);
        return decision;
    }

    // ---- Cancellation ----------------------------------------------------------------------------------------

    public void Cancel(string? reason, string? actorId, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        if (!IsOpen || Status == UnderwritingCaseStatus.Assessing)
        {
            throw InvalidState("cancel");
        }

        var previous = Status;
        OpenReferral?.Close(ReferralReviewStatus.Withdrawn, utcNow);
        CompletedAt = utcNow;
        ChangeStatus(UnderwritingCaseStatus.Cancelled, "cancelled", actorId, Guard.Optional(reason, "underwriting.invalid", "Reason", 500), utcNow);
        Raise(c => new UnderwritingCancelledDomainEvent(
            c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId, previous, utcNow));
    }

    // ---- Internals -------------------------------------------------------------------------------------------

    private void ApplyDecision(UnderwritingDecision decision, string action, string? actorId, DateTime utcNow)
    {
        _decisions.Add(decision);
        CurrentDecisionId = decision.Id;
        var reason = decision.ReasonCodes.Count > 0 ? string.Join(",", decision.ReasonCodes) : decision.DecisionType.ToString().ToUpperInvariant();

        switch (decision.DecisionType)
        {
            case DecisionType.Approved or DecisionType.ApprovedWithConditions:
                CompletedAt = utcNow;
                ChangeStatus(UnderwritingCaseStatus.Completed, action, actorId, reason, utcNow);
                Raise(c => new UnderwritingApprovedDomainEvent(
                    c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId,
                    decision.Id, decision.DecisionType, decision.DecisionSource, decision.Conditions.Select(x => x.Code).ToList(),
                    decision.ReasonCodes, reason, utcNow));
                break;

            case DecisionType.Declined:
                CompletedAt = utcNow;
                ChangeStatus(UnderwritingCaseStatus.Completed, action, actorId, reason, utcNow);
                Raise(c => new UnderwritingRejectedDomainEvent(
                    c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId,
                    decision.Id, decision.DecisionSource, decision.ReasonCodes, reason, utcNow));
                break;

            case DecisionType.MoreInformationRequired:
                ChangeStatus(UnderwritingCaseStatus.PendingInformation, action, actorId, reason, utcNow);
                Raise(c => new UnderwritingMoreInformationRequiredDomainEvent(
                    c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId,
                    decision.Id, decision.DecisionSource, decision.RequestedItems, decision.ReasonCodes, reason, utcNow));
                break;

            case DecisionType.Referred:
                var referral = new UnderwritingReferral(decision.AssessmentId, decision.ReasonCodes, utcNow);
                _referrals.Add(referral);
                ChangeStatus(UnderwritingCaseStatus.Referred, action, actorId, reason, utcNow);
                Raise(c => new UnderwritingReferredDomainEvent(
                    c.Id.Value, c.TenantId, c.QuotationId, c.ApplicationId, c.CustomerId, c.ProductId,
                    referral.Id, decision.ReasonCodes, reason, utcNow));
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(decision), decision.DecisionType, "Unknown decision type.");
        }
    }

    private void AddSnapshot(ApplicationSnapshot snapshot, SubmissionChannel channel, string? actorId, DateTime utcNow) =>
        _snapshots.Add(new CaseSnapshot(_snapshots.Count + 1, channel, snapshot, actorId, utcNow));

    private void ChangeStatus(UnderwritingCaseStatus to, string action, string? actorId, string? note, DateTime utcNow)
    {
        if (!IsAllowed(Status, to))
        {
            throw new DomainException("underwriting.invalid_transition", $"A {Name(Status)} case cannot become {Name(to)}.");
        }

        _history.Add(new CaseHistoryEntry(Status, to, action, actorId, note, utcNow));
        Status = to;
    }

    /// <summary>The transitions of business document 5.3, plus cancellation of any open case not being assessed.</summary>
    public static bool IsAllowed(UnderwritingCaseStatus from, UnderwritingCaseStatus to) => (from, to) switch
    {
        (UnderwritingCaseStatus.Draft, UnderwritingCaseStatus.Submitted) => true,
        (UnderwritingCaseStatus.Submitted, UnderwritingCaseStatus.Assessing) => true,
        (UnderwritingCaseStatus.Assessing, UnderwritingCaseStatus.Completed) => true,
        (UnderwritingCaseStatus.Assessing, UnderwritingCaseStatus.Referred) => true,
        (UnderwritingCaseStatus.Assessing, UnderwritingCaseStatus.PendingInformation) => true,
        (UnderwritingCaseStatus.Referred, UnderwritingCaseStatus.Assessing) => true,
        // A manual decision closes the referral directly.
        (UnderwritingCaseStatus.Referred, UnderwritingCaseStatus.Completed) => true,
        (UnderwritingCaseStatus.Referred, UnderwritingCaseStatus.PendingInformation) => true,
        (UnderwritingCaseStatus.PendingInformation, UnderwritingCaseStatus.Submitted) => true,
        (UnderwritingCaseStatus.Draft or UnderwritingCaseStatus.Submitted or UnderwritingCaseStatus.PendingInformation
            or UnderwritingCaseStatus.Referred, UnderwritingCaseStatus.Cancelled) => true,
        _ => false,
    };

    private void Raise(Func<UnderwritingCase, IDomainEvent> create) => RaiseDomainEvent(create(this));

    private DomainException InvalidState(string action) =>
        new("underwriting.invalid_state", $"Cannot {action} a case that is {Name(Status)}.");

    private static string Name(UnderwritingCaseStatus status) =>
        string.Concat(status.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + c : c.ToString())).ToUpperInvariant();
}
