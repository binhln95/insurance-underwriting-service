using FluentValidation;
using UnderwritingService.Application.Common.Exceptions;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Application.Common.Messaging;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Application.Features.RuleSets;

public sealed record RuleSetDto(
    Guid? Id,
    Guid? ProductId,
    string Version,
    int VersionNumber,
    string Name,
    string? Description,
    RuleSetStatus Status,
    DateTime? EffectiveFrom,
    DateTime? EffectiveTo,
    DateTime? CreatedAt,
    string? CreatedBy,
    bool IsBuiltIn,
    IReadOnlyList<RuleDto> Rules);

public sealed record RuleDto(Guid? Id, string Code, string Name, string? Description, RuleType RuleType, int Priority, RuleParameters Parameters, bool IsActive);

public sealed record RuleInput(
    string Code, string Name, RuleType RuleType, int Priority, RuleParameters Parameters, string? Description = null, bool IsActive = true)
{
    public RuleDefinition ToDefinition() => new(null, Code, Name, Description, RuleType, Priority, Parameters ?? RuleParameters.Empty, IsActive);
}

internal static class RuleSetMappings
{
    public static RuleSetDto ToDto(this UnderwritingRuleSet r) => new(
        r.Id.Value, r.ProductId, r.Version, r.VersionNumber, r.Name, r.Description, r.Status, r.EffectiveFrom, r.EffectiveTo,
        r.CreatedAt, r.CreatedBy, false,
        r.Rules.OrderBy(x => x.Priority).ThenBy(x => x.Code)
            .Select(x => new RuleDto(x.Id, x.Code, x.Name, x.Description, x.RuleType, x.Priority, x.Definition, x.IsActive)).ToList());

    public static RuleSetDto BuiltIn() => new(
        null, null, DefaultRuleSet.Version, 0, "Built-in default rules", "Used when no rule set is in force.", RuleSetStatus.Active,
        null, null, null, null, true,
        DefaultRuleSet.Definition.Rules
            .Select(x => new RuleDto(null, x.Code, x.Name, x.Description, x.Type, x.Priority, x.Parameters, x.IsActive)).ToList());
}

// ---- Commands -------------------------------------------------------------------------------------------------

/// <summary>Creates the next rule set version (a draft) for a product, or for the tenant's default without a product.</summary>
public sealed record CreateUnderwritingRuleSetCommand(
    string Name, IReadOnlyList<RuleInput> Rules, Guid? ProductId = null, string? Description = null) : ICommand<RuleSetDto>;

internal sealed class CreateUnderwritingRuleSetValidator : AbstractValidator<CreateUnderwritingRuleSetCommand>
{
    public CreateUnderwritingRuleSetValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(200);
        RuleFor(c => c.Description).MaximumLength(2000);
        RuleFor(c => c.Rules).NotEmpty();
        RuleForEach(c => c.Rules).ChildRules(r =>
        {
            r.RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
            r.RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
            r.RuleFor(x => x.RuleType).IsInEnum();
        });
    }
}

