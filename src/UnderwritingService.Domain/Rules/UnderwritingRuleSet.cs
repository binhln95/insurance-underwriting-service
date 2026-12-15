using UnderwritingService.Domain.Common;

namespace UnderwritingService.Domain.Rules;

public readonly record struct UnderwritingRuleSetId(Guid Value)
{
    public static UnderwritingRuleSetId New() => new(Uuid7.NewGuid());

    public override string ToString() => Value.ToString();
}

public enum RuleSetStatus
{
    Draft,
    Active,
    Retired,
}

/// <summary>
/// A versioned set of underwriting rules for one product (or, without a product, the tenant's default) (business
/// document 6.4, table underwriting_rule_sets). Rules are fixed once the set leaves Draft: a change is a new version,
/// so every assessment that recorded this version stays explainable.
/// </summary>
public sealed class UnderwritingRuleSet : AggregateRoot<UnderwritingRuleSetId>
{
    public const int MaxRules = 100;

    private readonly List<UnderwritingRule> _rules = [];

    private UnderwritingRuleSet()
    {
    }

    private UnderwritingRuleSet(UnderwritingRuleSetId id) : base(id)
    {
    }

    public Guid TenantId { get; private set; }

    /// <summary><c>null</c>: the tenant's default for products without their own rule set.</summary>
    public Guid? ProductId { get; private set; }

    /// <summary>1, 2, 3... per tenant and product.</summary>
    public int VersionNumber { get; private set; }

    public string Name { get; private set; } = null!;

    public string? Description { get; private set; }

    public RuleSetStatus Status { get; private set; }

    public DateTime? EffectiveFrom { get; private set; }

    public DateTime? EffectiveTo { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public string? CreatedBy { get; private set; }

    public IReadOnlyList<UnderwritingRule> Rules => _rules.AsReadOnly();

    /// <summary>Recorded on each assessment, e.g. <c>v3</c> or, for a product, <c>&lt;product id&gt;/v3</c>.</summary>
    public string Version => ProductId is null ? $"v{VersionNumber}" : $"{ProductId}/v{VersionNumber}";

    public static UnderwritingRuleSet CreateDraft(
        Guid tenantId,
        Guid? productId,
        int versionNumber,
        string name,
        string? description,
        IReadOnlyList<RuleDefinition> rules,
        string? createdBy,
        DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        Guard.NotEmpty(tenantId, "rule_set.invalid", "Tenant");
        if (productId == Guid.Empty)
        {
            productId = null;
        }

        if (versionNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(versionNumber));
        }

        if (rules is null || rules.Count == 0)
        {
            throw new DomainException("rule_set.invalid", "A rule set needs at least one rule.");
        }

        if (rules.Count > MaxRules)
        {
            throw new DomainException("rule_set.invalid", $"A rule set holds at most {MaxRules} rules.");
        }

        var duplicates = rules.GroupBy(r => r.Code.Trim().ToUpperInvariant()).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0)
        {
            throw new DomainException("rule_set.invalid", $"Rule codes must be unique: {string.Join(", ", duplicates)}.");
        }

        var ruleSet = new UnderwritingRuleSet(UnderwritingRuleSetId.New())
        {
            TenantId = tenantId,
            ProductId = productId,
            VersionNumber = versionNumber,
            Name = Guard.NotEmpty(name, "rule_set.invalid", "Name", 200),
            Description = Guard.Optional(description, "rule_set.invalid", "Description", 2000),
            Status = RuleSetStatus.Draft,
            CreatedAt = utcNow,
            CreatedBy = Guard.Optional(createdBy, "rule_set.invalid", "Created by", 100),
        };

        foreach (var rule in rules)
        {
            rule.Validate();
            ruleSet._rules.Add(new UnderwritingRule(rule));
        }

        return ruleSet;
    }

    /// <summary>
    /// Puts a draft in force from <paramref name="effectiveFrom"/> (never in the past: earlier means now). The caller
    /// closes the version it replaces with <see cref="Supersede"/>.
    /// </summary>
    public void Activate(DateTime? effectiveFrom, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        if (Status != RuleSetStatus.Draft)
        {
            throw new DomainException("rule_set.not_draft", $"Only a draft rule set can be activated; this one is {Status}.");
        }

        var from = effectiveFrom is { } requested ? DateTime.SpecifyKind(requested, DateTimeKind.Utc) : utcNow;
        EffectiveFrom = from < utcNow ? utcNow : from;
        Status = RuleSetStatus.Active;
    }

    /// <summary>A newer version takes over at <paramref name="effectiveTo"/>; assessments before it still use this one.</summary>
    public void Supersede(DateTime effectiveTo)
    {
        if (Status != RuleSetStatus.Active)
        {
            return;
        }

        if (EffectiveTo is null || EffectiveTo > effectiveTo)
        {
            EffectiveTo = effectiveTo < EffectiveFrom ? EffectiveFrom : effectiveTo;
        }
    }

    /// <summary>Takes the rule set out of use at once (a draft is simply abandoned).</summary>
    public void Retire(DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        if (Status == RuleSetStatus.Retired)
        {
            throw new DomainException("rule_set.retired", "The rule set is already retired.");
        }

        if (Status == RuleSetStatus.Active && (EffectiveTo is null || EffectiveTo > utcNow))
        {
            EffectiveTo = EffectiveFrom > utcNow ? EffectiveFrom : utcNow;
        }

        Status = RuleSetStatus.Retired;
    }

    public bool IsInForceAt(DateTime at) =>
        Status == RuleSetStatus.Active && EffectiveFrom <= at && (EffectiveTo is null || at < EffectiveTo);

    public RuleSetDefinition ToDefinition() =>
        new(Id.Value, Version, _rules.Select(r => r.ToDefinition()).ToList());
}

/// <summary>One rule of a rule set (table underwriting_rules).</summary>
public sealed class UnderwritingRule : Entity<Guid>
{
    private UnderwritingRule()
    {
    }

    internal UnderwritingRule(RuleDefinition definition) : base(Uuid7.NewGuid())
    {
        Code = definition.Code.Trim().ToUpperInvariant();
        Name = definition.Name.Trim();
        Description = string.IsNullOrWhiteSpace(definition.Description) ? null : definition.Description.Trim();
        RuleType = definition.Type;
        Priority = definition.Priority;
        Definition = definition.Parameters;
        IsActive = definition.IsActive;
    }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string? Description { get; private set; }

    public RuleType RuleType { get; private set; }

    /// <summary>Lower runs first.</summary>
    public int Priority { get; private set; }

    /// <summary>The rule's parameters (column <c>rule_definition</c>).</summary>
    public RuleParameters Definition { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public RuleDefinition ToDefinition() => new(Id, Code, Name, Description, RuleType, Priority, Definition, IsActive);
}
