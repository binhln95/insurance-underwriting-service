using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Npgsql;
using UnderwritingService.Application.Common.Exceptions;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Common;
using UnderwritingService.Domain.Rules;
using UnderwritingService.Infrastructure.Persistence.Converters;
using UnderwritingService.Infrastructure.Persistence.Inbox;
using UnderwritingService.Infrastructure.Persistence.Outbox;

namespace UnderwritingService.Infrastructure.Persistence;

/// <summary>The service's own database (schema <c>underwriting</c>): cases, rule sets, outbox and inbox.</summary>
public sealed class UnderwritingDbContext(
    DbContextOptions<UnderwritingDbContext> options,
    IDateTimeProvider dateTimeProvider,
    ITenantContext tenantContext,
    ICorrelationContext correlation)
    : DbContext(options), IUnitOfWork
{
    public const string Schema = "underwriting";

    // Shadow properties added to every aggregate root: kept out of the domain model.
    public const string CreatedAt = nameof(CreatedAt);
    public const string UpdatedAt = nameof(UpdatedAt);
    public const string RowVersion = nameof(RowVersion);

    internal const string AttemptIndex = "ux_underwriting_cases_tenant_id_quotation_id_attempt_number";
    internal const string OpenCaseIndex = "ux_underwriting_cases_tenant_id_quotation_id_open";
    internal const string IdempotencyIndex = "ux_underwriting_cases_tenant_id_idempotency_key";
    internal const string RuleSetVersionIndex = "ux_underwriting_rule_sets_tenant_id_product_id_version_number";

    /// <summary>Unique indexes that back business rules, and the conflict each violation means.</summary>
    private static readonly Dictionary<string, (string Code, string Message)> UniqueRules = new()
    {
        [AttemptIndex] = ("underwriting.attempt_conflict", "Another underwriting attempt for this quotation was created at the same time. Retry."),
        [OpenCaseIndex] = ("underwriting.case_already_open", "The quotation already has an underwriting case in progress."),
        [IdempotencyIndex] = ("underwriting.duplicate_request", "A request with this idempotency key was just processed. Retry to get its case."),
        [RuleSetVersionIndex] = ("rule_set.version_taken", "Another rule set version was created at the same time. Retry."),
    };

    public DbSet<UnderwritingCase> Cases => Set<UnderwritingCase>();

    public DbSet<UnderwritingRuleSet> RuleSets => Set<UnderwritingRuleSet>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    /// <summary>Read by the tenant query filters, per query. <c>null</c> (no tenant) matches nothing.</summary>
    private Guid? CurrentTenantId => tenantContext.TenantId;

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        StampChangedAggregates(dateTimeProvider.UtcNow);
        MoveDomainEventsToOutbox();

        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
                                           {
                                               SqlState: PostgresErrorCodes.UniqueViolation,
                                               ConstraintName: { } constraint,
                                           }
                                           && UniqueRules.ContainsKey(constraint))
        {
            var rule = UniqueRules[((PostgresException)ex.InnerException).ConstraintName!];
            throw new ConflictException(rule.Code, rule.Message, ex);
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<UnderwritingCaseId>().HaveConversion<UnderwritingCaseIdConverter>();
        configurationBuilder.Properties<UnderwritingRuleSetId>().HaveConversion<UnderwritingRuleSetIdConverter>();

        Enum<UnderwritingCaseStatus>(configurationBuilder);
        Enum<DecisionType>(configurationBuilder);
        Enum<DecisionSource>(configurationBuilder);
        Enum<RiskLevel>(configurationBuilder);
        Enum<AssessmentStatus>(configurationBuilder);
        Enum<ReferralReviewStatus>(configurationBuilder);
        Enum<ConditionType>(configurationBuilder);
        Enum<SubmissionChannel>(configurationBuilder);
        Enum<RuleType>(configurationBuilder, 50);
        Enum<RuleResult>(configurationBuilder);
        Enum<RuleSetStatus>(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(UnderwritingDbContext).Assembly);

        modelBuilder.Entity<UnderwritingCase>().HasQueryFilter(c => c.TenantId == CurrentTenantId);
        modelBuilder.Entity<UnderwritingRuleSet>().HasQueryFilter(r => r.TenantId == CurrentTenantId);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(IAggregateRoot).IsAssignableFrom(t.ClrType))
                     .ToList())
        {
            var entity = modelBuilder.Entity(entityType.ClrType);
            entity.Ignore(nameof(IAggregateRoot.DomainEvents));
            entity.Property<DateTime>(UpdatedAt);
            entity.Property<long>(RowVersion).IsConcurrencyToken();
            if (entityType.ClrType != typeof(UnderwritingRuleSet))
            {
                entity.Property<DateTime>(CreatedAt);
            }
        }
    }

    private static void Enum<TEnum>(ModelConfigurationBuilder builder, int maxLength = 30)
        where TEnum : struct, System.Enum =>
        builder.Properties<TEnum>().HaveConversion<SnakeCaseEnumConverter<TEnum>>().HaveMaxLength(maxLength);

    /// <summary>
    /// Sets timestamps and bumps <c>row_version</c> for every aggregate that changed, including when only a child row
    /// changed (a new assessment or decision). The version is the optimistic-concurrency token of the whole aggregate:
    /// two underwriters deciding the same case at once cannot both succeed.
    /// </summary>
    private void StampChangedAggregates(DateTime utcNow)
    {
        var changedRoots = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var entry in ChangeTracker.Entries().ToList())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
            {
                continue;
            }

            if (FindAggregateRoot(entry) is { } root)
            {
                changedRoots.Add(root);
            }
        }

        foreach (var root in changedRoots)
        {
            var entry = Entry(root);
            var hasCreatedAt = entry.Metadata.FindProperty(CreatedAt)?.IsShadowProperty() == true;
            switch (entry.State)
            {
                case EntityState.Added:
                    if (hasCreatedAt)
                    {
                        entry.Property(CreatedAt).CurrentValue = utcNow;
                    }

                    entry.Property(UpdatedAt).CurrentValue = utcNow;
                    entry.Property(RowVersion).CurrentValue = 1L;
                    break;

                case EntityState.Modified or EntityState.Unchanged:
                    entry.Property(UpdatedAt).CurrentValue = utcNow;
                    entry.Property(RowVersion).CurrentValue = (long)entry.Property(RowVersion).OriginalValue! + 1;
                    break;
            }
        }
    }

    /// <summary>Walks up from a changed entry to the aggregate root that owns it.</summary>
    private object? FindAggregateRoot(EntityEntry entry)
    {
        if (entry.Entity is IAggregateRoot)
        {
            return entry.Entity;
        }

        foreach (var foreignKey in entry.Metadata.GetForeignKeys())
        {
            if (foreignKey.PrincipalToDependent is null)
            {
                continue;
            }

            var keyValues = foreignKey.Properties
                .Select(p => entry.State == EntityState.Deleted ? entry.Property(p.Name).OriginalValue : entry.Property(p.Name).CurrentValue)
                .ToArray();

            var owner = ChangeTracker.Entries()
                .FirstOrDefault(e => e.Metadata == foreignKey.PrincipalEntityType
                                     && foreignKey.PrincipalKey.Properties
                                         .Select(p => e.Property(p.Name).CurrentValue)
                                         .SequenceEqual(keyValues));

            if (owner is not null && FindAggregateRoot(owner) is { } root)
            {
                return root;
            }
        }

        return null;
    }

    /// <summary>
    /// Transactional outbox: every domain event becomes an outbox message, saved in the same transaction as the state
    /// change that raised it, with the current correlation and causation ids.
    /// </summary>
    private void MoveDomainEventsToOutbox()
    {
        var aggregates = ChangeTracker.Entries<IAggregateRoot>()
            .Select(e => e.Entity)
            .Where(a => a.DomainEvents.Count > 0)
            .ToList();

        foreach (var aggregate in aggregates)
        {
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                OutboxMessages.Add(new OutboxMessage
                {
                    Id = domainEvent.EventId,
                    Type = EventEnvelope.EventType(domainEvent),
                    Payload = EventEnvelope.Serialize(domainEvent, correlation.CorrelationId, correlation.CausationId),
                    OccurredAt = domainEvent.OccurredOnUtc,
                });
            }

            aggregate.ClearDomainEvents();
        }
    }
}
