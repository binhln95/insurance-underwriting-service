using UnderwritingService.Domain.Common;
using UnderwritingService.Domain.Cases;

namespace UnderwritingService.Domain.Rules;

/// <summary>
/// Executes a rule set on an application snapshot (business document 6.3): every active rule runs in priority order,
/// its result is collected, and the results are combined into one recommended decision.
/// </summary>
/// <remarks>
/// Pure and deterministic: the same snapshot and rule set always give the same result, so a historical assessment can
/// be explained (and replayed) from its stored snapshot version and rule set version.
/// <para>Combination, most severe first: any Decline → Declined; any MoreInformation → MoreInformationRequired; any
/// Refer → Referred; any Condition → ApprovedWithConditions; otherwise Approved.</para>
/// </remarks>
public static class UnderwritingRuleEngine
{
    public const int ConditionScore = 15;
    public const int ReferScore = 30;
    public const int DeclineScore = 100;

    public static AssessmentResult Evaluate(RuleSetDefinition ruleSet, ApplicationSnapshot snapshot, DateOnly assessmentDate)
    {
        ArgumentNullException.ThrowIfNull(ruleSet);
        ArgumentNullException.ThrowIfNull(snapshot);

        // Ages are taken at the start of cover; without it, at the assessment date.
        var context = new RuleContext(snapshot, snapshot.CoverageStartDate ?? assessmentDate);

        var evaluations = ruleSet.Rules
            .Where(r => r.IsActive)
            .OrderBy(r => r.Priority)
            .ThenBy(r => r.Code, StringComparer.Ordinal)
            .Select(rule => Evaluate(rule, context))
            .ToList();

        var outcome = Combine(evaluations);
        var score = evaluations.Sum(e => e.Score);
        var level = outcome == DecisionType.Declined ? RiskLevel.VeryHigh : Classify(score);

        var decisive = evaluations.Where(e => e.Result is not (RuleResult.Pass or RuleResult.NotApplicable)).ToList();
        return new AssessmentResult(
            ruleSet.RuleSetId,
            ruleSet.Version,
            evaluations,
            score,
            level,
            outcome,
            decisive.Select(e => e.ResultCode).Distinct(StringComparer.Ordinal).ToList(),
            outcome == DecisionType.ApprovedWithConditions ? decisive.SelectMany(e => e.Conditions).ToList() : [],
            outcome == DecisionType.MoreInformationRequired
                ? decisive.SelectMany(e => e.RequestedItems).Distinct(StringComparer.Ordinal).ToList()
                : []);
    }

    /// <summary>Risk level from the total risk score: &lt;15 low, &lt;30 moderate, &lt;60 high, otherwise very high.</summary>
    public static RiskLevel Classify(int score) => score switch
    {
        < ConditionScore => RiskLevel.Low,
        < ReferScore => RiskLevel.Moderate,
        < 60 => RiskLevel.High,
        _ => RiskLevel.VeryHigh,
    };

    private static DecisionType Combine(IReadOnlyCollection<RuleEvaluation> evaluations)
    {
        bool Any(RuleResult result) => evaluations.Any(e => e.Result == result);

        if (Any(RuleResult.Decline))
        {
            return DecisionType.Declined;
        }

        if (Any(RuleResult.MoreInformation))
        {
            return DecisionType.MoreInformationRequired;
        }

        if (Any(RuleResult.Refer))
        {
            return DecisionType.Referred;
        }

        return Any(RuleResult.Condition) ? DecisionType.ApprovedWithConditions : DecisionType.Approved;
    }

    private static RuleEvaluation Evaluate(RuleDefinition rule, RuleContext context) => rule.Type switch
    {
        RuleType.RiskDetailsPresent => RiskDetailsPresent(rule, context),
        RuleType.RequiredInformation => RequiredInformation(rule, context),
        RuleType.MaximumAge => MaximumAge(rule, context),
        RuleType.MinimumAge => MinimumAge(rule, context),
        RuleType.MedicalCondition => MedicalCondition(rule, context),
        RuleType.CoverageLimit => CoverageLimit(rule, context),
        RuleType.Smoker => Smoker(rule, context),
        RuleType.OccupationClass => OccupationClass(rule, context),
        RuleType.BodyMassIndex => BodyMassIndex(rule, context),
        RuleType.InsuredCount => InsuredCount(rule, context),
        _ => throw new ArgumentOutOfRangeException(nameof(rule), rule.Type, "Unknown rule type."),
    };

