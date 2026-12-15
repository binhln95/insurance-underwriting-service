using Microsoft.Extensions.Logging;
using UnderwritingService.Application.Common.Exceptions;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Application.Features.RuleSets;
using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Application.Features.Cases.Common;

/// <summary>Runs the rule engine on a case's current snapshot with the rule set in force, and records the result.</summary>
public sealed class CaseAssessor(RuleSetProvider ruleSets, IDateTimeProvider clock, ILogger<CaseAssessor> logger)
{
    public async Task<RiskAssessment> AssessAsync(UnderwritingCase underwritingCase, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var (ruleSet, _) = await ruleSets.GetInForceAsync(underwritingCase.ProductId, now, cancellationToken);
        var result = UnderwritingRuleEngine.Evaluate(ruleSet, underwritingCase.CurrentSnapshot.Data, DateOnly.FromDateTime(now));
        var assessment = underwritingCase.RecordAssessment(result, now);

        logger.LogInformation(
            "Case {CaseId} assessment #{Number} with rule set {RuleSetVersion}: {Outcome} (score {Score}, {RiskLevel}).",
            underwritingCase.Id, assessment.AssessmentNumber, assessment.RuleSetVersion, assessment.Outcome, assessment.RiskScore,
            assessment.RiskLevel);
        return assessment;
    }
}

/// <summary>What <see cref="CaseIntake"/> did with a submission.</summary>
public enum IntakeOutcome
{
    /// <summary>A new case (next attempt for the quotation) was opened and assessed.</summary>
    Created,

    /// <summary>The open case was waiting for information: it got the new snapshot and was assessed again.</summary>
    Resubmitted,

    /// <summary>The same request was seen before (idempotency key), or the quotation already has a case in progress.</summary>
    Existing,
}

/// <summary>
/// Receives an underwriting request, from the API or from Quotation's ApplicationSubmitted event, and applies the case
/// rules: one open case per quotation; a waiting case takes the new information; otherwise a new attempt is opened.
/// </summary>
public sealed class CaseIntake(
    IRepository<UnderwritingCase, UnderwritingCaseId> cases,
    CaseAssessor assessor,
    IDateTimeProvider clock)
{
    public sealed record Request(
        Guid TenantId,
        Guid QuotationId,
        Guid? ApplicationId,
        string? ApplicationNumber,
        Guid CustomerId,
        Guid ProductId,
        ApplicationSnapshot Snapshot,
        SubmissionChannel Channel,
        string? IdempotencyKey,
        string? ActorId);

    /// <param name="conflictIfInProgress">
    /// API: a second request while the quotation's case is being worked on is a conflict. Events: it is a duplicate to ignore.
    /// </param>
    public async Task<(UnderwritingCase Case, IntakeOutcome Outcome)> SubmitAsync(
        Request request, bool conflictIfInProgress, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey)
            && await cases.FirstOrDefaultAsync(new CaseByIdempotencyKeySpec(request.IdempotencyKey.Trim()), cancellationToken) is { } seen)
        {
            if (seen.QuotationId != request.QuotationId)
            {
                throw new ConflictException("underwriting.idempotency_key_reused",
                    "This idempotency key was already used for another quotation.");
            }

            return (seen, IntakeOutcome.Existing);
        }

        if (await cases.FirstOrDefaultAsync(new OpenCaseForQuotationSpec(request.QuotationId), cancellationToken) is { } open)
        {
            if (open.Status == UnderwritingCaseStatus.PendingInformation)
            {
                open.Resubmit(request.Snapshot, request.Channel, request.ActorId, clock.UtcNow);
                await assessor.AssessAsync(open, cancellationToken);
                return (open, IntakeOutcome.Resubmitted);
            }

            if (conflictIfInProgress)
            {
                throw new ConflictException("underwriting.case_already_open",
                    $"The quotation already has an underwriting case in progress ({open.Id}, {open.Status}).");
            }

            return (open, IntakeOutcome.Existing);
        }

        var attempt = await cases.CountAsync(new CasesForQuotationSpec(request.QuotationId), cancellationToken) + 1;
        var underwritingCase = UnderwritingCase.Submit(
            request.TenantId, request.QuotationId, request.ApplicationId, request.ApplicationNumber, request.CustomerId,
            request.ProductId, attempt, request.Snapshot, request.Channel, request.IdempotencyKey, request.ActorId, clock.UtcNow);
        cases.Add(underwritingCase);

        // Simple cases are assessed synchronously (business decision 9): the rules are local and fast.
        await assessor.AssessAsync(underwritingCase, cancellationToken);
        return (underwritingCase, IntakeOutcome.Created);
    }
}
