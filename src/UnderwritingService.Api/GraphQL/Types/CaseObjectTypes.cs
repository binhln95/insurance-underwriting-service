using HotChocolate.ApolloFederation.Types;
using HotChocolate.Resolvers;
using MediatR;
using UnderwritingService.Api.Auth;
using UnderwritingService.Application.Common.Interfaces;
using UnderwritingService.Application.Common.Models;
using UnderwritingService.Application.Features.Cases;
using UnderwritingService.Application.Features.Cases.Common;
using UnderwritingService.Domain.Cases;

namespace UnderwritingService.Api.GraphQL.Types;

/// <summary>
/// GraphQL <c>UnderwritingCase</c>: a federation entity keyed by <c>id</c>. Requires <c>underwriting:read</c>; the risk
/// snapshot (personal and medical data) additionally requires <c>underwriting:review</c> and every read is audited.
/// </summary>
public sealed class UnderwritingCaseObjectType : ObjectType<UnderwritingCaseDto>
{
    protected override void Configure(IObjectTypeDescriptor<UnderwritingCaseDto> descriptor)
    {
        descriptor.Name("UnderwritingCase");
        descriptor.Description("The underwriting of one attempt at insuring a quotation: assessments, decisions, referral and history.");
        descriptor.Authorize(Permissions.CaseRead);
        descriptor.Key("id").ResolveReferenceWith(_ => ResolveReferenceAsync(default, default!, default));

        descriptor.Field(c => c.AttemptNumber).Description("1 for the quotation's first case, then 2, 3... Earlier attempts stay queryable.");
        descriptor.Field(c => c.Channel).Description("API (full risk details) or EVENT (Quotation's ApplicationSubmitted: no personal data).");
        descriptor.Field(c => c.CurrentAssessment).Description("The latest risk assessment.");
        descriptor.Field(c => c.Decision).Description("The current decision. Earlier ones are in decisions.");
        descriptor.Field(c => c.Decisions).Description("Every decision, oldest first. Decisions are never changed: a new one supersedes.");
        descriptor.Field(c => c.Assessments).Description("Every assessment, oldest first.");
        descriptor.Field(c => c.Referral).Description("The open referral to a human underwriter, else the latest one.");
        descriptor.Field(c => c.History).Description("Audit trail: status changes and actions, with the actor.");

        descriptor.Field(c => c.CurrentSnapshot)
            .Description("The risk information the current assessment used. Sensitive: requires underwriting:review; reads are audited.")
            .Authorize(Permissions.CaseReview)
            .Use(AuditSensitiveRead);
        descriptor.Field(c => c.Snapshots)
            .Description("Every version of the risk information, oldest first. Sensitive: requires underwriting:review; reads are audited.")
            .Authorize(Permissions.CaseReview)
            .Use(AuditSensitiveRead);
    }

    private static Task<UnderwritingCaseDto?> ResolveReferenceAsync(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetUnderwritingCaseQuery(id), cancellationToken);

    /// <summary>Security requirement 10: "audit access to sensitive information".</summary>
    private static FieldDelegate AuditSensitiveRead(FieldDelegate next) => async context =>
    {
        await next(context);
        var parent = context.Parent<UnderwritingCaseDto>();
        context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("UnderwritingService.Audit")
            .LogInformation("Sensitive data read: user {UserId} read {Field} of underwriting case {CaseId} (tenant {TenantId}).",
                context.Services.GetRequiredService<ICurrentUser>().UserId ?? "unknown", context.Selection.Field.Name, parent.Id, parent.TenantId);
    };
}

public sealed class CaseSnapshotObjectType : ObjectType<CaseSnapshotDto>
{
    protected override void Configure(IObjectTypeDescriptor<CaseSnapshotDto> descriptor)
    {
        descriptor.Name("CaseSnapshot");
        descriptor.Field(s => s.Version).Description("Assessments record the snapshot version they ran on.");
    }
}

public sealed class ApplicationSnapshotObjectType : ObjectType<ApplicationSnapshot>
{
    protected override void Configure(IObjectTypeDescriptor<ApplicationSnapshot> descriptor)
    {
        descriptor.Name("ApplicationSnapshot");
        descriptor.Field(s => s.HasRiskDetails).Description("False for event-created cases: no per-insured details were submitted.");
    }
}

public sealed class InsuredRiskProfileObjectType : ObjectType<InsuredRiskProfile>
{
    protected override void Configure(IObjectTypeDescriptor<InsuredRiskProfile> descriptor) => descriptor.Name("InsuredRiskProfile");
}

public sealed class MedicalDeclarationObjectType : ObjectType<MedicalDeclaration>
{
    protected override void Configure(IObjectTypeDescriptor<MedicalDeclaration> descriptor) => descriptor.Name("MedicalDeclaration");
}

public sealed class RiskAssessmentObjectType : ObjectType<RiskAssessmentDto>
{
    protected override void Configure(IObjectTypeDescriptor<RiskAssessmentDto> descriptor)
    {
        descriptor.Name("RiskAssessment");
        descriptor.Description("One execution of the underwriting rules on one snapshot version, with the rule set version used.");
        descriptor.Authorize(Permissions.CaseRead);
        descriptor.Field(a => a.Outcome).Description("The decision the rules recommended.");
        descriptor.Field(a => a.RuleResults).Description("What each rule concluded, in execution order.");
    }
}

public sealed class RuleResultObjectType : ObjectType<RuleResultDto>
{
    protected override void Configure(IObjectTypeDescriptor<RuleResultDto> descriptor)
    {
        descriptor.Name("AssessmentRuleResult");
        descriptor.Field(r => r.Details).Description("Input references and thresholds (not personal values).");
    }
}

public sealed class UnderwritingDecisionObjectType : ObjectType<UnderwritingDecisionDto>
{
    protected override void Configure(IObjectTypeDescriptor<UnderwritingDecisionDto> descriptor)
    {
        descriptor.Name("UnderwritingDecision");
        descriptor.Authorize(Permissions.CaseRead);
        descriptor.Field(d => d.DecidedBy).Description("The underwriter, for a MANUAL decision.");
        descriptor.Field(d => d.Note).Description("The underwriter's note. Requires underwriting:review.").Authorize(Permissions.CaseReview);
    }
}

public sealed class UnderwritingConditionObjectType : ObjectType<UnderwritingConditionDto>
{
    protected override void Configure(IObjectTypeDescriptor<UnderwritingConditionDto> descriptor) => descriptor.Name("UnderwritingCondition");
}

public sealed class UnderwritingReferralObjectType : ObjectType<UnderwritingReferralDto>
{
    protected override void Configure(IObjectTypeDescriptor<UnderwritingReferralDto> descriptor)
    {
        descriptor.Name("UnderwritingReferral");
        descriptor.Authorize(Permissions.CaseRead);
    }
}

public sealed class CaseHistoryObjectType : ObjectType<CaseHistoryDto>
{
    protected override void Configure(IObjectTypeDescriptor<CaseHistoryDto> descriptor) => descriptor.Name("UnderwritingCaseHistoryEntry");
}

public sealed class KeyValueObjectType : ObjectType<KeyValueDto>
{
    protected override void Configure(IObjectTypeDescriptor<KeyValueDto> descriptor) => descriptor.Name("KeyValue");
}

public sealed class UnderwritingCasePageObjectType : ObjectType<PagedResult<UnderwritingCaseDto>>
{
    protected override void Configure(IObjectTypeDescriptor<PagedResult<UnderwritingCaseDto>> descriptor)
    {
        descriptor.Name("UnderwritingCasePage");
        descriptor.Ignore(p => p.Map<object>(default!));
    }
}
