using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Rules;

namespace UnderwritingService.Application.Features.Cases.Common;

/// <summary>
/// The risk information submitted for assessment (business document 9.3 <c>applicationSnapshot</c>), as a typed
/// contract rather than free JSON. Unknown facts are left out (null), never guessed.
/// </summary>
public sealed record ApplicationSnapshotInput(
    DateOnly? CoverageStartDate = null,
    DateOnly? CoverageEndDate = null,
    decimal? SumInsured = null,
    decimal? TotalPremium = null,
    string? Currency = null,
    Guid? ProductVersionId = null,
    Guid? PlanId = null,
    IReadOnlyList<string>? CoverageCodes = null,
    int? InsuredPartyCount = null,
    IReadOnlyList<UnderwritingInsuredRiskInput>? Insureds = null)
{
    public ApplicationSnapshot ToDomain() => new(
        ProductVersionId,
        PlanId,
        Currency,
        SumInsured,
        TotalPremium,
        CoverageStartDate,
        CoverageEndDate,
        CoverageCodes,
        InsuredPartyCount ?? 0,
        (Insureds ?? []).Select(i => i.ToDomain()).ToList());
}

public sealed record UnderwritingInsuredRiskInput(
    string Reference,
    DateOnly? DateOfBirth = null,
    string? Gender = null,
    bool? Smoker = null,
    int? OccupationClass = null,
    decimal? HeightCm = null,
    decimal? WeightKg = null,
    string? CountryOfResidence = null,
    MedicalDeclarationInput? MedicalDeclaration = null)
{
    public InsuredRiskProfile ToDomain() => new(
        Reference, DateOfBirth, Gender, Smoker, OccupationClass, HeightCm, WeightKg, CountryOfResidence,
        MedicalDeclaration is null ? null : new MedicalDeclaration(MedicalDeclaration.Completed, MedicalDeclaration.Conditions));
}

public sealed record MedicalDeclarationInput(bool Completed, IReadOnlyList<string>? Conditions = null);

public sealed record KeyValueInput(string Key, string Value);

/// <summary>A condition attached by an underwriter to an approval.</summary>
public sealed record ConditionInput(ConditionType Type, string Code, string Description, IReadOnlyList<KeyValueInput>? Metadata = null)
{
    public ConditionSpec ToSpec() => new(
        Type, Code, Description,
        (Metadata ?? []).GroupBy(m => m.Key.Trim()).ToDictionary(g => g.Key, g => g.Last().Value));
}
