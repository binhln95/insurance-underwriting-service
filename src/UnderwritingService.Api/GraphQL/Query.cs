using HotChocolate.Authorization;
using MediatR;
using UnderwritingService.Api.Auth;
using UnderwritingService.Api.GraphQL.Types;
using UnderwritingService.Application.Common.Models;
using UnderwritingService.Application.Features.Cases;
using UnderwritingService.Application.Features.Cases.Common;
using UnderwritingService.Application.Features.RuleSets;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Api.GraphQL;

/// <summary>Root query type. Resolvers stay thin: map arguments to a MediatR request and send it.</summary>
public sealed class Query
{
    /// <summary>An underwriting case of the caller's tenant, or null.</summary>
    [Authorize(Policy = Permissions.CaseRead)]
    public Task<UnderwritingCaseDto?> UnderwritingCase(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetUnderwritingCaseQuery(id), cancellationToken);

    /// <summary>Cases, newest first. Filter by status, quotation, application, customer, product or the underwriter's work queue.</summary>
    [Authorize(Policy = Permissions.CaseRead)]
    public Task<PagedResult<UnderwritingCaseDto>> UnderwritingCases(
        [Service] ISender sender, CancellationToken cancellationToken, UnderwritingCaseFilterInput? filter = null, PaginationInput? pagination = null)
    {
        var f = filter ?? new UnderwritingCaseFilterInput();
        var p = pagination ?? new PaginationInput();
        return sender.Send(new ListUnderwritingCasesQuery(new CaseFilter(
            f.Status, f.QuotationId, f.ApplicationId, f.CustomerId, f.ProductId, f.AssignedUnderwriterId, f.UnassignedOnly, p.Page, p.PageSize)),
            cancellationToken);
    }

    [Authorize(Policy = Permissions.CaseRead)]
    public Task<RiskAssessmentDto?> RiskAssessment(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetRiskAssessmentQuery(id), cancellationToken);

    [Authorize(Policy = Permissions.CaseRead)]
    public Task<UnderwritingDecisionDto?> UnderwritingDecision(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetUnderwritingDecisionQuery(id), cancellationToken);

    [Authorize(Policy = Permissions.RuleRead)]
    public Task<RuleSetDto?> UnderwritingRuleSet(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetUnderwritingRuleSetQuery(id), cancellationToken);

    /// <summary>Rule set versions, newest first. With a productId, the tenant default is included unless includeTenantDefault is false.</summary>
    [Authorize(Policy = Permissions.RuleRead)]
    public Task<IReadOnlyList<RuleSetDto>> UnderwritingRuleSets(
        [Service] ISender sender, CancellationToken cancellationToken, Guid? productId = null, bool includeTenantDefault = true,
        RuleSetStatus? status = null) =>
        sender.Send(new ListUnderwritingRuleSetsQuery(productId, includeTenantDefault, status), cancellationToken);

    /// <summary>The rule set an assessment of this product would use now (possibly the built-in default).</summary>
    [Authorize(Policy = Permissions.RuleRead)]
    public Task<RuleSetDto> UnderwritingRuleSetInForce(Guid productId, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetUnderwritingRuleSetInForceQuery(productId), cancellationToken);
}
