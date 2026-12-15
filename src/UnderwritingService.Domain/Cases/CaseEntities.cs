using UnderwritingService.Domain.Common;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Domain.Cases;

public readonly record struct UnderwritingCaseId(Guid Value)
{
    public static UnderwritingCaseId New() => new(Uuid7.NewGuid());

    public override string ToString() => Value.ToString();
}

/// <summary>One version of the information the case is assessed on (immutable; table case_snapshots).</summary>
public sealed class CaseSnapshot : Entity<Guid>
{
    private CaseSnapshot()
    {
    }

    internal CaseSnapshot(int version, SubmissionChannel channel, ApplicationSnapshot data, string? receivedBy, DateTime receivedAt)
        : base(Uuid7.NewGuid())
    {
        Version = version;
        Channel = channel;
        Data = data;
        ReceivedBy = receivedBy;
        ReceivedAt = receivedAt;
    }

    public int Version { get; private set; }

    public SubmissionChannel Channel { get; private set; }

    public ApplicationSnapshot Data { get; private set; } = null!;

    public string? ReceivedBy { get; private set; }

    public DateTime ReceivedAt { get; private set; }
}

/// <summary>One execution of the risk assessment (table risk_assessments). Never changed after it completes.</summary>
public sealed class RiskAssessment : Entity<Guid>
{
    private readonly List<AssessmentRuleResult> _ruleResults = [];

    private RiskAssessment()
    {
    }

    internal RiskAssessment(int assessmentNumber, int snapshotVersion, AssessmentResult result, DateTime evaluatedAt)
        : base(Uuid7.NewGuid())
    {
        AssessmentNumber = assessmentNumber;
        SnapshotVersion = snapshotVersion;
        RuleSetId = result.RuleSetId;
        RuleSetVersion = result.RuleSetVersion;
        RiskScore = result.RiskScore;
        RiskLevel = result.RiskLevel;
        Outcome = result.Outcome;
        Status = AssessmentStatus.Completed;
        EvaluatedAt = evaluatedAt;
        CompletedAt = evaluatedAt;
        _ruleResults.AddRange(result.Evaluations.Select(e => new AssessmentRuleResult(e, result.RuleSetVersion, evaluatedAt)));
    }

    public int AssessmentNumber { get; private set; }

    /// <summary>The <see cref="CaseSnapshot.Version"/> assessed.</summary>
    public int SnapshotVersion { get; private set; }

    /// <summary><c>null</c> for the built-in rule set.</summary>
    public Guid? RuleSetId { get; private set; }

    public string RuleSetVersion { get; private set; } = null!;

    public decimal RiskScore { get; private set; }

    public RiskLevel RiskLevel { get; private set; }

    /// <summary>The decision the rules recommended.</summary>
    public DecisionType Outcome { get; private set; }

    public AssessmentStatus Status { get; private set; }

    public DateTime EvaluatedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public IReadOnlyList<AssessmentRuleResult> RuleResults => _ruleResults.AsReadOnly();
}

/// <summary>What one rule concluded in one assessment (table assessment_rule_results).</summary>
public sealed class AssessmentRuleResult : Entity<Guid>
{
    private AssessmentRuleResult()
    {
    }

    internal AssessmentRuleResult(RuleEvaluation evaluation, string ruleVersion, DateTime evaluatedAt) : base(Uuid7.NewGuid())
    {
        RuleId = evaluation.RuleId;
        RuleCode = evaluation.RuleCode;
        RuleType = evaluation.RuleType;
        RuleVersion = ruleVersion;
        Result = evaluation.Result;
        ResultCode = evaluation.ResultCode;
        Score = evaluation.Score;
        Details = new Dictionary<string, string>(evaluation.Details);
        EvaluatedAt = evaluatedAt;
    }

    public Guid? RuleId { get; private set; }

    public string RuleCode { get; private set; } = null!;

    public RuleType RuleType { get; private set; }

    public string RuleVersion { get; private set; } = null!;

    public RuleResult Result { get; private set; }

    public string ResultCode { get; private set; } = null!;

    public int Score { get; private set; }

    /// <summary>Input references and thresholds, never the personal values.</summary>
    public Dictionary<string, string> Details { get; private set; } = [];

    public DateTime EvaluatedAt { get; private set; }
}

/// <summary>
/// An underwriting outcome (table underwriting_decisions). Append-only: a later decision supersedes an earlier one,
/// it never rewrites it.
/// </summary>
public sealed class UnderwritingDecision : Entity<Guid>
{
    private readonly List<UnderwritingCondition> _conditions = [];

    private UnderwritingDecision()
    {
    }

