using UnderwritingService.Application.Common.Specifications;
using UnderwritingService.Domain.Cases;

namespace UnderwritingService.Application.Features.Cases.Common;

internal sealed class CaseByIdSpec : Specification<UnderwritingCase>
{
    public CaseByIdSpec(UnderwritingCaseId id, Guid? customerId) : base(c => c.Id == id)
    {
        if (customerId is { } customer)
        {
            Where(c => c.CustomerId == customer);
        }
    }
}

internal sealed class CaseByIdempotencyKeySpec(string key) : Specification<UnderwritingCase>(c => c.IdempotencyKey == key);

internal sealed class OpenCaseForQuotationSpec(Guid quotationId) : Specification<UnderwritingCase>(c =>
    c.QuotationId == quotationId
    && c.Status != UnderwritingCaseStatus.Completed
    && c.Status != UnderwritingCaseStatus.Cancelled);

internal sealed class OpenCaseForApplicationSpec(Guid applicationId) : Specification<UnderwritingCase>(c =>
    c.ApplicationId == applicationId
    && c.Status != UnderwritingCaseStatus.Completed
    && c.Status != UnderwritingCaseStatus.Cancelled);

internal sealed class CasesForQuotationSpec(Guid quotationId) : Specification<UnderwritingCase>(c => c.QuotationId == quotationId);

internal sealed class CaseWithAssessmentSpec : Specification<UnderwritingCase>
{
    public CaseWithAssessmentSpec(Guid assessmentId, Guid? customerId) : base(c => c.Assessments.Any(a => a.Id == assessmentId))
    {
        if (customerId is { } customer)
        {
            Where(c => c.CustomerId == customer);
        }
    }
}

internal sealed class CaseWithDecisionSpec : Specification<UnderwritingCase>
{
    public CaseWithDecisionSpec(Guid decisionId, Guid? customerId) : base(c => c.Decisions.Any(d => d.Id == decisionId))
    {
        if (customerId is { } customer)
        {
            Where(c => c.CustomerId == customer);
        }
    }
}

internal sealed class CaseSearchSpec : Specification<UnderwritingCase>
{
    public CaseSearchSpec(CaseFilter filter, Guid? customerId, bool paged)
    {
        var customer = customerId ?? filter.CustomerId;
        if (customer is { } c)
        {
            Where(x => x.CustomerId == c);
        }

        if (filter.Status is { } status)
        {
            Where(x => x.Status == status);
        }

        if (filter.QuotationId is { } quotation)
        {
            Where(x => x.QuotationId == quotation);
        }

        if (filter.ApplicationId is { } application)
        {
            Where(x => x.ApplicationId == application);
        }

        if (filter.ProductId is { } product)
        {
            Where(x => x.ProductId == product);
        }

        if (!string.IsNullOrWhiteSpace(filter.AssignedUnderwriterId))
        {
            var underwriter = filter.AssignedUnderwriterId.Trim();
            Where(x => x.Referrals.Any(r =>
                r.AssignedUnderwriterId == underwriter
                && (r.ReviewStatus == ReferralReviewStatus.PendingAssignment || r.ReviewStatus == ReferralReviewStatus.Assigned)));
        }

        if (filter.UnassignedOnly == true)
        {
            Where(x => x.Referrals.Any(r => r.ReviewStatus == ReferralReviewStatus.PendingAssignment));
        }

        AddOrderByDescending(x => x.SubmittedAt);
        AddOrderByDescending(x => x.Id);
        if (paged)
        {
            ApplyPaging(filter.Page, filter.PageSize);
        }

        ApplyNoTracking();
    }
}

/// <summary>Search criteria for underwriting cases; all optional, combined with AND.</summary>
public sealed record CaseFilter(
    UnderwritingCaseStatus? Status = null,
    Guid? QuotationId = null,
    Guid? ApplicationId = null,
    Guid? CustomerId = null,
    Guid? ProductId = null,
    string? AssignedUnderwriterId = null,
    bool? UnassignedOnly = null,
    int Page = 1,
    int PageSize = 20);
