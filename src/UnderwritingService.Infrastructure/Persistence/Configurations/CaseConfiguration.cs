using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Rules;
using UnderwritingService.Infrastructure.Persistence.Converters;

namespace UnderwritingService.Infrastructure.Persistence.Configurations;

/// <summary>
/// underwriting_cases ─┬─< case_snapshots
///                     ├─< risk_assessments ─< assessment_rule_results
///                     ├─< underwriting_decisions ─< underwriting_conditions
///                     ├─< underwriting_referrals
///                     └─< underwriting_case_histories
/// Every child belongs to the case aggregate and is loaded with it.
/// </summary>
internal sealed class CaseConfiguration : IEntityTypeConfiguration<UnderwritingCase>
{
    private static readonly string OpenStatusFilter =
        $"status IN ({string.Join(", ", UnderwritingCase.OpenStatuses.Select(s => $"'{EnumNaming.ToSnakeCase(s.ToString())}'"))})";

    public void Configure(EntityTypeBuilder<UnderwritingCase> builder)
    {
        builder.ToTable("underwriting_cases", t => t.HasCheckConstraint("ck_underwriting_cases_status", EnumCheck.In<UnderwritingCaseStatus>("status")));
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.ApplicationNumber).HasMaxLength(30);
        builder.Property(c => c.IdempotencyKey).HasMaxLength(100);
        builder.Property(c => c.CreatedBy).HasMaxLength(100);

        builder.Ignore(c => c.CurrentSnapshot);
        builder.Ignore(c => c.CurrentAssessment);
        builder.Ignore(c => c.CurrentDecision);
        builder.Ignore(c => c.OpenReferral);
        builder.Ignore(c => c.IsOpen);

        // Business constraints (business document 7.1): attempts are numbered per quotation, at most one is open.
        builder.HasIndex(c => new { c.TenantId, c.QuotationId, c.AttemptNumber }).IsUnique()
            .HasDatabaseName(UnderwritingDbContext.AttemptIndex);
        builder.HasIndex(c => new { c.TenantId, c.QuotationId }).IsUnique()
            .HasFilter(OpenStatusFilter)
            .HasDatabaseName(UnderwritingDbContext.OpenCaseIndex);
        builder.HasIndex(c => new { c.TenantId, c.IdempotencyKey }).IsUnique()
            .HasFilter("idempotency_key IS NOT NULL")
            .HasDatabaseName(UnderwritingDbContext.IdempotencyIndex);
        builder.HasIndex(c => new { c.TenantId, c.ApplicationId }).HasDatabaseName("ix_underwriting_cases_tenant_id_application_id");
        builder.HasIndex(c => new { c.TenantId, c.CustomerId }).HasDatabaseName("ix_underwriting_cases_tenant_id_customer_id");
        builder.HasIndex(c => new { c.TenantId, c.Status }).HasDatabaseName("ix_underwriting_cases_tenant_id_status");

