using System.Globalization;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using UnderwritingService.Application.Common.Exceptions;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Application.Features.Cases;
using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Common;
using UnderwritingService.Infrastructure.Persistence;
using UnderwritingService.Infrastructure.Persistence.Inbox;

namespace UnderwritingService.Infrastructure.Messaging;

/// <summary>An envelope received from another service (same shape as <see cref="Persistence.Outbox.EventEnvelope"/>).</summary>
public sealed record IncomingEvent(
    Guid EventId, string EventType, string? Source, Guid? TenantId, DateTime OccurredAt, string? CorrelationId, JsonElement Data)
{
    /// <summary>
    /// Reads an envelope from an SQS message body: the envelope itself (raw message delivery) or an SNS notification
    /// wrapping it. Throws <see cref="JsonException"/> on anything else.
    /// </summary>
    public static IncomingEvent Parse(string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.TryGetProperty("Type", out var type) && type.GetString() == "Notification" && root.TryGetProperty("Message", out var message))
        {
            return Parse(message.GetString() ?? throw new JsonException("SNS notification without a message."));
        }

        var eventId = Get(root, "eventId")?.GetGuid() ?? throw new JsonException("eventId is missing.");
        var eventType = Get(root, "eventType")?.GetString() ?? throw new JsonException("eventType is missing.");
        var tenant = Get(root, "tenantId") is { ValueKind: JsonValueKind.String } t ? t.GetGuid() : (Guid?)null;
        var occurredAt = Get(root, "occurredAt") is { ValueKind: JsonValueKind.String } o ? o.GetDateTime().ToUniversalTime() : DateTime.UtcNow;
        var data = Get(root, "data") is { ValueKind: JsonValueKind.Object } d ? d.Clone() : JsonDocument.Parse("{}").RootElement.Clone();

        return new IncomingEvent(eventId, eventType, Get(root, "source")?.GetString(), tenant, occurredAt, Get(root, "correlationId")?.GetString(), data);
    }

    public Guid? GuidField(string name) =>
        Get(Data, name) is { ValueKind: JsonValueKind.String } v && Guid.TryParse(v.GetString(), out var id) ? id : null;

    public Guid RequiredGuid(string name) =>
        GuidField(name) ?? throw new DomainException("event.invalid", $"{EventType} has no {name}.");

    public string? StringField(string name) => Get(Data, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    public decimal? DecimalField(string name) =>
        Get(Data, name) switch
        {
            { ValueKind: JsonValueKind.Number } n => n.GetDecimal(),
            { ValueKind: JsonValueKind.String } s when decimal.TryParse(s.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) => d,
            _ => null,
        };

    public int? IntField(string name) => Get(Data, name) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var i) ? i : null;

    public bool BoolField(string name) => Get(Data, name) is { ValueKind: JsonValueKind.True };

    public DateOnly? DateField(string name) =>
        StringField(name) is { } s && DateOnly.TryParse(s.Length > 10 ? s[..10] : s, CultureInfo.InvariantCulture, out var date) ? date : null;

    public IReadOnlyList<string> StringListField(string name) =>
        Get(Data, name) is { ValueKind: JsonValueKind.Array } array
            ? array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
            : [];

    private static JsonElement? Get(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.ValueKind == JsonValueKind.Null ? null : property.Value;
            }
        }

        return null;
    }
}

public enum ProcessingOutcome
{
    /// <summary>Applied.</summary>
    Processed,

    /// <summary>Not for this service, or already applied: nothing changed.</summary>
    Ignored,

    /// <summary>Seen before (same eventId): skipped.</summary>
    Duplicate,

    /// <summary>Could not be applied for a business reason (invalid data or transition). Retrying would not help.</summary>
    Rejected,
}

/// <summary>
/// Applies one consumed event exactly once per <c>eventId</c>: the effects and the <c>inbox_messages</c> row are saved in
/// one transaction, in the event's tenant scope, with its correlation id.
/// </summary>
/// <remarks>
/// <list type="table">
///   <item><term>ApplicationSubmitted</term><description>opens (and assesses) a case, or completes the one waiting for information</description></item>
///   <item><term>ApplicationWithdrawn</term><description>cancels the application's open case</description></item>
/// </list>
/// Any other type is recorded as ignored.
/// </remarks>
public sealed class IntegrationEventProcessor(IServiceScopeFactory scopeFactory, ILogger<IntegrationEventProcessor> logger)
{
    public const string ApplicationSubmitted = "ApplicationSubmitted";
    public const string ApplicationWithdrawn = "ApplicationWithdrawn";
    private const string InboxPrimaryKey = "pk_inbox_messages";

