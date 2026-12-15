using UnderwritingService.Domain.Cases;

namespace UnderwritingService.Domain.Rules;

/// <summary>A condition a rule recommends attaching to the approval.</summary>
public sealed record ConditionSpec(
    ConditionType Type,
    string Code,
    string Description,
    IReadOnlyDictionary<string, string> Metadata);

/// <summary>
/// What one rule concluded. <see cref="Details"/> holds input references and thresholds (e.g.
/// <c>insureds = self</c>, <c>maxAge = 65</c>), not the personal values themselves (business document 6.5).
/// </summary>
public sealed record RuleEvaluation(
    Guid? RuleId,
    string RuleCode,
    RuleType RuleType,
    RuleResult Result,
    string ResultCode,
    int Score,
    IReadOnlyDictionary<string, string> Details,
    IReadOnlyList<ConditionSpec> Conditions,
    IReadOnlyList<string> RequestedItems);

/// <summary>The outcome of running a rule set on a snapshot.</summary>
public sealed record AssessmentResult(
    Guid? RuleSetId,
    string RuleSetVersion,
    IReadOnlyList<RuleEvaluation> Evaluations,
    int RiskScore,
    RiskLevel RiskLevel,
    DecisionType Outcome,
    IReadOnlyList<string> ReasonCodes,
    IReadOnlyList<ConditionSpec> Conditions,
    IReadOnlyList<string> RequestedItems);
