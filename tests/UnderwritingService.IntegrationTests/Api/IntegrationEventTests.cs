using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using UnderwritingService.Domain.Cases;
using UnderwritingService.Infrastructure.Messaging;

namespace UnderwritingService.IntegrationTests.Api;

/// <summary>Quotation's events, as SQS delivers them, through the real processor (inbox de-duplication included).</summary>
[Collection(ApiCollection.Name)]
public sealed class IntegrationEventTests(UnderwritingApiFactory factory)
{
    private static string Envelope(Guid eventId, string eventType, object data, bool snsWrapped = false)
    {
        var envelope = System.Text.Json.JsonSerializer.Serialize(new
        {
            eventId,
            eventType,
            schemaVersion = 1,
            occurredAt = DateTime.UtcNow,
            source = "quotation",
            tenantId = UnderwritingApiFactory.DefaultTenant,
            correlationId = "corr-" + eventId,
            data,
        });
        return snsWrapped
            ? System.Text.Json.JsonSerializer.Serialize(new { Type = "Notification", Message = envelope })
            : envelope;
    }

    private static object Submitted(Guid applicationId, Guid quotationId, bool isResubmission = false) => new
    {
        applicationId,
        applicationNumber = "APP-00000077",
        quotationId,
        quoteNumber = "QUO-00000077",
        quotationRevisionNumber = 1,
        customerId = Guid.NewGuid(),
        productId = Guid.NewGuid(),
        productVersionId = Guid.NewGuid(),
        planId = Guid.NewGuid(),
        coverageCodes = new[] { "HOSPITAL", "DENTAL" },
        insuredPartyCount = 2,
        coverageStartDate = "2027-01-01",
        coverageEndDate = "2027-12-31",
        totalPremium = 1830.50m,
        currency = "SGD",
        paymentFrequency = "MONTHLY",
        isResubmission,
    };

    [Fact]
    public async Task ApplicationSubmitted_opens_a_referred_case_once()
    {
        var applicationId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var body = Envelope(eventId, "ApplicationSubmitted", Submitted(applicationId, Guid.NewGuid()), snsWrapped: true);

        (await factory.EventProcessor.ProcessAsync(body, default)).Should().Be(ProcessingOutcome.Processed);
        (await factory.EventProcessor.ProcessAsync(body, default)).Should().Be(ProcessingOutcome.Duplicate);

        await using var scope = factory.Scope();
        var db = factory.Db(scope);
        var c = await db.Cases.SingleAsync(x => x.ApplicationId == applicationId);
        c.Status.Should().Be(UnderwritingCaseStatus.Referred);
        c.Channel.Should().Be(SubmissionChannel.Event);
        c.CurrentSnapshot.Data.TotalPremium.Should().Be(1830.50m);
        c.CurrentSnapshot.Data.InsuredPartyCount.Should().Be(2);
        c.CurrentDecision!.ReasonCodes.Should().Equal("RISK_DETAILS_UNAVAILABLE");

        var outbox = (await db.OutboxMessages.AsNoTracking().ToListAsync()).Where(m => m.Payload.Contains(applicationId.ToString())).ToList();
        outbox.Should().Contain(m => m.Type == "UnderwritingReferred" && m.Payload.Contains("corr-" + eventId));
    }

    [Fact]
    public async Task A_second_submission_of_an_application_in_progress_is_ignored()
    {
        var applicationId = Guid.NewGuid();
        var quotationId = Guid.NewGuid();
        await factory.EventProcessor.ProcessAsync(Envelope(Guid.NewGuid(), "ApplicationSubmitted", Submitted(applicationId, quotationId)), default);

        var outcome = await factory.EventProcessor.ProcessAsync(
            Envelope(Guid.NewGuid(), "ApplicationSubmitted", Submitted(applicationId, quotationId)), default);

        outcome.Should().Be(ProcessingOutcome.Ignored);
    }

    [Fact]
    public async Task ApplicationWithdrawn_cancels_the_open_case()
    {
        var applicationId = Guid.NewGuid();
        await factory.EventProcessor.ProcessAsync(Envelope(Guid.NewGuid(), "ApplicationSubmitted", Submitted(applicationId, Guid.NewGuid())), default);

        var outcome = await factory.EventProcessor.ProcessAsync(
            Envelope(Guid.NewGuid(), "ApplicationWithdrawn", new { applicationId, previousStatus = "UNDER_REVIEW" }), default);

        outcome.Should().Be(ProcessingOutcome.Processed);
        await using var scope = factory.Scope();
        (await factory.Db(scope).Cases.SingleAsync(x => x.ApplicationId == applicationId)).Status.Should().Be(UnderwritingCaseStatus.Cancelled);
    }

    [Fact]
    public async Task Invalid_and_unknown_events_do_not_block_the_queue()
    {
        (await factory.EventProcessor.ProcessAsync(Envelope(Guid.NewGuid(), "QuotationCreated", new { }), default))
            .Should().Be(ProcessingOutcome.Ignored);
        (await factory.EventProcessor.ProcessAsync(Envelope(Guid.NewGuid(), "ApplicationSubmitted", new { applicationId = Guid.NewGuid() }), default))
            .Should().Be(ProcessingOutcome.Rejected);
        await FluentActions.Invoking(() => factory.EventProcessor.ProcessAsync("not json", default)).Should().ThrowAsync<Exception>();
    }
}
