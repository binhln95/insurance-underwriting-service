using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using UnderwritingService.Application.Common.Behaviors;
using UnderwritingService.Application.Features.Cases.Common;
using UnderwritingService.Application.Features.RuleSets;

namespace UnderwritingService.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(config =>
        {
            config.RegisterServicesFromAssembly(assembly);

            // Order matters: outermost first.
            config.AddOpenBehavior(typeof(LoggingBehavior<,>));
            config.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        services.AddScoped<RuleSetProvider>();
        services.AddScoped<CaseAssessor>();
        services.AddScoped<CaseIntake>();

        return services;
    }
}
