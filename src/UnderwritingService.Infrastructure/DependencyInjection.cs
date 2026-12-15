using Amazon.SimpleNotificationService;
using Amazon.SQS;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Infrastructure.Messaging;
using UnderwritingService.Infrastructure.Persistence;
using UnderwritingService.Infrastructure.Persistence.Repositories;
using UnderwritingService.Infrastructure.Services;

namespace UnderwritingService.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "UnderwritingDb";

    /// <remarks>
    /// The host must also register <see cref="ITenantContext"/>, <see cref="ITenantScope"/> (one scoped instance for both)
    /// and <see cref="ICurrentUser"/>: the API reads them from the access token.
    /// </remarks>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IDateTimeProvider, DateTimeProvider>();
        services.AddScoped<ICorrelationContext, CorrelationContext>();

        // Read when the DbContext is first created, so tests and hosts can override configuration after registration.
        services.AddDbContext<UnderwritingDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
            options.UseUnderwritingDatabase(connectionString);
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<UnderwritingDbContext>());

        // One generic repository for every aggregate root.
        services.AddScoped(typeof(IRepository<,>), typeof(Repository<,>));
        services.AddScoped(typeof(IReadRepository<,>), typeof(Repository<,>));

        AddMessaging(services);
        return services;
    }

    /// <summary>Npgsql + snake_case naming, shared by the app, design-time tooling and tests.</summary>
    public static DbContextOptionsBuilder UseUnderwritingDatabase(this DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", UnderwritingDbContext.Schema))
            .UseSnakeCaseNamingConvention();

    private static void AddMessaging(IServiceCollection services)
    {
        services.AddOptions<MessagingOptions>().BindConfiguration(MessagingOptions.SectionName);

        // Credentials and region come from the SDK's default chain: the ECS task role on AWS, environment variables locally.
        services.AddSingleton<IAmazonSimpleNotificationService>(sp =>
        {
            var config = new AmazonSimpleNotificationServiceConfig();
            sp.GetRequiredService<IOptions<MessagingOptions>>().Value.Aws.Apply(config);
            return new AmazonSimpleNotificationServiceClient(config);
        });
        services.AddSingleton<IAmazonSQS>(sp =>
        {
            var config = new AmazonSQSConfig();
            sp.GetRequiredService<IOptions<MessagingOptions>>().Value.Aws.Apply(config);
            return new AmazonSQSClient(config);
        });

        services.AddSingleton<IEventPublisher>(sp =>
            string.IsNullOrWhiteSpace(sp.GetRequiredService<IOptions<MessagingOptions>>().Value.Sns.TopicArn)
                ? ActivatorUtilities.CreateInstance<LoggingEventPublisher>(sp)
                : ActivatorUtilities.CreateInstance<SnsEventPublisher>(sp));

        services.AddSingleton<IntegrationEventProcessor>();
        services.AddHostedService<OutboxPublisher>();
        services.AddHostedService<SqsInboxConsumer>();
    }
}
