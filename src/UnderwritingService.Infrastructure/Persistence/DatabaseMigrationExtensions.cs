using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace UnderwritingService.Infrastructure.Persistence;

public static class DatabaseMigrationExtensions
{
    /// <summary>Applies pending EF Core migrations; creates the database on first run.</summary>
    public static async Task MigrateUnderwritingDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UnderwritingDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }
}
