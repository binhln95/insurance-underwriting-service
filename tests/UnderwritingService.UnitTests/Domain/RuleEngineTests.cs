using FluentAssertions;
using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Rules;
using static UnderwritingService.UnitTests.Domain.TestData;

namespace UnderwritingService.UnitTests.Domain;

/// <summary>The built-in rules (business document 6.2) through the engine.</summary>
public class RuleEngineTests
{
    private static AssessmentResult Evaluate(ApplicationSnapshot snapshot) =>
        UnderwritingRuleEngine.Evaluate(DefaultRuleSet.Definition, snapshot, DateOnly.FromDateTime(Now));

    [Fact]
    public void Standard_risk_is_approved_with_low_risk()
    {
        var result = Evaluate(Snapshot());

        result.Outcome.Should().Be(DecisionType.Approved);
        result.RiskLevel.Should().Be(RiskLevel.Low);
        result.RiskScore.Should().Be(0);
        result.RuleSetVersion.Should().Be(DefaultRuleSet.Version);
        result.Evaluations.Should().HaveCount(DefaultRuleSet.Definition.Rules.Count)
            .And.OnlyContain(e => e.Result == RuleResult.Pass || e.Result == RuleResult.NotApplicable);
    }

    [Fact]
    public void Age_above_maximum_is_declined()
    {
        var result = Evaluate(Snapshot(insureds: Insured(age: 66)));

        result.Outcome.Should().Be(DecisionType.Declined);
        result.RiskLevel.Should().Be(RiskLevel.VeryHigh);
        result.ReasonCodes.Should().Contain("AGE_ABOVE_MAXIMUM");
        var age = result.Evaluations.Single(e => e.RuleCode == "MAX_AGE");
        age.Details.Should().Contain("insureds", "self").And.Contain("maxAge", "65");
    }

    [Fact]
    public void Age_is_taken_at_the_start_of_cover()
    {
        // 65 on the day before cover starts, still 65 at the start: accepted.
        Evaluate(Snapshot(insureds: Insured(age: 65))).Outcome.Should().Be(DecisionType.Approved);
    }

    [Fact]
    public void High_risk_medical_condition_is_referred()
    {
        var result = Evaluate(Snapshot(insureds: Insured(medical: new MedicalDeclaration(true, ["diabetes"]))));

        result.Outcome.Should().Be(DecisionType.Referred);
        result.ReasonCodes.Should().Equal("MEDICAL_CONDITION_REVIEW");
        result.RiskLevel.Should().Be(RiskLevel.High);
    }

    [Fact]
    public void Minor_condition_and_smoking_give_an_approval_with_conditions()
    {
        var result = Evaluate(Snapshot(insureds: Insured(smoker: true, medical: new MedicalDeclaration(true, ["ASTHMA"]))));

        result.Outcome.Should().Be(DecisionType.ApprovedWithConditions);
        result.Conditions.Select(c => c.Type).Should().BeEquivalentTo([ConditionType.Exclusion, ConditionType.PremiumLoading]);
        result.Conditions.Single(c => c.Type == ConditionType.PremiumLoading).Metadata["loadingPercent"].Should().Be("25");
        result.RiskScore.Should().Be(30);
    }

    [Fact]
    public void Missing_medical_declaration_requires_more_information_per_insured()
    {
        var result = Evaluate(Snapshot(insureds:
        [
            Insured("self"),
            Insured("spouse", medical: new MedicalDeclaration(false, []), smoker: null),
        ]));

        result.Outcome.Should().Be(DecisionType.MoreInformationRequired);
        result.RequestedItems.Should().BeEquivalentTo(["SMOKER_STATUS:spouse", "MEDICAL_DECLARATION:spouse"]);
    }

    [Fact]
    public void Decline_wins_over_missing_information()
    {
        var result = Evaluate(Snapshot(insureds: Insured(age: 70, medical: new MedicalDeclaration(false, []))));

        result.Outcome.Should().Be(DecisionType.Declined);
        result.RequestedItems.Should().BeEmpty();
    }

    [Theory]
    [InlineData(500_000, DecisionType.Approved)]
    [InlineData(500_001, DecisionType.Referred)]
    [InlineData(5_000_001, DecisionType.Declined)]
    public void Coverage_limit(decimal sumInsured, DecisionType expected) =>
        Evaluate(Snapshot(sumInsured)).Outcome.Should().Be(expected);

    [Fact]
    public void Event_snapshot_without_risk_details_is_referred()
    {
        var result = Evaluate(EventSnapshot());

        result.Outcome.Should().Be(DecisionType.Referred);
        result.ReasonCodes.Should().Equal("RISK_DETAILS_UNAVAILABLE");
    }

    [Fact]
    public void Hazardous_occupation_and_extreme_bmi_are_referred()
    {
        Evaluate(Snapshot(insureds: Insured(occupationClass: 4))).ReasonCodes.Should().Equal("OCCUPATION_HAZARDOUS");
        Evaluate(Snapshot(insureds: Insured(heightCm: 160, weightKg: 120))).ReasonCodes.Should().Equal("BMI_OUT_OF_RANGE");
    }

    [Fact]
    public void Inactive_rules_are_skipped_and_score_weight_overrides_the_default()
    {
        var ruleSet = new RuleSetDefinition(Guid.NewGuid(), "v7",
        [
            new(Guid.NewGuid(), "AGE", "Age", null, RuleType.MaximumAge, 1, new RuleParameters { MaxAge = 30 }, IsActive: false),
            new(Guid.NewGuid(), "SMOKER", "Smoker", null, RuleType.Smoker, 2, new RuleParameters { ReferSmokers = true, ScoreWeight = 45 }),
        ]);

        var result = UnderwritingRuleEngine.Evaluate(ruleSet, Snapshot(insureds: Insured(age: 50, smoker: true)), DateOnly.FromDateTime(Now));

        result.Evaluations.Should().ContainSingle();
        result.Outcome.Should().Be(DecisionType.Referred);
        result.RiskScore.Should().Be(45);
        result.RiskLevel.Should().Be(RiskLevel.High);
        result.RuleSetVersion.Should().Be("v7");
    }

    [Fact]
    public void Same_input_gives_the_same_result()
    {
        var snapshot = Snapshot(insureds: Insured(smoker: true));
        Evaluate(snapshot).Should().BeEquivalentTo(Evaluate(snapshot));
    }
}
