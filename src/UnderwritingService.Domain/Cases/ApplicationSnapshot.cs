using UnderwritingService.Domain.Common;

namespace UnderwritingService.Domain.Cases;

/// <summary>
/// The information an assessment is run on: an immutable copy of what was submitted (business document 8.2). Only what
/// underwriting needs is kept. Each change is a new <see cref="CaseSnapshot"/> version, so every assessment stays
/// reproducible.
/// </summary>
public sealed record ApplicationSnapshot
{
    public const int MaxInsureds = 20;

    public ApplicationSnapshot(
        Guid? productVersionId,
        Guid? planId,
        string? currency,
        decimal? sumInsured,
        decimal? totalPremium,
        DateOnly? coverageStartDate,
        DateOnly? coverageEndDate,
        IReadOnlyList<string>? coverageCodes,
        int insuredPartyCount,
        IReadOnlyList<InsuredRiskProfile>? insureds)
    {
        if (sumInsured is < 0 || totalPremium is < 0)
        {
            throw new DomainException("snapshot.invalid", "Amounts cannot be negative.");
        }

        if (coverageStartDate is { } start && coverageEndDate is { } end && end < start)
        {
            throw new DomainException("snapshot.invalid", "The coverage end date is before its start date.");
        }

        var people = insureds ?? [];
        if (people.Count > MaxInsureds)
        {
            throw new DomainException("snapshot.invalid", $"At most {MaxInsureds} insureds can be assessed at once.");
        }

        ProductVersionId = productVersionId;
        PlanId = planId;
        Currency = Guard.Optional(currency, "snapshot.invalid", "Currency", 3)?.ToUpperInvariant();
        SumInsured = sumInsured;
        TotalPremium = totalPremium;
        CoverageStartDate = coverageStartDate;
        CoverageEndDate = coverageEndDate;
        CoverageCodes = Guard.Codes(coverageCodes, "snapshot.invalid", "Coverage code", 50);
        Insureds = people;
        InsuredPartyCount = Math.Max(insuredPartyCount, people.Count);
    }

    public Guid? ProductVersionId { get; }

    public Guid? PlanId { get; }

    public string? Currency { get; }

    /// <summary>Requested coverage amount, checked against the automatic approval limit.</summary>
    public decimal? SumInsured { get; }

    public decimal? TotalPremium { get; }

    public DateOnly? CoverageStartDate { get; }

    public DateOnly? CoverageEndDate { get; }

    public IReadOnlyList<string> CoverageCodes { get; }

    public int InsuredPartyCount { get; }

    /// <summary>Risk details per insured. Empty when the case came from an event (no personal data is published).</summary>
    public IReadOnlyList<InsuredRiskProfile> Insureds { get; }

    public bool HasRiskDetails => Insureds.Count > 0;
}

/// <summary>Risk-relevant facts about one insured person. Unknown facts are <c>null</c>, not guessed.</summary>
public sealed record InsuredRiskProfile
{
    public InsuredRiskProfile(
        string reference,
        DateOnly? dateOfBirth,
        string? gender,
        bool? smoker,
        int? occupationClass,
        decimal? heightCm,
        decimal? weightKg,
        string? countryOfResidence,
        MedicalDeclaration? medicalDeclaration)
    {
        if (occupationClass is < 1 or > 4)
        {
            throw new DomainException("snapshot.invalid", "Occupation class must be between 1 (office) and 4 (hazardous).");
        }

        if (heightCm is <= 0 or > 300 || weightKg is <= 0 or > 700)
        {
            throw new DomainException("snapshot.invalid", "Height or weight is out of range.");
        }

        Reference = Guard.NotEmpty(reference, "snapshot.invalid", "Insured reference", 50);
        DateOfBirth = dateOfBirth;
        Gender = Guard.Optional(gender, "snapshot.invalid", "Gender", 20)?.ToUpperInvariant();
        Smoker = smoker;
        OccupationClass = occupationClass;
        HeightCm = heightCm;
        WeightKg = weightKg;
        CountryOfResidence = Guard.Optional(countryOfResidence, "snapshot.invalid", "Country of residence", 2)?.ToUpperInvariant();
        MedicalDeclaration = medicalDeclaration;
    }

    /// <summary>Caller's label, e.g. <c>self</c>, <c>spouse</c>, <c>child-1</c>. Rule results refer to insureds by it.</summary>
    public string Reference { get; }

    public DateOnly? DateOfBirth { get; }

    public string? Gender { get; }

    public bool? Smoker { get; }

    public int? OccupationClass { get; }

    public decimal? HeightCm { get; }

    public decimal? WeightKg { get; }

    public string? CountryOfResidence { get; }

    public MedicalDeclaration? MedicalDeclaration { get; }

    public decimal? BodyMassIndex =>
        HeightCm is { } h && WeightKg is { } w ? Math.Round(w / (h / 100m * (h / 100m)), 1) : null;
}

/// <summary>Answers to the medical questionnaire: declared condition codes, e.g. <c>DIABETES</c>.</summary>
public sealed record MedicalDeclaration
{
    public MedicalDeclaration(bool completed, IReadOnlyList<string>? conditions)
    {
        Completed = completed;
        Conditions = Guard.Codes(conditions, "snapshot.invalid", "Medical condition", 100);
    }

    /// <summary><c>false</c>: the questionnaire was not (fully) answered.</summary>
    public bool Completed { get; }

    public IReadOnlyList<string> Conditions { get; }
}
