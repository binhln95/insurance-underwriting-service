using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Application.Common.Specifications;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Application.Features.RuleSets;

internal sealed class RuleSetInForceSpec : Specification<UnderwritingRuleSet>
{
    public RuleSetInForceSpec(Guid? productId, DateTime at)
        : base(r => r.Status == RuleSetStatus.Active && r.EffectiveFrom <= at && (r.EffectiveTo == null || r.EffectiveTo > at))
    {
        if (productId is { } product)
        {
            Where(r => r.ProductId == product);
        }
        else
        {
            Where(r => r.ProductId == null);
        }

        AddOrderByDescending(r => r.EffectiveFrom);
        AddOrderByDescending(r => r.VersionNumber);
    }
}

internal sealed class RuleSetsInScopeSpec : Specification<UnderwritingRuleSet>
{
    public RuleSetsInScopeSpec(Guid? productId, RuleSetStatus? status = null)
    {
        if (productId is { } product)
        {
            Where(r => r.ProductId == product);
        }
        else
        {
            Where(r => r.ProductId == null);
        }

        if (status is { } s)
        {
            Where(r => r.Status == s);
        }

        AddOrderByDescending(r => r.VersionNumber);
    }
}

internal sealed class RuleSetSearchSpec : Specification<UnderwritingRuleSet>
{
    public RuleSetSearchSpec(Guid? productId, bool includeTenantDefault, RuleSetStatus? status)
    {
        if (productId is { } product)
        {
            if (includeTenantDefault)
            {
                Where(r => r.ProductId == product || r.ProductId == null);
            }
            else
            {
                Where(r => r.ProductId == product);
            }
        }

        if (status is { } s)
        {
            Where(r => r.Status == s);
        }

        AddOrderBy(r => r.ProductId);
        AddOrderByDescending(r => r.VersionNumber);
        ApplyNoTracking();
    }
}

/// <summary>
/// Finds the rule set an assessment uses (business document 6.4): the product's rule set in force, else the tenant's
/// default in force, else the built-in <see cref="DefaultRuleSet"/>. The assessment records the version it got.
/// </summary>
public sealed class RuleSetProvider(IReadRepository<UnderwritingRuleSet, UnderwritingRuleSetId> ruleSets)
{
    public async Task<(RuleSetDefinition Definition, UnderwritingRuleSet? Source)> GetInForceAsync(
        Guid productId, DateTime at, CancellationToken cancellationToken)
    {
        var ruleSet = await ruleSets.FirstOrDefaultAsync(new RuleSetInForceSpec(productId, at), cancellationToken)
                      ?? await ruleSets.FirstOrDefaultAsync(new RuleSetInForceSpec(null, at), cancellationToken);
        return ruleSet is null ? (DefaultRuleSet.Definition, null) : (ruleSet.ToDefinition(), ruleSet);
    }
}
