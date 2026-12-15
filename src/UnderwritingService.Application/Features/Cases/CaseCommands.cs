using FluentValidation;
using UnderwritingService.Application.Common.Exceptions;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Application.Common.Messaging;
using UnderwritingService.Application.Common.Security;
using UnderwritingService.Application.Features.Cases.Common;
using UnderwritingService.Domain.Cases;

namespace UnderwritingService.Application.Features.Cases;

// ---- Submit ---------------------------------------------------------------------------------------------------

/// <summary>
/// Submits a quotation's risk for underwriting (business document 3.1 steps 3-10): opens a case (or completes the
/// one waiting for information), assesses it at once and returns it with its decision. Idempotent per key.
/// </summary>
public sealed record SubmitUnderwritingRequestCommand(
    Guid QuotationId,
    Guid CustomerId,
    Guid ProductId,
    ApplicationSnapshotInput ApplicationSnapshot,
    string IdempotencyKey,
    Guid? ApplicationId = null,
    string? ApplicationNumber = null) : ICommand<UnderwritingCaseDto>;

internal sealed class SubmitUnderwritingRequestValidator : AbstractValidator<SubmitUnderwritingRequestCommand>
{
    public SubmitUnderwritingRequestValidator()
    {
        RuleFor(c => c.QuotationId).NotEmpty();
        RuleFor(c => c.CustomerId).NotEmpty();
        RuleFor(c => c.ProductId).NotEmpty();
        RuleFor(c => c.IdempotencyKey).NotEmpty().MaximumLength(100);
        RuleFor(c => c.ApplicationNumber).MaximumLength(30);
        RuleFor(c => c.ApplicationSnapshot).NotNull();
        RuleForEach(c => c.ApplicationSnapshot.Insureds).ChildRules(i => i.RuleFor(x => x.Reference).NotEmpty().MaximumLength(50))
            .When(c => c.ApplicationSnapshot is not null);
    }
}

