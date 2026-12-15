using Microsoft.Extensions.Logging;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Application.Common.Messaging;
using UnderwritingService.Application.Features.Cases.Common;
using UnderwritingService.Domain.Cases;

namespace UnderwritingService.Application.Features.Cases;

/// <summary>
/// Quotation's <c>ApplicationSubmitted</c>: underwrite the application. The event carries references and terms only (no
/// personal or medical data), so the snapshot has no per-insured details and the default rules refer the case to an
/// underwriter, who reviews the application in Quotation (or completes the snapshot with reassessUnderwritingCase).
/// A resubmission completes the case that was waiting for information. Sent by the event consumer, in the event's
/// tenant scope; returns false when nothing changed (duplicate).
/// </summary>
public sealed record HandleApplicationSubmittedCommand(
    Guid ApplicationId,
    string? ApplicationNumber,
    Guid QuotationId,
    Guid CustomerId,
    Guid ProductId,
    ApplicationSnapshot Snapshot,
    bool IsResubmission) : ICommand<bool>;

internal sealed class HandleApplicationSubmittedHandler(
    CaseIntake intake,
    ITenantContext tenant,
    IUnitOfWork unitOfWork,
    ILogger<HandleApplicationSubmittedHandler> logger)
    : ICommandHandler<HandleApplicationSubmittedCommand, bool>
{
    public async Task<bool> Handle(HandleApplicationSubmittedCommand request, CancellationToken cancellationToken)
    {
        var (underwritingCase, outcome) = await intake.SubmitAsync(new CaseIntake.Request(
            tenant.RequireTenantId(), request.QuotationId, request.ApplicationId, request.ApplicationNumber, request.CustomerId,
            request.ProductId, request.Snapshot, SubmissionChannel.Event, IdempotencyKey: null, ActorId: null),
            conflictIfInProgress: false, cancellationToken);

        if (outcome == IntakeOutcome.Existing)
        {
            logger.LogInformation("Application {ApplicationId} already has case {CaseId} ({Status}); submission ignored.",
                request.ApplicationId, underwritingCase.Id, underwritingCase.Status);
            return false;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}

/// <summary>Quotation's <c>ApplicationWithdrawn</c>: cancels the application's open case, if any.</summary>
public sealed record HandleApplicationWithdrawnCommand(Guid ApplicationId) : ICommand<bool>;

internal sealed class HandleApplicationWithdrawnHandler(
    IRepository<UnderwritingCase, UnderwritingCaseId> cases,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<HandleApplicationWithdrawnCommand, bool>
{
    public async Task<bool> Handle(HandleApplicationWithdrawnCommand request, CancellationToken cancellationToken)
    {
        if (await cases.FirstOrDefaultAsync(new OpenCaseForApplicationSpec(request.ApplicationId), cancellationToken) is not { } open)
        {
            return false;
        }

        open.Cancel("APPLICATION_WITHDRAWN", null, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
