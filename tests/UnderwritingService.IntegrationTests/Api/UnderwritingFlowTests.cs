using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace UnderwritingService.IntegrationTests.Api;

[Collection(ApiCollection.Name)]
public sealed class UnderwritingFlowTests(UnderwritingApiFactory factory)
{
    private static readonly Guid Underwriter = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    [Fact]
    public async Task Standard_risk_is_approved_automatically_and_the_request_is_idempotent()
    {
        var gql = factory.GraphQL();
        var input = Requests.SubmitInput(key: "web-" + Guid.NewGuid());

        var first = await gql.SendAsync(Requests.Submit, input);
        var again = await gql.SendAsync(Requests.Submit, input);

        first.HasErrors.Should().BeFalse(first.ToString());
        var c = first.Data("submitUnderwritingRequest");
        c.GetProperty("status").GetString().Should().Be("COMPLETED");
        c.GetProperty("attemptNumber").GetInt32().Should().Be(1);
        c.GetProperty("decision").GetProperty("decisionType").GetString().Should().Be("APPROVED");
        c.GetProperty("decision").GetProperty("decisionSource").GetString().Should().Be("AUTOMATED");
        c.GetProperty("currentAssessment").GetProperty("ruleSetVersion").GetString().Should().Be("default-1");
        c.GetProperty("currentAssessment").GetProperty("riskLevel").GetString().Should().Be("LOW");
        again.Data("submitUnderwritingRequest").GetProperty("id").GetString().Should().Be(c.GetProperty("id").GetString());

        // Outbox: the events Quotation consumes, with applicationId and without any personal data.
        await using var scope = factory.Scope();
        var caseId = c.GetProperty("id").GetString();
        // payload is jsonb: filter in memory.
        var messages = (await factory.Db(scope).OutboxMessages.AsNoTracking().OrderBy(m => m.OccurredAt).ThenBy(m => m.Id).ToListAsync())
            .Where(m => m.Payload.Contains(caseId!))
            .ToList();
        messages.Select(m => m.Type).Should().Equal(
            "UnderwritingRequested", "UnderwritingStarted", "UnderwritingAssessmentCompleted", "UnderwritingApproved");
        var approved = JsonDocument.Parse(messages[^1].Payload).RootElement;
        approved.GetProperty("source").GetString().Should().Be("underwriting");
        approved.GetProperty("data").GetProperty("applicationId").GetString().Should().Be(c.GetProperty("applicationId").GetString());
        approved.GetProperty("data").GetProperty("decisionType").GetString().Should().Be("APPROVED");
        messages.Should().OnlyContain(m => !m.Payload.Contains("dateOfBirth") && !m.Payload.Contains("medical"));
    }

