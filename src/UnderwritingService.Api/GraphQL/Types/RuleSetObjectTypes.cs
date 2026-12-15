using UnderwritingService.Api.Auth;
using UnderwritingService.Application.Features.RuleSets;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Api.GraphQL.Types;

public sealed class UnderwritingRuleSetObjectType : ObjectType<RuleSetDto>
{
    protected override void Configure(IObjectTypeDescriptor<RuleSetDto> descriptor)
    {
        descriptor.Name("UnderwritingRuleSet");
        descriptor.Description("A versioned set of underwriting rules for a product, or the tenant's default (productId null).");
        descriptor.Authorize(Permissions.RuleRead);
        descriptor.Field(r => r.Version).Description("Recorded on every assessment that used this rule set.");
        descriptor.Field(r => r.IsBuiltIn).Description("The built-in default (default-1), used when no rule set is in force.");
    }
}

public sealed class UnderwritingRuleObjectType : ObjectType<RuleDto>
{
    protected override void Configure(IObjectTypeDescriptor<RuleDto> descriptor)
    {
        descriptor.Name("UnderwritingRule");
        descriptor.Field(r => r.Priority).Description("Rules run in ascending priority.");
    }
}

public sealed class RuleParametersObjectType : ObjectType<RuleParameters>
{
    protected override void Configure(IObjectTypeDescriptor<RuleParameters> descriptor) => descriptor.Name("RuleParameters");
}

public sealed class RuleParametersInputType : InputObjectType<RuleParameters>
{
    protected override void Configure(IInputObjectTypeDescriptor<RuleParameters> descriptor)
    {
        descriptor.Name("RuleParametersInput");
        descriptor.Description("Parameters of a rule; set the ones its ruleType uses.");
    }
}
