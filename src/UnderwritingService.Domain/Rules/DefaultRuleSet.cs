namespace UnderwritingService.Domain.Rules;

/// <summary>
/// The rule set used when a tenant has none in force for a product (version <c>default-1</c>): the illustrative health
/// rules of business document 6.2. Tenants replace it with their own versioned rule sets.
/// </summary>
public static class DefaultRuleSet
{
    public const string Version = "default-1";

    public static RuleSetDefinition Definition { get; } = new(null, Version,
    [
        new(null, "RISK_DETAILS", "Risk details provided", "Applications without per-insured risk details go to an underwriter.",
            RuleType.RiskDetailsPresent, 10, RuleParameters.Empty),
        new(null, "REQUIRED_INFORMATION", "Missing information", "Date of birth, smoker status and the medical questionnaire are required.",
            RuleType.RequiredInformation, 20,
            new RuleParameters { RequiredItems = [RequiredItems.DateOfBirth, RequiredItems.SmokerStatus, RequiredItems.MedicalDeclaration] }),
        new(null, "MAX_AGE", "Age rule", "Insureds older than 65 at the start of cover are declined.",
            RuleType.MaximumAge, 30, new RuleParameters { MaxAge = 65 }),
        new(null, "MEDICAL_HISTORY", "Medical history", "High-risk conditions are referred, terminal illness declined, minor conditions excluded.",
            RuleType.MedicalCondition, 40, new RuleParameters
            {
                DeclineConditions = ["TERMINAL_ILLNESS"],
                ReferConditions = ["CANCER", "HEART_DISEASE", "STROKE", "DIABETES", "KIDNEY_DISEASE"],
                ExcludeConditions = ["ASTHMA", "BACK_PAIN", "ALLERGY"],
                ReferUnlistedConditions = true,
            }),
        new(null, "COVERAGE_LIMIT", "Coverage limit", "Above 500,000 needs an underwriter; above 5,000,000 is declined.",
            RuleType.CoverageLimit, 50, new RuleParameters { AutoApprovalLimit = 500_000m, MaximumLimit = 5_000_000m }),
        new(null, "SMOKER", "Smoker loading", "Smokers are accepted with a 25% premium loading.",
            RuleType.Smoker, 60, new RuleParameters { LoadingPercent = 25m }),
        new(null, "OCCUPATION", "Occupation class", "Hazardous occupations (class 4) need an underwriter.",
            RuleType.OccupationClass, 70, new RuleParameters { ReferAboveClass = 3 }),
        new(null, "BMI", "Body mass index", "A BMI below 16 or above 40 needs an underwriter.",
            RuleType.BodyMassIndex, 80, new RuleParameters { MinBmi = 16m, MaxBmi = 40m }),
    ]);
}