    [Fact]
    public async Task Referred_case_is_assigned_and_decided_by_an_underwriter()
    {
        var gql = factory.GraphQL(userId: Underwriter);
        var quotationId = Guid.NewGuid();
        var submitted = await gql.SendAsync(Requests.Submit,
            Requests.SubmitInput(quotationId, insureds: [Requests.Insured(conditions: ["DIABETES"])]));

        var c = submitted.Data("submitUnderwritingRequest");
        var caseId = c.GetProperty("id").GetString();
        c.GetProperty("status").GetString().Should().Be("REFERRED");
        c.GetProperty("referral").GetProperty("reviewStatus").GetString().Should().Be("PENDING_ASSIGNMENT");
        c.GetProperty("decision").GetProperty("reasonCodes")[0].GetString().Should().Be("MEDICAL_CONDITION_REVIEW");

        // A second request for the same quotation while it is being worked on is refused.
        var duplicate = await gql.SendAsync(Requests.Submit, Requests.SubmitInput(quotationId));
        duplicate.ErrorCode.Should().Be("CONFLICT");
        duplicate.Extension("reason").Should().Be("underwriting.case_already_open");

        var assigned = await gql.SendAsync(
            "mutation($id: UUID!) { assignUnderwriter(input: { underwritingCaseId: $id }) { reviewStatus assignedUnderwriterId } }",
            new { id = caseId });
        assigned.Data("assignUnderwriter").GetProperty("assignedUnderwriterId").GetString().Should().Be(Underwriter.ToString());

        // Another underwriter (without the supervisor's override in a real token) is checked by the domain; the dev user has
        // underwriting:assign, so this decision is allowed as a supervisor would be.
        var decided = await gql.SendAsync("""
            mutation($id: UUID!) {
              submitManualUnderwritingDecision(input: {
                underwritingCaseId: $id, decisionType: APPROVED_WITH_CONDITIONS, reasonCodes: ["CONTROLLED_DIABETES"],
                conditions: [{ type: EXCLUSION, code: "EXCLUDE_DIABETES", description: "Diabetes-related claims excluded" }],
                note: "HbA1c within range"
              }) { decisionType decisionSource decidedBy note conditions { conditionType code } }
            }
            """, new { id = caseId });
        decided.HasErrors.Should().BeFalse(decided.ToString());
        decided.Data("submitManualUnderwritingDecision").GetProperty("decidedBy").GetString().Should().Be(Underwriter.ToString());

        var read = (await gql.SendAsync(Requests.GetCase, new { id = caseId })).Data("underwritingCase");
        read.GetProperty("status").GetString().Should().Be("COMPLETED");
        read.GetProperty("decisions").EnumerateArray().Select(d => d.GetProperty("decisionSource").GetString())
            .Should().Equal("AUTOMATED", "MANUAL");
        read.GetProperty("referral").GetProperty("reviewStatus").GetString().Should().Be("COMPLETED");
        read.GetProperty("history").EnumerateArray().Select(h => h.GetProperty("action").GetString())
            .Should().Equal("submitted", "assessment_started", "assessment_completed", "underwriter_assigned", "manual_decision");
        read.GetProperty("currentSnapshot").GetProperty("data").GetProperty("hasRiskDetails").GetBoolean().Should().BeTrue();

        // Underwriting the quotation again opens a new attempt; the first stays as history.
        var second = await gql.SendAsync(Requests.Submit, Requests.SubmitInput(quotationId));
        second.Data("submitUnderwritingRequest").GetProperty("attemptNumber").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Missing_information_is_requested_then_completed_by_a_resubmission()
    {
        var gql = factory.GraphQL();
        var quotationId = Guid.NewGuid();
        var first = (await gql.SendAsync(Requests.Submit,
            Requests.SubmitInput(quotationId, insureds: [Requests.Insured(medicalCompleted: false)]))).Data("submitUnderwritingRequest");

        first.GetProperty("status").GetString().Should().Be("PENDING_INFORMATION");
        first.GetProperty("decision").GetProperty("requestedItems")[0].GetString().Should().Be("MEDICAL_DECLARATION:self");

        var resubmitted = (await gql.SendAsync(Requests.Submit, Requests.SubmitInput(quotationId))).Data("submitUnderwritingRequest");

        resubmitted.GetProperty("id").GetString().Should().Be(first.GetProperty("id").GetString());
        resubmitted.GetProperty("status").GetString().Should().Be("COMPLETED");
        resubmitted.GetProperty("currentAssessment").GetProperty("assessmentNumber").GetInt32().Should().Be(2);
        resubmitted.GetProperty("currentAssessment").GetProperty("snapshotVersion").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Product_rule_set_in_force_is_used_and_recorded()
    {
        var gql = factory.GraphQL();
        var productId = Guid.NewGuid();
        var created = await gql.SendAsync("""
            mutation($productId: UUID!) {
              createUnderwritingRuleSet(input: {
                productId: $productId, name: "Young adults only",
                rules: [{ code: "MAX_AGE", name: "Age", ruleType: MAXIMUM_AGE, priority: 1, parameters: { maxAge: 30 } }]
              }) { id version status }
            }
            """, new { productId });
        created.HasErrors.Should().BeFalse(created.ToString());
        var ruleSetId = created.Data("createUnderwritingRuleSet").GetProperty("id").GetString();

        var activated = await gql.SendAsync("mutation($id: UUID!) { activateUnderwritingRuleSet(id: $id) { status version } }", new { id = ruleSetId });
        activated.Data("activateUnderwritingRuleSet").GetProperty("status").GetString().Should().Be("ACTIVE");

        var inForce = await gql.SendAsync("query($p: UUID!) { underwritingRuleSetInForce(productId: $p) { id isBuiltIn } }", new { p = productId });
        inForce.Data("underwritingRuleSetInForce").GetProperty("id").GetString().Should().Be(ruleSetId);

        var c = (await gql.SendAsync(Requests.Submit, Requests.SubmitInput(productId: productId))).Data("submitUnderwritingRequest");
        c.GetProperty("decision").GetProperty("decisionType").GetString().Should().Be("DECLINED");
        c.GetProperty("currentAssessment").GetProperty("ruleSetVersion").GetString().Should().Be($"{productId}/v1");
    }

    [Fact]
    public async Task Tenants_do_not_see_each_others_cases()
    {
        var c = (await factory.GraphQL().SendAsync(Requests.Submit, Requests.SubmitInput())).Data("submitUnderwritingRequest");

        var other = await factory.GraphQL(tenantId: Guid.NewGuid()).SendAsync(Requests.GetCase, new { id = c.GetProperty("id").GetString() });

        other.Data("underwritingCase").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Invalid_input_is_a_validation_or_domain_error()
    {
        var gql = factory.GraphQL();
        var badClass = await gql.SendAsync(Requests.Submit, Requests.SubmitInput(insureds:
            [new { reference = "self", occupationClass = 9 }]));
        badClass.ErrorCode.Should().Be("DOMAIN_ERROR");

        var notReferred = (await gql.SendAsync(Requests.Submit, Requests.SubmitInput())).Data("submitUnderwritingRequest");
        var decide = await gql.SendAsync(
            "mutation($id: UUID!) { submitManualUnderwritingDecision(input: { underwritingCaseId: $id, decisionType: APPROVED }) { id } }",
            new { id = notReferred.GetProperty("id").GetString() });
        decide.Extension("reason").Should().Be("underwriting.invalid_state");
    }
}
