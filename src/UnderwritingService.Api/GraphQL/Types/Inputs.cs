using UnderwritingService.Application.Features.Cases;
using UnderwritingService.Application.Features.Cases.Common;
using UnderwritingService.Application.Features.RuleSets;
using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Api.GraphQL.Types;

/// <summary>Business document 9.3, with a typed snapshot instead of free JSON.</summary>
public sealed record SubmitUnderwritingRequestInput(
    Guid QuotationId,
    Guid CustomerId,
    Guid ProductId,
    ApplicationSnapshotInput ApplicationSnapshot,
    string IdempotencyKey,
    Guid? ApplicationId = null,
    string? ApplicationNumber = null)
{
    public SubmitUnderwritingRequestCommand ToCommand() =>
        new(QuotationId, CustomerId, ProductId, ApplicationSnapshot, IdempotencyKey, ApplicationId, ApplicationNumber);
}

public sealed record ReassessUnderwritingCaseInput(Guid UnderwritingCaseId, ApplicationSnapshotInput? ApplicationSnapshot = null)
{
    public ReassessUnderwritingCaseCommand ToCommand() => new(UnderwritingCaseId, ApplicationSnapshot);
}

public sealed record AssignUnderwriterInput(Guid UnderwritingCaseId, string? UnderwriterId = null)
{
    public AssignUnderwriterCommand ToCommand() => new(UnderwritingCaseId, UnderwriterId);
}

public sealed record ManualUnderwritingDecisionInput(
    Guid UnderwritingCaseId,
    DecisionType DecisionType,
    IReadOnlyList<string>? ReasonCodes = null,
    IReadOnlyList<ConditionInput>? Conditions = null,
    IReadOnlyList<string>? RequestedItems = null,
    string? Note = null)
{
    public SubmitManualUnderwritingDecisionCommand ToCommand() =>
        new(UnderwritingCaseId, DecisionType, ReasonCodes, Conditions, RequestedItems, Note);
}

public sealed record RequestAdditionalInformationInput(
    Guid UnderwritingCaseId, IReadOnlyList<string> RequestedItems, IReadOnlyList<string>? ReasonCodes = null, string? Note = null)
{
    public RequestAdditionalInformationCommand ToCommand() => new(UnderwritingCaseId, RequestedItems, ReasonCodes, Note);
}

public sealed record UnderwritingCaseFilterInput(
    UnderwritingCaseStatus? Status = null,
    Guid? QuotationId = null,
    Guid? ApplicationId = null,
    Guid? CustomerId = null,
    Guid? ProductId = null,
    string? AssignedUnderwriterId = null,
    bool? UnassignedOnly = null);

public sealed record PaginationInput(int Page = 1, int PageSize = 20);

public sealed record CreateUnderwritingRuleSetInput(string Name, IReadOnlyList<UnderwritingRuleInput> Rules, Guid? ProductId = null, string? Description = null)
{
    public CreateUnderwritingRuleSetCommand ToCommand() =>
        new(Name, Rules.Select(r => new RuleInput(r.Code, r.Name, r.RuleType, r.Priority, r.Parameters, r.Description, r.IsActive)).ToList(),
            ProductId, Description);
}

public sealed record UnderwritingRuleInput(
    string Code, string Name, RuleType RuleType, int Priority, RuleParameters Parameters, string? Description = null, bool IsActive = true);
