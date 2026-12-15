using UnderwritingService.Domain.Common;

namespace UnderwritingService.Domain.Rules;

/// <summary>The kinds of rule the engine can execute. A rule set combines them with its own parameters.</summary>
public enum RuleType
{
    /// <summary>Refer when the snapshot has no per-insured risk details (e.g. a case created from an event).</summary>
    RiskDetailsPresent,

    /// <summary>Ask for missing facts (<see cref="RuleParameters.RequiredItems"/>) before deciding.</summary>
    RequiredInformation,

    /// <summary>Decline insureds older than <see cref="RuleParameters.MaxAge"/> at the coverage start.</summary>
    MaximumAge,

    /// <summary>Decline insureds younger than <see cref="RuleParameters.MinAge"/> at the coverage start.</summary>
    MinimumAge,

    /// <summary>Decline, refer or exclude declared medical conditions.</summary>
    MedicalCondition,

    /// <summary>Refer above the automatic approval limit, decline above the maximum.</summary>
    CoverageLimit,

    /// <summary>Premium loading (or referral) for smokers.</summary>
    Smoker,

    /// <summary>Refer or decline hazardous occupation classes.</summary>
    OccupationClass,

    /// <summary>Refer a body mass index outside a range.</summary>
    BodyMassIndex,

    /// <summary>Refer more insureds than <see cref="RuleParameters.MaxInsureds"/> on one application.</summary>
    InsuredCount,
}

/// <summary>What one rule concluded.</summary>
public enum RuleResult
{
    Pass,
    NotApplicable,
    Condition,
    Refer,
    MoreInformation,
    Decline,
}

/// <summary>Items <see cref="RuleType.RequiredInformation"/> can ask for.</summary>
public static class RequiredItems
{
    public const string DateOfBirth = "DATE_OF_BIRTH";
    public const string SmokerStatus = "SMOKER_STATUS";
    public const string OccupationClass = "OCCUPATION_CLASS";
    public const string MedicalDeclaration = "MEDICAL_DECLARATION";
    public const string HeightWeight = "HEIGHT_WEIGHT";
    public const string SumInsured = "SUM_INSURED";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string> { DateOfBirth, SmokerStatus, OccupationClass, MedicalDeclaration, HeightWeight, SumInsured };
}

/// <summary>
/// Parameters of a rule (stored as <c>rule_definition</c> jsonb). Which ones apply depends on the rule's
/// <see cref="RuleType"/>; the others stay <c>null</c>.
/// </summary>
public sealed record RuleParameters
{
    public int? MaxAge { get; init; }

    public int? MinAge { get; init; }

    public IReadOnlyList<string>? RequiredItems { get; init; }

    public IReadOnlyList<string>? DeclineConditions { get; init; }

    public IReadOnlyList<string>? ReferConditions { get; init; }

    public IReadOnlyList<string>? ExcludeConditions { get; init; }

    /// <summary>Refer a declared condition that is in none of the lists.</summary>
    public bool? ReferUnlistedConditions { get; init; }

    public decimal? AutoApprovalLimit { get; init; }

    public decimal? MaximumLimit { get; init; }

    /// <summary>Recommended extra premium in percent, e.g. 25.</summary>
    public decimal? LoadingPercent { get; init; }

    /// <summary>Smoker rule: refer smokers instead of (or as well as) loading them.</summary>
    public bool? ReferSmokers { get; init; }

    public int? ReferAboveClass { get; init; }

    public int? DeclineAboveClass { get; init; }

    public decimal? MinBmi { get; init; }

    public decimal? MaxBmi { get; init; }

    public int? MaxInsureds { get; init; }

    /// <summary>Risk score this rule adds when it does not pass. Default: by result (condition 15, refer 30, decline 100).</summary>
    public int? ScoreWeight { get; init; }

    public static RuleParameters Empty { get; } = new();
}

/// <summary>One rule as the engine executes it. <see cref="Id"/> is <c>null</c> for the built-in rule set.</summary>
public sealed record RuleDefinition(
    Guid? Id,
    string Code,
    string Name,
    string? Description,
    RuleType Type,
    int Priority,
    RuleParameters Parameters,
    bool IsActive = true)
{
    /// <summary>Checks that the parameters the rule type needs are present and consistent.</summary>
    public void Validate()
    {
        Guard.NotEmpty(Code, "rule.invalid", "Rule code", 50);
        Guard.NotEmpty(Name, "rule.invalid", "Rule name", 200);
        var p = Parameters ?? throw new DomainException("rule.invalid", $"Rule {Code} has no parameters.");

        void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new DomainException("rule.invalid", $"Rule {Code} ({Type}): {message}");
            }
        }

        if (p.ScoreWeight is { } weight)
        {
            Require(weight is >= 0 and <= 1000, "scoreWeight must be between 0 and 1000.");
        }

        switch (Type)
        {
            case RuleType.MaximumAge:
                Require(p.MaxAge is >= 0 and <= 130, "maxAge (0..130) is required.");
                break;
            case RuleType.MinimumAge:
                Require(p.MinAge is >= 0 and <= 130, "minAge (0..130) is required.");
                break;
            case RuleType.RequiredInformation:
                Require(p.RequiredItems is { Count: > 0 }, "requiredItems is required.");
                var unknown = p.RequiredItems!.Where(i => !RequiredItems.All.Contains(i.ToUpperInvariant())).ToList();
                Require(unknown.Count == 0, $"unknown required items {string.Join(", ", unknown)}; known: {string.Join(", ", RequiredItems.All)}.");
                break;
            case RuleType.MedicalCondition:
                Require(
                    (p.DeclineConditions?.Count ?? 0) + (p.ReferConditions?.Count ?? 0) + (p.ExcludeConditions?.Count ?? 0) > 0
                    || p.ReferUnlistedConditions == true,
                    "list at least one condition, or set referUnlistedConditions.");
                break;
            case RuleType.CoverageLimit:
                Require(p.AutoApprovalLimit is > 0 || p.MaximumLimit is > 0, "autoApprovalLimit or maximumLimit is required.");
                Require(p.AutoApprovalLimit is null || p.MaximumLimit is null || p.AutoApprovalLimit <= p.MaximumLimit,
                    "autoApprovalLimit cannot exceed maximumLimit.");
                break;
            case RuleType.Smoker:
                Require(p.LoadingPercent is > 0 and <= 500 || p.ReferSmokers == true, "loadingPercent (0..500] or referSmokers is required.");
                break;
            case RuleType.OccupationClass:
                Require(p.ReferAboveClass is >= 1 and <= 4 || p.DeclineAboveClass is >= 1 and <= 4,
                    "referAboveClass or declineAboveClass (1..4) is required.");
                break;
            case RuleType.BodyMassIndex:
                Require(p.MinBmi is > 0 || p.MaxBmi is > 0, "minBmi or maxBmi is required.");
                Require(p.MinBmi is null || p.MaxBmi is null || p.MinBmi < p.MaxBmi, "minBmi must be below maxBmi.");
                break;
            case RuleType.InsuredCount:
                Require(p.MaxInsureds is >= 1, "maxInsureds (>= 1) is required.");
                break;
            case RuleType.RiskDetailsPresent:
                break;
            default:
                throw new DomainException("rule.invalid", $"Unknown rule type {Type}.");
        }
    }
}

/// <summary>A versioned rule set as the engine executes it.</summary>
public sealed record RuleSetDefinition(Guid? RuleSetId, string Version, IReadOnlyList<RuleDefinition> Rules);
