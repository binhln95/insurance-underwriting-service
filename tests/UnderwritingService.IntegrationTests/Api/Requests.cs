namespace UnderwritingService.IntegrationTests.Api;

/// <summary>GraphQL documents and inputs shared by the tests.</summary>
internal static class Requests
{
    public const string CaseFields = """
        id status attemptNumber channel quotationId applicationId
        currentAssessment { id assessmentNumber snapshotVersion ruleSetVersion riskScore riskLevel outcome ruleResults { ruleCode result resultCode } }
        decision { id decisionType decisionSource decidedBy reasonCodes requestedItems conditions { conditionType code } }
        decisions { decisionType decisionSource }
        referral { id reviewStatus assignedUnderwriterId referralReason }
        history { fromStatus toStatus action actorId }
        """;

    public static readonly string Submit = $$"""
        mutation($input: SubmitUnderwritingRequestInput!) {
          submitUnderwritingRequest(input: $input) { {{CaseFields}} }
        }
        """;

    public static readonly string GetCase = $$"""
        query($id: UUID!) { underwritingCase(id: $id) { {{CaseFields}} currentSnapshot { version data { hasRiskDetails insureds { reference } } } } }
        """;

    public static object Insured(
        string reference = "self", string dateOfBirth = "1990-05-01", bool smoker = false, string[]? conditions = null, bool medicalCompleted = true) =>
        new
        {
            reference,
            dateOfBirth,
            smoker,
            occupationClass = 1,
            heightCm = 175,
            weightKg = 70,
            medicalDeclaration = new { completed = medicalCompleted, conditions = conditions ?? [] },
        };

    public static object SubmitInput(
        Guid? quotationId = null, string? key = null, decimal sumInsured = 100_000, object[]? insureds = null, Guid? productId = null) =>
        new
        {
            input = new
            {
                quotationId = quotationId ?? Guid.NewGuid(),
                customerId = Guid.NewGuid(),
                productId = productId ?? Guid.NewGuid(),
                applicationId = Guid.NewGuid(),
                applicationNumber = "APP-00000042",
                idempotencyKey = key ?? Guid.NewGuid().ToString(),
                applicationSnapshot = new
                {
                    coverageStartDate = "2027-01-01",
                    coverageEndDate = "2027-12-31",
                    sumInsured,
                    totalPremium = 1200,
                    currency = "SGD",
                    coverageCodes = new[] { "HOSPITAL" },
                    insureds = insureds ?? [Insured()],
                },
            },
        };
}
