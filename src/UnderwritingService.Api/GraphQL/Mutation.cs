using HotChocolate.Authorization;
using MediatR;
using UnderwritingService.Api.Auth;
using UnderwritingService.Api.GraphQL.Types;
using UnderwritingService.Application.Features.Cases;
using UnderwritingService.Application.Features.Cases.Common;
using UnderwritingService.Application.Features.RuleSets;

namespace UnderwritingService.Api.GraphQL;

/// <summary>Root mutation type. Resolvers stay thin: map the input to a MediatR command and send it.</summary>
public sealed class Mutation
{
    /// <summary>
    /// Submits a quotation's risk for underwriting and assesses it at once. Idempotent per idempotencyKey; completes the
    /// quotation's case if it was waiting for information; CONFLICT if another case is in progress.
    /// </summary>
    [Authorize(Policy = Permissions.CaseCreate)]
    public Task<UnderwritingCaseDto> SubmitUnderwritingRequest(
        SubmitUnderwritingRequestInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Runs the rules again on a REFERRED or PENDING_INFORMATION case, optionally with a new snapshot.</summary>
    [Authorize(Policy = Permissions.CaseAssess)]
    public Task<RiskAssessmentDto> ReassessUnderwritingCase(
        ReassessUnderwritingCaseInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Assigns a REFERRED case to an underwriter (the caller when underwriterId is omitted).</summary>
    [Authorize(Policy = Permissions.CaseAssign)]
    public Task<UnderwritingReferralDto> AssignUnderwriter(
        AssignUnderwriterInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>
    /// An underwriter decides a REFERRED case. Also needs underwriting:approve (APPROVED, APPROVED_WITH_CONDITIONS),
    /// underwriting:reject (DECLINED) or underwriting:request_information (MORE_INFORMATION_REQUIRED).
    /// </summary>
    [Authorize(Policy = Permissions.CaseReview)]
    public Task<UnderwritingDecisionDto> SubmitManualUnderwritingDecision(
        ManualUnderwritingDecisionInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Asks for more information on a REFERRED case; it waits in PENDING_INFORMATION until resubmitted.</summary>
    [Authorize(Policy = Permissions.CaseRequestInformation)]
    public Task<UnderwritingCaseDto> RequestAdditionalInformation(
        RequestAdditionalInformationInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Cancels an open case that is not being assessed.</summary>
    [Authorize(Policy = Permissions.CaseCancel)]
    public Task<UnderwritingCaseDto> CancelUnderwritingCase(
        Guid id, [Service] ISender sender, CancellationToken cancellationToken, string? reason = null) =>
        sender.Send(new CancelUnderwritingCaseCommand(id, reason), cancellationToken);

    /// <summary>Creates the next rule set version, as a DRAFT.</summary>
    [Authorize(Policy = Permissions.RuleManage)]
    public Task<RuleSetDto> CreateUnderwritingRuleSet(
        CreateUnderwritingRuleSetInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Puts a DRAFT rule set in force from effectiveFrom (default now, never in the past).</summary>
    [Authorize(Policy = Permissions.RuleManage)]
    public Task<RuleSetDto> ActivateUnderwritingRuleSet(
        Guid id, [Service] ISender sender, CancellationToken cancellationToken, DateTime? effectiveFrom = null) =>
        sender.Send(new ActivateUnderwritingRuleSetCommand(id, effectiveFrom), cancellationToken);

    [Authorize(Policy = Permissions.RuleManage)]
    public Task<RuleSetDto> RetireUnderwritingRuleSet(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new RetireUnderwritingRuleSetCommand(id), cancellationToken);
}
