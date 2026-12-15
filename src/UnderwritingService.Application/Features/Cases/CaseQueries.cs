using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Application.Common.Messaging;
using UnderwritingService.Application.Common.Models;
using UnderwritingService.Application.Features.Cases.Common;
using UnderwritingService.Domain.Cases;

namespace UnderwritingService.Application.Features.Cases;

/// <summary>A case of the caller's tenant, or null. A customer token only sees the customer's own cases.</summary>
public sealed record GetUnderwritingCaseQuery(Guid Id) : IQuery<UnderwritingCaseDto?>;

internal sealed class GetUnderwritingCaseHandler(IReadRepository<UnderwritingCase, UnderwritingCaseId> cases, ICurrentUser user)
    : IQueryHandler<GetUnderwritingCaseQuery, UnderwritingCaseDto?>
{
    public async Task<UnderwritingCaseDto?> Handle(GetUnderwritingCaseQuery request, CancellationToken cancellationToken) =>
        (await cases.FirstOrDefaultAsync(new CaseByIdSpec(new UnderwritingCaseId(request.Id), user.CustomerId), cancellationToken))?.ToDto();
}

public sealed record ListUnderwritingCasesQuery(CaseFilter Filter) : IQuery<PagedResult<UnderwritingCaseDto>>;

internal sealed class ListUnderwritingCasesHandler(IReadRepository<UnderwritingCase, UnderwritingCaseId> cases, ICurrentUser user)
    : IQueryHandler<ListUnderwritingCasesQuery, PagedResult<UnderwritingCaseDto>>
{
    public const int MaxPageSize = 100;

    public async Task<PagedResult<UnderwritingCaseDto>> Handle(ListUnderwritingCasesQuery request, CancellationToken cancellationToken)
    {
        var filter = request.Filter with
        {
            Page = Math.Max(1, request.Filter.Page),
            PageSize = Math.Clamp(request.Filter.PageSize, 1, MaxPageSize),
        };

        var total = await cases.CountAsync(new CaseSearchSpec(filter, user.CustomerId, paged: false), cancellationToken);
        var items = await cases.ListAsync(new CaseSearchSpec(filter, user.CustomerId, paged: true), cancellationToken);
        return new PagedResult<UnderwritingCaseDto>(items.Select(c => c.ToDto()).ToList(), filter.Page, filter.PageSize, total);
    }
}

public sealed record GetRiskAssessmentQuery(Guid Id) : IQuery<RiskAssessmentDto?>;

internal sealed class GetRiskAssessmentHandler(IReadRepository<UnderwritingCase, UnderwritingCaseId> cases, ICurrentUser user)
    : IQueryHandler<GetRiskAssessmentQuery, RiskAssessmentDto?>
{
    public async Task<RiskAssessmentDto?> Handle(GetRiskAssessmentQuery request, CancellationToken cancellationToken)
    {
        var underwritingCase = await cases.FirstOrDefaultAsync(new CaseWithAssessmentSpec(request.Id, user.CustomerId), cancellationToken);
        return underwritingCase?.Assessments.First(a => a.Id == request.Id).ToDto(underwritingCase.Id.Value);
    }
}

public sealed record GetUnderwritingDecisionQuery(Guid Id) : IQuery<UnderwritingDecisionDto?>;

internal sealed class GetUnderwritingDecisionHandler(IReadRepository<UnderwritingCase, UnderwritingCaseId> cases, ICurrentUser user)
    : IQueryHandler<GetUnderwritingDecisionQuery, UnderwritingDecisionDto?>
{
    public async Task<UnderwritingDecisionDto?> Handle(GetUnderwritingDecisionQuery request, CancellationToken cancellationToken)
    {
        var underwritingCase = await cases.FirstOrDefaultAsync(new CaseWithDecisionSpec(request.Id, user.CustomerId), cancellationToken);
        return underwritingCase?.Decisions.First(d => d.Id == request.Id).ToDto(underwritingCase.Id.Value);
    }
}
