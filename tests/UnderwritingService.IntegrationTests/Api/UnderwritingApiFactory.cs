using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Infrastructure.Messaging;
using UnderwritingService.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace UnderwritingService.IntegrationTests.Api;

/// <summary>
/// The real API (GraphQL, MediatR, EF Core, outbox, event processor) against a throwaway Postgres container.
/// Development authentication (every permission; X-Tenant-Id / X-User-Id / X-Customer-Id headers) stands in for Identity.
/// Background loops are off: tests call the event processor directly and read the outbox table.
/// </summary>
public sealed class UnderwritingApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly Guid DefaultTenant = Guid.Parse("00000000-0000-0000-0000-00000000d001");

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public TestClock Clock { get; } = new();

    public Task InitializeAsync() => _postgres.StartAsync();

    public new Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    internal GraphQLClient GraphQL(Guid? tenantId = null, Guid? userId = null, Guid? customerId = null) =>
        new(CreateClient(), null, customerId, tenantId, userId);

    public AsyncServiceScope Scope(Guid? tenantId = null)
    {
        var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantScope>().Use(tenantId ?? DefaultTenant);
        return scope;
    }

    public UnderwritingDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<UnderwritingDbContext>();

    public IntegrationEventProcessor EventProcessor => Services.GetRequiredService<IntegrationEventProcessor>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:UnderwritingDb", _postgres.GetConnectionString());
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
        builder.UseSetting("Auth:Disabled", "true");
        builder.UseSetting("Messaging:Sns:TopicArn", "");
        builder.UseSetting("Messaging:Sqs:QueueUrl", "");
        builder.UseSetting("Messaging:Outbox:Enabled", "false");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(Clock);
        });
    }
}

public sealed class TestClock : IDateTimeProvider
{
    public DateTime UtcNow { get; set; } = DateTime.UtcNow;
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<UnderwritingApiFactory>
{
    public const string Name = "api";
}
