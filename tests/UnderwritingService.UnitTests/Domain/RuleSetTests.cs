using FluentAssertions;
using UnderwritingService.Domain.Common;
using UnderwritingService.Domain.Rules;
using static UnderwritingService.UnitTests.Domain.TestData;

namespace UnderwritingService.UnitTests.Domain;

public class RuleSetTests
{
    private static readonly RuleDefinition AgeRule = new(null, "max_age", "Age", null, RuleType.MaximumAge, 1, new RuleParameters { MaxAge = 60 });

    [Fact]
    public void A_draft_is_activated_from_now_at_the_earliest_and_superseded_later()
    {
        var v1 = UnderwritingRuleSet.CreateDraft(Tenant, null, 1, "Default", null, [AgeRule], "admin", Now);
        v1.Rules.Single().Code.Should().Be("MAX_AGE");
        v1.Version.Should().Be("v1");

        v1.Activate(Now.AddDays(-10), Now);
        v1.EffectiveFrom.Should().Be(Now);
        v1.IsInForceAt(Now).Should().BeTrue();

        v1.Supersede(Now.AddDays(30));
        v1.IsInForceAt(Now.AddDays(29)).Should().BeTrue();
        v1.IsInForceAt(Now.AddDays(30)).Should().BeFalse();

        FluentActions.Invoking(() => v1.Activate(null, Now)).Should().Throw<DomainException>().Which.Code.Should().Be("rule_set.not_draft");
    }

    [Fact]
    public void Retired_rule_sets_are_not_in_force()
    {
        var productId = Guid.NewGuid();
        var ruleSet = UnderwritingRuleSet.CreateDraft(Tenant, productId, 3, "Health", null, [AgeRule], null, Now);
        ruleSet.Version.Should().Be($"{productId}/v3");
        ruleSet.Activate(null, Now);

        ruleSet.Retire(Now.AddHours(1));

        ruleSet.IsInForceAt(Now.AddHours(2)).Should().BeFalse();
        ruleSet.ToDefinition().Rules.Should().ContainSingle();
    }

    [Fact]
    public void Rules_are_validated()
    {
        var missingParameter = AgeRule with { Parameters = RuleParameters.Empty };
        var unknownItem = new RuleDefinition(null, "INFO", "Info", null, RuleType.RequiredInformation, 1,
            new RuleParameters { RequiredItems = ["BLOOD_TYPE"] });

        FluentActions.Invoking(() => UnderwritingRuleSet.CreateDraft(Tenant, null, 1, "x", null, [missingParameter], null, Now))
            .Should().Throw<DomainException>().WithMessage("*maxAge*");
        FluentActions.Invoking(() => UnderwritingRuleSet.CreateDraft(Tenant, null, 1, "x", null, [unknownItem], null, Now))
            .Should().Throw<DomainException>().WithMessage("*BLOOD_TYPE*");
        FluentActions.Invoking(() => UnderwritingRuleSet.CreateDraft(Tenant, null, 1, "x", null, [AgeRule, AgeRule with { Code = "MAX_AGE" }], null, Now))
            .Should().Throw<DomainException>().WithMessage("*unique*");
    }

    [Fact]
    public void Built_in_rules_are_valid()
    {
        foreach (var rule in DefaultRuleSet.Definition.Rules)
        {
            rule.Validate();
        }
    }
}
