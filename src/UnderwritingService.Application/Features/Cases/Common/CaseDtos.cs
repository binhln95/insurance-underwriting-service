using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Application.Features.Cases.Common;

public sealed record KeyValueDto(string Key, string Value);

public sealed record UnderwritingCaseDto(
    Guid Id,
    Guid TenantId,
    Guid QuotationId,
    Guid? ApplicationId,
    string? ApplicationNumber,
    Guid CustomerId,
    Guid ProductId,
    int AttemptNumber,
    UnderwritingCaseStatus Status,
    SubmissionChannel Channel,
    Guid? CurrentAssessmentId,
    Guid? CurrentDecisionId,
    DateTime SubmittedAt,
    DateTime? CompletedAt,
    string? CreatedBy,
    IReadOnlyList<CaseSnapshotDto> Snapshots,
    IReadOnlyList<RiskAssessmentDto> Assessments,
    IReadOnlyList<UnderwritingDecisionDto> Decisions,
    IReadOnlyList<UnderwritingReferralDto> Referrals,
    IReadOnlyList<CaseHistoryDto> History)
{
    public RiskAssessmentDto? CurrentAssessment => Assessments.FirstOrDefault(a => a.Id == CurrentAssessmentId);

    public UnderwritingDecisionDto? Decision => Decisions.FirstOrDefault(d => d.Id == CurrentDecisionId);

    /// <summary>The open referral, else the latest one.</summary>
    public UnderwritingReferralDto? Referral =>
        Referrals.FirstOrDefault(r => r.ReviewStatus is ReferralReviewStatus.PendingAssignment or ReferralReviewStatus.Assigned)
        ?? Referrals.LastOrDefault();

    public CaseSnapshotDto CurrentSnapshot => Snapshots[^1];
}

public sealed record CaseSnapshotDto(int Version, SubmissionChannel Channel, ApplicationSnapshot Data, string? ReceivedBy, DateTime ReceivedAt);

public sealed record RiskAssessmentDto(
    Guid Id,
    Guid UnderwritingCaseId,
    int AssessmentNumber,
    int SnapshotVersion,
    Guid? RuleSetId,
    string RuleSetVersion,
    decimal RiskScore,
    RiskLevel RiskLevel,
    AssessmentStatus Status,
    DecisionType Outcome,
    DateTime EvaluatedAt,
    DateTime? CompletedAt,
    IReadOnlyList<RuleResultDto> RuleResults);

public sealed record RuleResultDto(
    Guid Id,
    Guid? RuleId,
    string RuleCode,
    RuleType RuleType,
    string RuleVersion,
    RuleResult Result,
    string ResultCode,
    int Score,
    IReadOnlyList<KeyValueDto> Details,
    DateTime EvaluatedAt);

public sealed record UnderwritingDecisionDto(
    Guid Id,
    Guid UnderwritingCaseId,
    Guid? AssessmentId,
    DecisionType DecisionType,
    DecisionSource DecisionSource,
    string? DecidedBy,
    IReadOnlyList<string> ReasonCodes,
    IReadOnlyList<string> RequestedItems,
    string? Note,
    DateTime DecidedAt,
    IReadOnlyList<UnderwritingConditionDto> Conditions);

public sealed record UnderwritingConditionDto(Guid Id, ConditionType ConditionType, string Code, string Description, IReadOnlyList<KeyValueDto> Metadata);

public sealed record UnderwritingReferralDto(
    Guid Id,
    Guid UnderwritingCaseId,
    Guid? AssessmentId,
    string ReferralReason,
    IReadOnlyList<string> ReasonCodes,
    string? AssignedUnderwriterId,
    string? AssignedBy,
    ReferralReviewStatus ReviewStatus,
    DateTime ReferredAt,
    DateTime? AssignedAt,
    DateTime? CompletedAt);

public sealed record CaseHistoryDto(
    Guid Id, UnderwritingCaseStatus? FromStatus, UnderwritingCaseStatus ToStatus, string Action, string? ActorId, string? Note, DateTime OccurredAt);

public static class CaseMappings
{
    public static UnderwritingCaseDto ToDto(this UnderwritingCase c) => new(
        c.Id.Value,
        c.TenantId,
        c.QuotationId,
        c.ApplicationId,
        c.ApplicationNumber,
        c.CustomerId,
        c.ProductId,
        c.AttemptNumber,
        c.Status,
        c.Channel,
        c.CurrentAssessmentId,
        c.CurrentDecisionId,
        c.SubmittedAt,
        c.CompletedAt,
        c.CreatedBy,
        c.Snapshots.OrderBy(s => s.Version).Select(s => new CaseSnapshotDto(s.Version, s.Channel, s.Data, s.ReceivedBy, s.ReceivedAt)).ToList(),
        c.Assessments.OrderBy(a => a.AssessmentNumber).Select(a => a.ToDto(c.Id.Value)).ToList(),
        c.Decisions.OrderBy(d => d.DecidedAt).ThenBy(d => d.Id).Select(d => d.ToDto(c.Id.Value)).ToList(),
        c.Referrals.OrderBy(r => r.ReferredAt).ThenBy(r => r.Id).Select(r => r.ToDto(c.Id.Value)).ToList(),
        c.History.OrderBy(h => h.OccurredAt).ThenBy(h => h.Id)
            .Select(h => new CaseHistoryDto(h.Id, h.FromStatus, h.ToStatus, h.Action, h.ActorId, h.Note, h.OccurredAt)).ToList());

    public static RiskAssessmentDto ToDto(this RiskAssessment a, Guid caseId) => new(
        a.Id, caseId, a.AssessmentNumber, a.SnapshotVersion, a.RuleSetId, a.RuleSetVersion, a.RiskScore, a.RiskLevel, a.Status,
        a.Outcome, a.EvaluatedAt, a.CompletedAt,
        a.RuleResults.Select(r => new RuleResultDto(
            r.Id, r.RuleId, r.RuleCode, r.RuleType, r.RuleVersion, r.Result, r.ResultCode, r.Score, ToPairs(r.Details), r.EvaluatedAt)).ToList());

    public static UnderwritingDecisionDto ToDto(this UnderwritingDecision d, Guid caseId) => new(
        d.Id, caseId, d.AssessmentId, d.DecisionType, d.DecisionSource, d.DecidedBy, d.ReasonCodes, d.RequestedItems, d.Note, d.DecidedAt,
        d.Conditions.Select(c => new UnderwritingConditionDto(c.Id, c.ConditionType, c.Code, c.Description, ToPairs(c.Metadata))).ToList());

    public static UnderwritingReferralDto ToDto(this UnderwritingReferral r, Guid caseId) => new(
        r.Id, caseId, r.AssessmentId, r.ReferralReason, r.ReasonCodes, r.AssignedUnderwriterId, r.AssignedBy, r.ReviewStatus,
        r.ReferredAt, r.AssignedAt, r.CompletedAt);

    private static List<KeyValueDto> ToPairs(IReadOnlyDictionary<string, string> values) =>
        values.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new KeyValueDto(p.Key, p.Value)).ToList();
}