internal sealed class CreateUnderwritingRuleSetHandler(
    IRepository<UnderwritingRuleSet, UnderwritingRuleSetId> ruleSets,
    ITenantContext tenant,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<CreateUnderwritingRuleSetCommand, RuleSetDto>
{
    public async Task<RuleSetDto> Handle(CreateUnderwritingRuleSetCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var productId = request.ProductId == Guid.Empty ? null : request.ProductId;
        var version = await ruleSets.CountAsync(new RuleSetsInScopeSpec(productId), cancellationToken) + 1;

        var ruleSet = UnderwritingRuleSet.CreateDraft(
            tenantId, productId, version, request.Name, request.Description,
            request.Rules.Select(r => r.ToDefinition()).ToList(), user.UserId, clock.UtcNow);
        ruleSets.Add(ruleSet);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ruleSet.ToDto();
    }
}

/// <summary>
/// Puts a draft in force from <c>effectiveFrom</c> (default now; never back-dated). The version in force before it is
/// closed at that moment, so assessments until then keep using it.
/// </summary>
public sealed record ActivateUnderwritingRuleSetCommand(Guid Id, DateTime? EffectiveFrom = null) : ICommand<RuleSetDto>;

internal sealed class ActivateUnderwritingRuleSetHandler(
    IRepository<UnderwritingRuleSet, UnderwritingRuleSetId> ruleSets,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<ActivateUnderwritingRuleSetCommand, RuleSetDto>
{
    public async Task<RuleSetDto> Handle(ActivateUnderwritingRuleSetCommand request, CancellationToken cancellationToken)
    {
        var ruleSet = await ruleSets.GetByIdAsync(new UnderwritingRuleSetId(request.Id), cancellationToken)
                      ?? throw new NotFoundException("UnderwritingRuleSet", request.Id);
        ruleSet.Activate(request.EffectiveFrom?.ToUniversalTime(), clock.UtcNow);

        var from = ruleSet.EffectiveFrom!.Value;
        foreach (var previous in await ruleSets.ListAsync(new RuleSetsInScopeSpec(ruleSet.ProductId, RuleSetStatus.Active), cancellationToken))
        {
            if (previous.Id != ruleSet.Id && previous.EffectiveFrom < from)
            {
                previous.Supersede(from);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ruleSet.ToDto();
    }
}

public sealed record RetireUnderwritingRuleSetCommand(Guid Id) : ICommand<RuleSetDto>;

internal sealed class RetireUnderwritingRuleSetHandler(
    IRepository<UnderwritingRuleSet, UnderwritingRuleSetId> ruleSets,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<RetireUnderwritingRuleSetCommand, RuleSetDto>
{
    public async Task<RuleSetDto> Handle(RetireUnderwritingRuleSetCommand request, CancellationToken cancellationToken)
    {
        var ruleSet = await ruleSets.GetByIdAsync(new UnderwritingRuleSetId(request.Id), cancellationToken)
                      ?? throw new NotFoundException("UnderwritingRuleSet", request.Id);
        ruleSet.Retire(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ruleSet.ToDto();
    }
}

// ---- Queries --------------------------------------------------------------------------------------------------

public sealed record GetUnderwritingRuleSetQuery(Guid Id) : IQuery<RuleSetDto?>;

internal sealed class GetUnderwritingRuleSetHandler(IReadRepository<UnderwritingRuleSet, UnderwritingRuleSetId> ruleSets)
    : IQueryHandler<GetUnderwritingRuleSetQuery, RuleSetDto?>
{
    public async Task<RuleSetDto?> Handle(GetUnderwritingRuleSetQuery request, CancellationToken cancellationToken) =>
        (await ruleSets.GetByIdAsync(new UnderwritingRuleSetId(request.Id), cancellationToken))?.ToDto();
}

/// <summary>Rule sets of the tenant, newest version first; filtered by product (with or without the tenant default) and status.</summary>
public sealed record ListUnderwritingRuleSetsQuery(Guid? ProductId = null, bool IncludeTenantDefault = true, RuleSetStatus? Status = null)
    : IQuery<IReadOnlyList<RuleSetDto>>;

internal sealed class ListUnderwritingRuleSetsHandler(IReadRepository<UnderwritingRuleSet, UnderwritingRuleSetId> ruleSets)
    : IQueryHandler<ListUnderwritingRuleSetsQuery, IReadOnlyList<RuleSetDto>>
{
    public async Task<IReadOnlyList<RuleSetDto>> Handle(ListUnderwritingRuleSetsQuery request, CancellationToken cancellationToken) =>
        (await ruleSets.ListAsync(new RuleSetSearchSpec(request.ProductId, request.IncludeTenantDefault, request.Status), cancellationToken))
        .Select(r => r.ToDto())
        .ToList();
}

/// <summary>The rule set an assessment of the product would use now, including the built-in default.</summary>
public sealed record GetUnderwritingRuleSetInForceQuery(Guid ProductId) : IQuery<RuleSetDto>;

internal sealed class GetUnderwritingRuleSetInForceHandler(RuleSetProvider provider, IDateTimeProvider clock)
    : IQueryHandler<GetUnderwritingRuleSetInForceQuery, RuleSetDto>
{
    public async Task<RuleSetDto> Handle(GetUnderwritingRuleSetInForceQuery request, CancellationToken cancellationToken)
    {
        var (_, source) = await provider.GetInForceAsync(request.ProductId, clock.UtcNow, cancellationToken);
        return source?.ToDto() ?? RuleSetMappings.BuiltIn();
    }
}