        builder.OwnsMany(c => c.Snapshots, snapshot =>
        {
            snapshot.ToTable("case_snapshots", t => t.HasCheckConstraint("ck_case_snapshots_channel", EnumCheck.In<SubmissionChannel>("channel")));
            snapshot.WithOwner().HasForeignKey("UnderwritingCaseId");
            snapshot.HasKey(s => s.Id);
            snapshot.Property(s => s.Id).ValueGeneratedNever();
            snapshot.Property(s => s.ReceivedBy).HasMaxLength(100);
            snapshot.Property(s => s.Data).HasColumnName("data").HasColumnType("jsonb")
                .HasConversion(new JsonValueConverter<ApplicationSnapshot>(), new JsonValueComparer<ApplicationSnapshot>());
            snapshot.HasIndex("UnderwritingCaseId", nameof(CaseSnapshot.Version)).IsUnique()
                .HasDatabaseName("ux_case_snapshots_case_id_version");
        });
        builder.Navigation(c => c.Snapshots).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(c => c.Assessments, assessment =>
        {
            assessment.ToTable("risk_assessments", t =>
            {
                t.HasCheckConstraint("ck_risk_assessments_risk_level", EnumCheck.In<RiskLevel>("risk_level"));
                t.HasCheckConstraint("ck_risk_assessments_outcome", EnumCheck.In<DecisionType>("outcome"));
            });
            assessment.WithOwner().HasForeignKey("UnderwritingCaseId");
            assessment.HasKey(a => a.Id);
            assessment.Property(a => a.Id).ValueGeneratedNever();
            assessment.Property(a => a.RuleSetVersion).HasMaxLength(100);
            assessment.Property(a => a.RiskScore).HasPrecision(9, 2);
            assessment.Property(a => a.Status).HasColumnName("assessment_status");
            assessment.HasIndex("UnderwritingCaseId", nameof(RiskAssessment.AssessmentNumber)).IsUnique()
                .HasDatabaseName("ux_risk_assessments_case_id_assessment_number");

            assessment.OwnsMany(a => a.RuleResults, result =>
            {
                result.ToTable("assessment_rule_results", t => t.HasCheckConstraint("ck_assessment_rule_results_result", EnumCheck.In<RuleResult>("result")));
                result.WithOwner().HasForeignKey("AssessmentId");
                result.HasKey(r => r.Id);
                result.Property(r => r.Id).ValueGeneratedNever();
                result.Property(r => r.RuleCode).HasMaxLength(50);
                result.Property(r => r.RuleVersion).HasMaxLength(100);
                result.Property(r => r.ResultCode).HasMaxLength(100);
                result.Property(r => r.Details).HasColumnType("jsonb")
                    .HasConversion(new JsonValueConverter<Dictionary<string, string>>(), new JsonValueComparer<Dictionary<string, string>>());
                result.HasIndex("AssessmentId");
            });
            assessment.Navigation(a => a.RuleResults).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        builder.Navigation(c => c.Assessments).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(c => c.Decisions, decision =>
        {
            decision.ToTable("underwriting_decisions", t =>
            {
                t.HasCheckConstraint("ck_underwriting_decisions_decision_type", EnumCheck.In<DecisionType>("decision_type"));
                t.HasCheckConstraint("ck_underwriting_decisions_decision_source", EnumCheck.In<DecisionSource>("decision_source"));
            });
            decision.WithOwner().HasForeignKey("UnderwritingCaseId");
            decision.HasKey(d => d.Id);
            decision.Property(d => d.Id).ValueGeneratedNever();
            decision.Property(d => d.DecidedBy).HasMaxLength(100);
            decision.Property(d => d.Note).HasMaxLength(2000);
            decision.Property(d => d.ReasonCodes).HasColumnType("jsonb")
                .HasConversion(new JsonValueConverter<List<string>>(), new JsonValueComparer<List<string>>());
            decision.Property(d => d.RequestedItems).HasColumnType("jsonb")
                .HasConversion(new JsonValueConverter<List<string>>(), new JsonValueComparer<List<string>>());
            decision.Ignore(d => d.IsFinal);
            decision.HasIndex("UnderwritingCaseId");

            decision.OwnsMany(d => d.Conditions, condition =>
            {
                condition.ToTable("underwriting_conditions",
                    t => t.HasCheckConstraint("ck_underwriting_conditions_condition_type", EnumCheck.In<ConditionType>("condition_type")));
                condition.WithOwner().HasForeignKey("DecisionId");
                condition.HasKey(c => c.Id);
                condition.Property(c => c.Id).ValueGeneratedNever();
                condition.Property(c => c.Code).HasMaxLength(100);
                condition.Property(c => c.Description).HasMaxLength(1000);
                condition.Property(c => c.Metadata).HasColumnType("jsonb")
                    .HasConversion(new JsonValueConverter<Dictionary<string, string>>(), new JsonValueComparer<Dictionary<string, string>>());
                condition.HasIndex("DecisionId");
            });
            decision.Navigation(d => d.Conditions).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        builder.Navigation(c => c.Decisions).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(c => c.Referrals, referral =>
        {
            referral.ToTable("underwriting_referrals",
                t => t.HasCheckConstraint("ck_underwriting_referrals_review_status", EnumCheck.In<ReferralReviewStatus>("review_status")));
            referral.WithOwner().HasForeignKey("UnderwritingCaseId");
            referral.HasKey(r => r.Id);
            referral.Property(r => r.Id).ValueGeneratedNever();
            referral.Property(r => r.ReferralReason).HasMaxLength(1000);
            referral.Property(r => r.AssignedUnderwriterId).HasMaxLength(100);
            referral.Property(r => r.AssignedBy).HasMaxLength(100);
            referral.Property(r => r.ReasonCodes).HasColumnType("jsonb")
                .HasConversion(new JsonValueConverter<List<string>>(), new JsonValueComparer<List<string>>());
            referral.Ignore(r => r.IsOpen);
            referral.HasIndex("UnderwritingCaseId");
            // Work queues: open referrals per underwriter.
            referral.HasIndex(r => new { r.AssignedUnderwriterId, r.ReviewStatus }).HasDatabaseName("ix_underwriting_referrals_underwriter_status");
        });
        builder.Navigation(c => c.Referrals).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(c => c.History, history =>
        {
            history.ToTable("underwriting_case_histories",
                t => t.HasCheckConstraint("ck_underwriting_case_histories_to_status", EnumCheck.In<UnderwritingCaseStatus>("to_status")));
            history.WithOwner().HasForeignKey("UnderwritingCaseId");
            history.HasKey(h => h.Id);
            history.Property(h => h.Id).ValueGeneratedNever();
            history.Property(h => h.FromStatus).HasConversion(new SnakeCaseEnumConverter<UnderwritingCaseStatus>()).HasMaxLength(30);
            history.Property(h => h.Action).HasMaxLength(50);
            history.Property(h => h.ActorId).HasMaxLength(100);
            history.Property(h => h.Note).HasMaxLength(500);
            history.HasIndex("UnderwritingCaseId");
        });
        builder.Navigation(c => c.History).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RuleSetConfiguration : IEntityTypeConfiguration<UnderwritingRuleSet>
{
    public void Configure(EntityTypeBuilder<UnderwritingRuleSet> builder)
    {
        builder.ToTable("underwriting_rule_sets", t => t.HasCheckConstraint("ck_underwriting_rule_sets_status", EnumCheck.In<RuleSetStatus>("status")));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(200);
        builder.Property(r => r.Description).HasMaxLength(2000);
        builder.Property(r => r.CreatedBy).HasMaxLength(100);
        builder.Ignore(r => r.Version);

        // One version number per tenant and product; the tenant default (product_id NULL) is a scope of its own.
        builder.HasIndex(r => new { r.TenantId, r.ProductId, r.VersionNumber }).IsUnique().AreNullsDistinct(false)
            .HasDatabaseName(UnderwritingDbContext.RuleSetVersionIndex);
        builder.HasIndex(r => new { r.TenantId, r.ProductId, r.Status }).HasDatabaseName("ix_underwriting_rule_sets_tenant_product_status");

        builder.OwnsMany(r => r.Rules, rule =>
        {
            rule.ToTable("underwriting_rules");
            rule.WithOwner().HasForeignKey("RuleSetId");
            rule.HasKey(x => x.Id);
            rule.Property(x => x.Id).ValueGeneratedNever();
            rule.Property(x => x.Code).HasMaxLength(50);
            rule.Property(x => x.Name).HasMaxLength(200);
            rule.Property(x => x.Description).HasMaxLength(2000);
            rule.Property(x => x.RuleType).HasMaxLength(50);
            rule.Property(x => x.Definition).HasColumnName("rule_definition").HasColumnType("jsonb")
                .HasConversion(new JsonValueConverter<RuleParameters>(), new JsonValueComparer<RuleParameters>());
            rule.HasIndex("RuleSetId", nameof(UnderwritingRule.Code)).IsUnique().HasDatabaseName("ux_underwriting_rules_rule_set_id_code");
        });
        builder.Navigation(r => r.Rules).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