internal sealed class SubmitUnderwritingRequestHandler(
    CaseIntake intake,
    ITenantContext tenant,
    ICurrentUser user,
    IUnitOfWork unitOfWork)
    : ICommandHandler<SubmitUnderwritingRequestCommand, UnderwritingCaseDto>
{
    public async Task<UnderwritingCaseDto> Handle(SubmitUnderwritingRequestCommand request, CancellationToken cancellationToken)
    {
        var (underwritingCase, _) = await intake.SubmitAsync(new CaseIntake.Request(
            tenant.RequireTenantId(), request.QuotationId, request.ApplicationId, request.ApplicationNumber, request.CustomerId,
            request.ProductId, request.ApplicationSnapshot.ToDomain(), SubmissionChannel.Api, request.IdempotencyKey.Trim(),
            user.UserId), conflictIfInProgress: true, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return underwritingCase.ToDto();
    }
}

// ---- Reassess -------------------------------------------------------------------------------------------------

/// <summary>
/// Runs the rules again on a referred case or one waiting for information, optionally on a corrected or completed
/// snapshot (a new snapshot version; the old ones stay).
/// </summary>
public sealed record ReassessUnderwritingCaseCommand(Guid UnderwritingCaseId, ApplicationSnapshotInput? ApplicationSnapshot = null)
    : ICommand<RiskAssessmentDto>;

internal sealed class ReassessUnderwritingCaseHandler(
    IRepository<UnderwritingCase, UnderwritingCaseId> cases,
    CaseAssessor assessor,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<ReassessUnderwritingCaseCommand, RiskAssessmentDto>
{
    public async Task<RiskAssessmentDto> Handle(ReassessUnderwritingCaseCommand request, CancellationToken cancellationToken)
    {
        var underwritingCase = await cases.LoadAsync(request.UnderwritingCaseId, cancellationToken);
        underwritingCase.PrepareReassessment(request.ApplicationSnapshot?.ToDomain(), user.UserId, clock.UtcNow);
        var assessment = await assessor.AssessAsync(underwritingCase, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return assessment.ToDto(underwritingCase.Id.Value);
    }
}

// ---- Manual underwriting --------------------------------------------------------------------------------------

/// <summary>Assigns a referred case to an underwriter (the caller when none is given). Reassigning is allowed.</summary>
public sealed record AssignUnderwriterCommand(Guid UnderwritingCaseId, string? UnderwriterId = null) : ICommand<UnderwritingReferralDto>;

internal sealed class AssignUnderwriterHandler(
    IRepository<UnderwritingCase, UnderwritingCaseId> cases,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<AssignUnderwriterCommand, UnderwritingReferralDto>
{
    public async Task<UnderwritingReferralDto> Handle(AssignUnderwriterCommand request, CancellationToken cancellationToken)
    {
        var underwritingCase = await cases.LoadAsync(request.UnderwritingCaseId, cancellationToken);
        var underwriter = string.IsNullOrWhiteSpace(request.UnderwriterId)
            ? user.UserId ?? throw new ForbiddenException("AUTH_NOT_AUTHENTICATED", "Give an underwriterId: the caller has no user id.")
            : request.UnderwriterId;

        var referral = underwritingCase.AssignUnderwriter(underwriter, user.UserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return referral.ToDto(underwritingCase.Id.Value);
    }
}

/// <summary>
/// An underwriter's decision on a referred case (business document 3.3 scenario B). Each decision type needs its own
/// permission: approve (APPROVED, APPROVED_WITH_CONDITIONS), reject (DECLINED), request_information.
/// </summary>
public sealed record SubmitManualUnderwritingDecisionCommand(
    Guid UnderwritingCaseId,
    DecisionType DecisionType,
    IReadOnlyList<string>? ReasonCodes = null,
    IReadOnlyList<ConditionInput>? Conditions = null,
    IReadOnlyList<string>? RequestedItems = null,
    string? Note = null) : ICommand<UnderwritingDecisionDto>;

internal sealed class SubmitManualUnderwritingDecisionValidator : AbstractValidator<SubmitManualUnderwritingDecisionCommand>
{
    public SubmitManualUnderwritingDecisionValidator()
    {
        RuleFor(c => c.UnderwritingCaseId).NotEmpty();
        RuleFor(c => c.DecisionType).NotEqual(DecisionType.Referred).WithMessage("A manual decision cannot refer the case again.");
        RuleFor(c => c.Note).MaximumLength(2000);
        RuleForEach(c => c.ReasonCodes).NotEmpty().MaximumLength(100);
        RuleForEach(c => c.RequestedItems).NotEmpty().MaximumLength(200);
        RuleForEach(c => c.Conditions).ChildRules(c =>
        {
            c.RuleFor(x => x.Code).NotEmpty().MaximumLength(100);
            c.RuleFor(x => x.Description).NotEmpty().MaximumLength(1000);
        });
    }
}

internal sealed class SubmitManualUnderwritingDecisionHandler(
    IRepository<UnderwritingCase, UnderwritingCaseId> cases,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<SubmitManualUnderwritingDecisionCommand, UnderwritingDecisionDto>
{
    public async Task<UnderwritingDecisionDto> Handle(SubmitManualUnderwritingDecisionCommand request, CancellationToken cancellationToken)
    {
        ManualDecisions.RequirePermission(user, request.DecisionType);
        var underwritingCase = await cases.LoadAsync(request.UnderwritingCaseId, cancellationToken);

        var decision = underwritingCase.RecordManualDecision(
            request.DecisionType,
            request.ReasonCodes,
            request.Conditions?.Select(c => c.ToSpec()).ToList(),
            request.RequestedItems,
            request.Note,
            ManualDecisions.RequireUser(user),
            user.HasPermission(UnderwritingPermissions.CaseAssign),
            clock.UtcNow);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return decision.ToDto(underwritingCase.Id.Value);
    }
}

/// <summary>Asks the customer for more information on a referred case (business document 3.3 scenario C).</summary>
public sealed record RequestAdditionalInformationCommand(
    Guid UnderwritingCaseId, IReadOnlyList<string> RequestedItems, IReadOnlyList<string>? ReasonCodes = null, string? Note = null)
    : ICommand<UnderwritingCaseDto>;

internal sealed class RequestAdditionalInformationValidator : AbstractValidator<RequestAdditionalInformationCommand>
{
    public RequestAdditionalInformationValidator()
    {
        RuleFor(c => c.UnderwritingCaseId).NotEmpty();
        RuleFor(c => c.RequestedItems).NotEmpty();
        RuleForEach(c => c.RequestedItems).NotEmpty().MaximumLength(200);
        RuleFor(c => c.Note).MaximumLength(2000);
    }
}

internal sealed class RequestAdditionalInformationHandler(
    IRepository<UnderwritingCase, UnderwritingCaseId> cases,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<RequestAdditionalInformationCommand, UnderwritingCaseDto>
{
    public async Task<UnderwritingCaseDto> Handle(RequestAdditionalInformationCommand request, CancellationToken cancellationToken)
    {
        var underwritingCase = await cases.LoadAsync(request.UnderwritingCaseId, cancellationToken);
        underwritingCase.RecordManualDecision(
            DecisionType.MoreInformationRequired,
            request.ReasonCodes ?? ["ADDITIONAL_INFORMATION_REQUESTED"],
            null,
            request.RequestedItems,
            request.Note,
            ManualDecisions.RequireUser(user),
            user.HasPermission(UnderwritingPermissions.CaseAssign),
            clock.UtcNow);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return underwritingCase.ToDto();
    }
}

// ---- Cancel ---------------------------------------------------------------------------------------------------

public sealed record CancelUnderwritingCaseCommand(Guid UnderwritingCaseId, string? Reason = null) : ICommand<UnderwritingCaseDto>;

internal sealed class CancelUnderwritingCaseHandler(
    IRepository<UnderwritingCase, UnderwritingCaseId> cases,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<CancelUnderwritingCaseCommand, UnderwritingCaseDto>
{
    public async Task<UnderwritingCaseDto> Handle(CancelUnderwritingCaseCommand request, CancellationToken cancellationToken)
    {
        var underwritingCase = await cases.LoadAsync(request.UnderwritingCaseId, cancellationToken);
        underwritingCase.Cancel(request.Reason, user.UserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return underwritingCase.ToDto();
    }
}

// ---- Helpers --------------------------------------------------------------------------------------------------

internal static class ManualDecisions
{
    public static void RequirePermission(ICurrentUser user, DecisionType decisionType)
    {
        var permission = decisionType switch
        {
            DecisionType.Approved or DecisionType.ApprovedWithConditions => UnderwritingPermissions.CaseApprove,
            DecisionType.Declined => UnderwritingPermissions.CaseReject,
            DecisionType.MoreInformationRequired => UnderwritingPermissions.CaseRequestInformation,
            _ => null,
        };

        if (permission is not null && !user.HasPermission(permission))
        {
            throw new ForbiddenException("AUTH_NOT_AUTHORIZED", $"A {decisionType} decision requires the {permission} permission.");
        }
    }

    public static string RequireUser(ICurrentUser user) =>
        user.UserId ?? throw new ForbiddenException("AUTH_NOT_AUTHENTICATED", "Manual decisions need an identified underwriter.");
}

internal static class CaseRepositoryExtensions
{
    /// <summary>Loads a case of the caller's tenant (tracked, for a change) or throws <see cref="NotFoundException"/>.</summary>
    public static async Task<UnderwritingCase> LoadAsync(
        this IRepository<UnderwritingCase, UnderwritingCaseId> cases, Guid id, CancellationToken cancellationToken) =>
        await cases.GetByIdAsync(new UnderwritingCaseId(id), cancellationToken)
        ?? throw new NotFoundException("UnderwritingCase", id);
}