    internal UnderwritingDecision(
        Guid? assessmentId,
        DecisionType decisionType,
        DecisionSource source,
        string? decidedBy,
        IReadOnlyList<string> reasonCodes,
        IReadOnlyList<ConditionSpec> conditions,
        IReadOnlyList<string> requestedItems,
        string? note,
        DateTime decidedAt)
        : base(Uuid7.NewGuid())
    {
        AssessmentId = assessmentId;
        DecisionType = decisionType;
        DecisionSource = source;
        DecidedBy = decidedBy;
        ReasonCodes = reasonCodes.ToList();
        RequestedItems = requestedItems.ToList();
        Note = note;
        DecidedAt = decidedAt;
        _conditions.AddRange(conditions.Select(c => new UnderwritingCondition(c)));
    }

    public Guid? AssessmentId { get; private set; }

    public DecisionType DecisionType { get; private set; }

    public DecisionSource DecisionSource { get; private set; }

    /// <summary>The underwriter's user id for a manual decision.</summary>
    public string? DecidedBy { get; private set; }

    public List<string> ReasonCodes { get; private set; } = [];

    public List<string> RequestedItems { get; private set; } = [];

    /// <summary>Underwriter's note. Kept here only: never published.</summary>
    public string? Note { get; private set; }

    public DateTime DecidedAt { get; private set; }

    public IReadOnlyList<UnderwritingCondition> Conditions => _conditions.AsReadOnly();

    public bool IsFinal => DecisionType is DecisionType.Approved or DecisionType.ApprovedWithConditions or DecisionType.Declined;
}

/// <summary>A condition attached to an approval (table underwriting_conditions).</summary>
public sealed class UnderwritingCondition : Entity<Guid>
{
    private UnderwritingCondition()
    {
    }

    internal UnderwritingCondition(ConditionSpec spec) : base(Uuid7.NewGuid())
    {
        ConditionType = spec.Type;
        Code = Guard.Code(spec.Code, "decision.condition_invalid", "Condition code", 100);
        Description = Guard.NotEmpty(spec.Description, "decision.condition_invalid", "Condition description", 1000);
        Metadata = new Dictionary<string, string>(spec.Metadata ?? new Dictionary<string, string>());
    }

    public ConditionType ConditionType { get; private set; }

    public string Code { get; private set; } = null!;

    public string Description { get; private set; } = null!;

    public Dictionary<string, string> Metadata { get; private set; } = [];
}

/// <summary>A case waiting for, or reviewed by, a human underwriter (table underwriting_referrals).</summary>
public sealed class UnderwritingReferral : Entity<Guid>
{
    private UnderwritingReferral()
    {
    }

    internal UnderwritingReferral(Guid? assessmentId, IReadOnlyList<string> reasonCodes, DateTime referredAt) : base(Uuid7.NewGuid())
    {
        AssessmentId = assessmentId;
        ReasonCodes = reasonCodes.ToList();
        ReferralReason = reasonCodes.Count == 0 ? "Manual review required" : string.Join(", ", reasonCodes);
        ReviewStatus = ReferralReviewStatus.PendingAssignment;
        ReferredAt = referredAt;
    }

    public Guid? AssessmentId { get; private set; }

    public string ReferralReason { get; private set; } = null!;

    public List<string> ReasonCodes { get; private set; } = [];

    public string? AssignedUnderwriterId { get; private set; }

    public string? AssignedBy { get; private set; }

    public ReferralReviewStatus ReviewStatus { get; private set; }

    public DateTime ReferredAt { get; private set; }

    public DateTime? AssignedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public bool IsOpen => ReviewStatus is ReferralReviewStatus.PendingAssignment or ReferralReviewStatus.Assigned;

    internal void Assign(string underwriterId, string? assignedBy, DateTime utcNow)
    {
        AssignedUnderwriterId = underwriterId;
        AssignedBy = assignedBy;
        AssignedAt = utcNow;
        ReviewStatus = ReferralReviewStatus.Assigned;
    }

    internal void Close(ReferralReviewStatus status, DateTime utcNow)
    {
        ReviewStatus = status;
        CompletedAt = utcNow;
    }
}

/// <summary>Audit trail of the case: every status change and action, with who did it (table underwriting_case_histories).</summary>
public sealed class CaseHistoryEntry : Entity<Guid>
{
    private CaseHistoryEntry()
    {
    }

    internal CaseHistoryEntry(
        UnderwritingCaseStatus? fromStatus, UnderwritingCaseStatus toStatus, string action, string? actorId, string? note, DateTime occurredAt)
        : base(Uuid7.NewGuid())
    {
        FromStatus = fromStatus;
        ToStatus = toStatus;
        Action = action;
        ActorId = actorId;
        Note = note;
        OccurredAt = occurredAt;
    }

    public UnderwritingCaseStatus? FromStatus { get; private set; }

    public UnderwritingCaseStatus ToStatus { get; private set; }

    /// <summary>e.g. <c>submitted</c>, <c>assessment_completed</c>, <c>underwriter_assigned</c>, <c>manual_decision</c>.</summary>
    public string Action { get; private set; } = null!;

    public string? ActorId { get; private set; }

    public string? Note { get; private set; }

    public DateTime OccurredAt { get; private set; }
}
