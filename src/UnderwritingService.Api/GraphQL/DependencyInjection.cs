using UnderwritingService.Api.GraphQL.Errors;
using UnderwritingService.Api.GraphQL.Types;

namespace UnderwritingService.Api.GraphQL;

public static class DependencyInjection
{
    public static IServiceCollection AddGraphQLApi(this IServiceCollection services, IHostEnvironment environment)
    {
        services
            .AddGraphQLServer()
            // Apollo Federation v2 subgraph: the gateway (insurance-graphql-gateway) composes it into the supergraph.
            .AddApolloFederation()
            .AddQueryType<Query>()
            .AddMutationType<Mutation>()
            .AddType<UnderwritingCaseObjectType>()
            .AddType<CaseSnapshotObjectType>()
            .AddType<ApplicationSnapshotObjectType>()
            .AddType<InsuredRiskProfileObjectType>()
            .AddType<MedicalDeclarationObjectType>()
            .AddType<RiskAssessmentObjectType>()
            .AddType<RuleResultObjectType>()
            .AddType<UnderwritingDecisionObjectType>()
            .AddType<UnderwritingConditionObjectType>()
            .AddType<UnderwritingReferralObjectType>()
            .AddType<CaseHistoryObjectType>()
            .AddType<KeyValueObjectType>()
            .AddType<UnderwritingCasePageObjectType>()
            .AddType<UnderwritingRuleSetObjectType>()
            .AddType<UnderwritingRuleObjectType>()
            .AddType<RuleParametersObjectType>()
            .AddType<RuleParametersInputType>()
            .AddAuthorization()
            .AddErrorFilter<ApplicationErrorFilter>()
            .ModifyRequestOptions(options => options.IncludeExceptionDetails = environment.IsDevelopment());

        return services;
    }
}