    // ---- Rules ------------------------------------------------------------------------------------------------

    private static RuleEvaluation RiskDetailsPresent(RuleDefinition rule, RuleContext ctx) =>
        ctx.Snapshot.HasRiskDetails
            ? Pass(rule)
            : Result(rule, RuleResult.Refer, "RISK_DETAILS_UNAVAILABLE", new() { ["insuredPartyCount"] = ctx.Snapshot.InsuredPartyCount.ToString() });

    private static RuleEvaluation RequiredInformation(RuleDefinition rule, RuleContext ctx)
    {
        var required = (rule.Parameters.RequiredItems ?? []).Select(i => i.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
        var missing = new List<string>();

        if (required.Contains(RequiredItems.SumInsured) && ctx.Snapshot.SumInsured is null)
        {
            missing.Add(RequiredItems.SumInsured);
        }

        foreach (var insured in ctx.Snapshot.Insureds)
        {
            void Check(string item, bool present)
            {
                if (required.Contains(item) && !present)
                {
                    missing.Add($"{item}:{insured.Reference}");
                }
            }

            Check(RequiredItems.DateOfBirth, insured.DateOfBirth is not null);
            Check(RequiredItems.SmokerStatus, insured.Smoker is not null);
            Check(RequiredItems.OccupationClass, insured.OccupationClass is not null);
            Check(RequiredItems.MedicalDeclaration, insured.MedicalDeclaration is { Completed: true });
            Check(RequiredItems.HeightWeight, insured.HeightCm is not null && insured.WeightKg is not null);
        }

        if (!ctx.Snapshot.HasRiskDetails && missing.Count == 0)
        {
            return NotApplicable(rule, "NO_INSUREDS");
        }

        return missing.Count == 0
            ? Pass(rule)
            : Result(rule, RuleResult.MoreInformation, "INFORMATION_MISSING",
                new() { ["missing"] = string.Join(",", missing) }, requestedItems: missing);
    }

    private static RuleEvaluation MaximumAge(RuleDefinition rule, RuleContext ctx)
    {
        var max = rule.Parameters.MaxAge!.Value;
        return AgeRule(rule, ctx, age => age > max, "AGE_ABOVE_MAXIMUM", "maxAge", max);
    }

    private static RuleEvaluation MinimumAge(RuleDefinition rule, RuleContext ctx)
    {
        var min = rule.Parameters.MinAge!.Value;
        return AgeRule(rule, ctx, age => age < min, "AGE_BELOW_MINIMUM", "minAge", min);
    }

    private static RuleEvaluation AgeRule(RuleDefinition rule, RuleContext ctx, Func<int, bool> fails, string code, string name, int threshold)
    {
        var known = ctx.Snapshot.Insureds.Where(i => i.DateOfBirth is not null).ToList();
        if (known.Count == 0)
        {
            return NotApplicable(rule, "AGE_UNKNOWN");
        }

        var failing = known.Where(i => fails(ctx.AgeOf(i))).Select(i => i.Reference).ToList();
        return failing.Count == 0
            ? Pass(rule)
            : Result(rule, RuleResult.Decline, code, new()
            {
                ["insureds"] = string.Join(",", failing),
                [name] = threshold.ToString(),
                ["ageAt"] = ctx.AgeDate.ToString("yyyy-MM-dd"),
            });
    }

    private static RuleEvaluation MedicalCondition(RuleDefinition rule, RuleContext ctx)
    {
        var p = rule.Parameters;
        var decline = Set(p.DeclineConditions);
        var refer = Set(p.ReferConditions);
        var exclude = Set(p.ExcludeConditions);

        var declined = new List<string>();
        var referred = new List<string>();
        var conditions = new List<ConditionSpec>();
        var declarations = 0;

        foreach (var insured in ctx.Snapshot.Insureds)
        {
            if (insured.MedicalDeclaration is not { Completed: true } declaration)
            {
                continue;
            }

            declarations++;
            foreach (var condition in declaration.Conditions)
            {
                var reference = $"{condition}:{insured.Reference}";
                if (decline.Contains(condition))
                {
                    declined.Add(reference);
                }
                else if (refer.Contains(condition))
                {
                    referred.Add(reference);
                }
                else if (exclude.Contains(condition))
                {
                    conditions.Add(new ConditionSpec(
                        ConditionType.Exclusion,
                        $"EXCLUDE_{condition}",
                        $"Claims arising from {condition} are excluded for insured '{insured.Reference}'.",
                        new Dictionary<string, string> { ["condition"] = condition, ["insured"] = insured.Reference }));
                }
                else if (p.ReferUnlistedConditions == true)
                {
                    referred.Add(reference);
                }
            }
        }

        if (declarations == 0)
        {
            return NotApplicable(rule, "NO_MEDICAL_DECLARATION");
        }

        if (declined.Count > 0)
        {
            return Result(rule, RuleResult.Decline, "MEDICAL_CONDITION_UNINSURABLE", new() { ["conditions"] = string.Join(",", declined) });
        }

        if (referred.Count > 0)
        {
            return Result(rule, RuleResult.Refer, "MEDICAL_CONDITION_REVIEW", new() { ["conditions"] = string.Join(",", referred) });
        }

        return conditions.Count > 0
            ? Result(rule, RuleResult.Condition, "MEDICAL_CONDITION_EXCLUDED",
                new() { ["conditions"] = string.Join(",", conditions.Select(c => c.Metadata["condition"] + ":" + c.Metadata["insured"])) },
                conditions)
            : Pass(rule);
    }

    private static RuleEvaluation CoverageLimit(RuleDefinition rule, RuleContext ctx)
    {
        if (ctx.Snapshot.SumInsured is not { } sumInsured)
        {
            return NotApplicable(rule, "SUM_INSURED_UNKNOWN");
        }

        var p = rule.Parameters;
        if (p.MaximumLimit is { } max && sumInsured > max)
        {
            return Result(rule, RuleResult.Decline, "COVERAGE_ABOVE_MAXIMUM", new() { ["maximumLimit"] = max.ToString("0.##") });
        }

        if (p.AutoApprovalLimit is { } auto && sumInsured > auto)
        {
            return Result(rule, RuleResult.Refer, "COVERAGE_ABOVE_AUTO_LIMIT", new() { ["autoApprovalLimit"] = auto.ToString("0.##") });
        }

        return Pass(rule);
    }

    private static RuleEvaluation Smoker(RuleDefinition rule, RuleContext ctx)
    {
        var known = ctx.Snapshot.Insureds.Where(i => i.Smoker is not null).ToList();
        if (known.Count == 0)
        {
            return NotApplicable(rule, "SMOKER_STATUS_UNKNOWN");
        }

        var smokers = known.Where(i => i.Smoker == true).Select(i => i.Reference).ToList();
        if (smokers.Count == 0)
        {
            return Pass(rule);
        }

        var details = new Dictionary<string, string> { ["insureds"] = string.Join(",", smokers) };
        if (rule.Parameters.ReferSmokers == true)
        {
            return Result(rule, RuleResult.Refer, "SMOKER_REVIEW", details);
        }

        var loading = rule.Parameters.LoadingPercent!.Value;
        details["loadingPercent"] = loading.ToString("0.##");
        var conditions = smokers.Select(reference => new ConditionSpec(
                ConditionType.PremiumLoading,
                "SMOKER_LOADING",
                $"Premium loading of {loading:0.##}% for smoker '{reference}'.",
                new Dictionary<string, string> { ["loadingPercent"] = loading.ToString("0.##"), ["insured"] = reference }))
            .ToList();
        return Result(rule, RuleResult.Condition, "SMOKER_LOADING", details, conditions);
    }

    private static RuleEvaluation OccupationClass(RuleDefinition rule, RuleContext ctx)
    {
        var known = ctx.Snapshot.Insureds.Where(i => i.OccupationClass is not null).ToList();
        if (known.Count == 0)
        {
            return NotApplicable(rule, "OCCUPATION_UNKNOWN");
        }

        var p = rule.Parameters;
        var declined = p.DeclineAboveClass is { } d ? known.Where(i => i.OccupationClass > d).Select(i => i.Reference).ToList() : [];
        if (declined.Count > 0)
        {
            return Result(rule, RuleResult.Decline, "OCCUPATION_UNINSURABLE",
                new() { ["insureds"] = string.Join(",", declined), ["declineAboveClass"] = p.DeclineAboveClass!.Value.ToString() });
        }

        var referred = p.ReferAboveClass is { } r ? known.Where(i => i.OccupationClass > r).Select(i => i.Reference).ToList() : [];
        return referred.Count > 0
            ? Result(rule, RuleResult.Refer, "OCCUPATION_HAZARDOUS",
                new() { ["insureds"] = string.Join(",", referred), ["referAboveClass"] = p.ReferAboveClass!.Value.ToString() })
            : Pass(rule);
    }

    private static RuleEvaluation BodyMassIndex(RuleDefinition rule, RuleContext ctx)
    {
        var known = ctx.Snapshot.Insureds.Where(i => i.BodyMassIndex is not null).ToList();
        if (known.Count == 0)
        {
            return NotApplicable(rule, "BMI_UNKNOWN");
        }

        var p = rule.Parameters;
        var outside = known
            .Where(i => (p.MinBmi is { } min && i.BodyMassIndex < min) || (p.MaxBmi is { } max && i.BodyMassIndex > max))
            .Select(i => i.Reference)
            .ToList();
        return outside.Count == 0
            ? Pass(rule)
            : Result(rule, RuleResult.Refer, "BMI_OUT_OF_RANGE", new()
            {
                ["insureds"] = string.Join(",", outside),
                ["range"] = $"{p.MinBmi?.ToString("0.#") ?? "-"}..{p.MaxBmi?.ToString("0.#") ?? "-"}",
            });
    }

    private static RuleEvaluation InsuredCount(RuleDefinition rule, RuleContext ctx)
    {
        var max = rule.Parameters.MaxInsureds!.Value;
        return ctx.Snapshot.InsuredPartyCount > max
            ? Result(rule, RuleResult.Refer, "TOO_MANY_INSUREDS", new() { ["maxInsureds"] = max.ToString() })
            : Pass(rule);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private static HashSet<string> Set(IReadOnlyList<string>? codes) =>
        (codes ?? []).Select(c => c.Trim().ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);

    private static RuleEvaluation Pass(RuleDefinition rule) =>
        Result(rule, RuleResult.Pass, "PASS", []);

    private static RuleEvaluation NotApplicable(RuleDefinition rule, string code) =>
        Result(rule, RuleResult.NotApplicable, code, []);

    private static RuleEvaluation Result(
        RuleDefinition rule,
        RuleResult result,
        string code,
        Dictionary<string, string> details,
        IReadOnlyList<ConditionSpec>? conditions = null,
        IReadOnlyList<string>? requestedItems = null)
    {
        var defaultScore = result switch
        {
            RuleResult.Condition => ConditionScore,
            RuleResult.Refer => ReferScore,
            RuleResult.Decline => DeclineScore,
            _ => 0,
        };
        var score = defaultScore == 0 ? 0 : rule.Parameters.ScoreWeight ?? defaultScore;

        return new RuleEvaluation(rule.Id, rule.Code, rule.Type, result, code, score, details, conditions ?? [], requestedItems ?? []);
    }

    private sealed record RuleContext(ApplicationSnapshot Snapshot, DateOnly AgeDate)
    {
        public int AgeOf(InsuredRiskProfile insured) => Ages.LastBirthday(insured.DateOfBirth!.Value, AgeDate);
    }
}
