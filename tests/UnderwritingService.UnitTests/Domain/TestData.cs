using UnderwritingService.Domain.Cases;

namespace UnderwritingService.UnitTests.Domain;

internal static class TestData
{
    public static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
    public static readonly DateOnly CoverStart = new(2027, 1, 1);
    public static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-00000000d001");

    public static InsuredRiskProfile Insured(
        string reference = "self",
        int age = 35,
        bool? smoker = false,
        int? occupationClass = 1,
        decimal? heightCm = 175,
        decimal? weightKg = 70,
        MedicalDeclaration? medical = null,
        bool omitDateOfBirth = false) =>
        new(reference, omitDateOfBirth ? null : CoverStart.AddYears(-age).AddDays(-1), "MALE", smoker, occupationClass, heightCm, weightKg, "SG",
            medical ?? new MedicalDeclaration(true, []));

    public static ApplicationSnapshot Snapshot(decimal? sumInsured = 100_000m, params InsuredRiskProfile[] insureds) =>
        new(null, null, "SGD", sumInsured, 1200m, CoverStart, CoverStart.AddYears(1).AddDays(-1), ["HOSPITAL"], insureds.Length,
            insureds.Length == 0 ? [Insured()] : insureds);

    public static ApplicationSnapshot EventSnapshot() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "SGD", null, 1200m, CoverStart, null, ["HOSPITAL"], 2, []);

    public static UnderwritingCase NewCase(ApplicationSnapshot? snapshot = null, int attempt = 1) =>
        UnderwritingCase.Submit(Tenant, Guid.NewGuid(), Guid.NewGuid(), "APP-00000001", Guid.NewGuid(), Guid.NewGuid(), attempt,
            snapshot ?? Snapshot(), SubmissionChannel.Api, "key-1", "user-1", Now);
}