    /// <exception cref="JsonException">The body is not an event envelope (the message will end in the dead-letter queue).</exception>
    public async Task<ProcessingOutcome> ProcessAsync(string body, CancellationToken cancellationToken)
    {
        var incoming = IncomingEvent.Parse(body);

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<UnderwritingDbContext>();

        if (await db.InboxMessages.AnyAsync(m => m.Id == incoming.EventId, cancellationToken))
        {
            logger.LogInformation("Event {EventType} {EventId} already processed; skipped.", incoming.EventType, incoming.EventId);
            return ProcessingOutcome.Duplicate;
        }

        if (incoming.TenantId is { } tenantId)
        {
            services.GetRequiredService<ITenantScope>().Use(tenantId);
        }

        services.GetRequiredService<ICorrelationContext>().Set(incoming.CorrelationId ?? incoming.EventId.ToString(), incoming.EventId);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        ProcessingOutcome outcome;
        try
        {
            outcome = await DispatchAsync(incoming, services.GetRequiredService<ISender>(), cancellationToken);
        }
        catch (Exception ex) when (ex is DomainException or NotFoundException or ForbiddenException or ValidationException)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogWarning(ex, "Event {EventType} {EventId} could not be applied: {Reason}", incoming.EventType, incoming.EventId, ex.Message);
            return await RecordRejectedAsync(incoming, ex.Message, cancellationToken);
        }

        db.InboxMessages.Add(Record(incoming, outcome, error: null));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsInboxDuplicate(ex))
        {
            // Another consumer processed the same event at the same moment; its transaction won.
            return ProcessingOutcome.Duplicate;
        }

        logger.LogInformation("Event {EventType} {EventId} from {Source}: {Outcome}.", incoming.EventType, incoming.EventId, incoming.Source, outcome);
        return outcome;
    }

    private static async Task<ProcessingOutcome> DispatchAsync(IncomingEvent incoming, ISender sender, CancellationToken cancellationToken)
    {
        switch (incoming.EventType)
        {
            case ApplicationSubmitted:
            {
                RequireTenant(incoming);
                // The event has terms and references, no personal data: the snapshot has no per-insured details.
                var snapshot = new ApplicationSnapshot(
                    incoming.GuidField("productVersionId"),
                    incoming.GuidField("planId"),
                    incoming.StringField("currency"),
                    incoming.DecimalField("sumInsured"),
                    incoming.DecimalField("totalPremium"),
                    incoming.DateField("coverageStartDate"),
                    incoming.DateField("coverageEndDate"),
                    incoming.StringListField("coverageCodes"),
                    incoming.IntField("insuredPartyCount") ?? 0,
                    []);

                var applied = await sender.Send(new HandleApplicationSubmittedCommand(
                    incoming.RequiredGuid("applicationId"),
                    incoming.StringField("applicationNumber"),
                    incoming.RequiredGuid("quotationId"),
                    incoming.RequiredGuid("customerId"),
                    incoming.RequiredGuid("productId"),
                    snapshot,
                    incoming.BoolField("isResubmission")), cancellationToken);
                return applied ? ProcessingOutcome.Processed : ProcessingOutcome.Ignored;
            }

            case ApplicationWithdrawn:
            {
                RequireTenant(incoming);
                var applied = await sender.Send(new HandleApplicationWithdrawnCommand(incoming.RequiredGuid("applicationId")), cancellationToken);
                return applied ? ProcessingOutcome.Processed : ProcessingOutcome.Ignored;
            }

            default:
                return ProcessingOutcome.Ignored;
        }
    }

    private static void RequireTenant(IncomingEvent incoming)
    {
        if (incoming.TenantId is null)
        {
            throw new DomainException("event.invalid", $"{incoming.EventType} has no tenantId.");
        }
    }

    private async Task<ProcessingOutcome> RecordRejectedAsync(IncomingEvent incoming, string error, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UnderwritingDbContext>();
        db.InboxMessages.Add(Record(incoming, ProcessingOutcome.Rejected, error));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsInboxDuplicate(ex))
        {
            return ProcessingOutcome.Duplicate;
        }

        return ProcessingOutcome.Rejected;
    }

    private static InboxMessage Record(IncomingEvent incoming, ProcessingOutcome outcome, string? error) =>
        new()
        {
            Id = incoming.EventId,
            Type = incoming.EventType.Length > 200 ? incoming.EventType[..200] : incoming.EventType,
            Source = incoming.Source ?? "unknown",
            TenantId = incoming.TenantId,
            ReceivedAt = DateTime.UtcNow,
            Outcome = outcome.ToString().ToLowerInvariant(),
            Error = error is { Length: > 2000 } ? error[..2000] : error,
        };

    private static bool IsInboxDuplicate(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: InboxPrimaryKey };
}
