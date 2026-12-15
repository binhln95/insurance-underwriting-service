using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using UnderwritingService.Domain.Common;

namespace UnderwritingService.Infrastructure.Persistence.Outbox;

/// <summary>
/// The published form of an integration event (contract version <see cref="SchemaVersion"/>), shared by every
/// service of the platform:
/// <code>
/// { "eventId": "...", "eventType": "UnderwritingApproved", "schemaVersion": 1, "occurredAt": "2026-12-14T10:00:00Z",
///   "source": "underwriting", "tenantId": "...", "correlationId": "...", "causationId": null,
///   "data": { "underwritingCaseId": "...", "applicationId": "...", "decisionType": "APPROVED", ... } }
/// </code>
/// <c>data</c> holds the event's own fields (ids, numbers, amounts, enum names as strings). Free-text reasons are left
/// out: they may contain personal details and stay in the status history.
/// </summary>
public static class EventEnvelope
{
    public const int SchemaVersion = 1;
    public const string Source = "underwriting";

    private static readonly HashSet<string> EnvelopeFields = ["eventId", "occurredOnUtc", "tenantId"];

    private static readonly HashSet<string> FreeTextFields = ["reason", "note"];

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper) },
    };

    /// <summary><c>UnderwritingApprovedDomainEvent</c> → <c>UnderwritingApproved</c>.</summary>
    public static string EventType(IDomainEvent domainEvent)
    {
        const string suffix = "DomainEvent";
        var name = domainEvent.GetType().Name;
        return name.EndsWith(suffix, StringComparison.Ordinal) ? name[..^suffix.Length] : name;
    }

    public static JsonObject Data(IDomainEvent domainEvent)
    {
        var data = JsonSerializer.SerializeToNode(domainEvent, domainEvent.GetType(), JsonOptions)!.AsObject();
        foreach (var key in data.Select(p => p.Key).ToList())
        {
            if (EnvelopeFields.Contains(key) || FreeTextFields.Contains(key))
            {
                data.Remove(key);
            }
        }

        return data;
    }

    public static string Serialize(IDomainEvent domainEvent, string? correlationId, Guid? causationId) =>
        new JsonObject
        {
            ["eventId"] = domainEvent.EventId,
            ["eventType"] = EventType(domainEvent),
            ["schemaVersion"] = SchemaVersion,
            ["occurredAt"] = domainEvent.OccurredOnUtc,
            ["source"] = Source,
            ["tenantId"] = (domainEvent as TenantDomainEvent)?.TenantId,
            ["correlationId"] = correlationId,
            ["causationId"] = causationId,
            ["data"] = Data(domainEvent),
        }.ToJsonString(JsonOptions);
}
