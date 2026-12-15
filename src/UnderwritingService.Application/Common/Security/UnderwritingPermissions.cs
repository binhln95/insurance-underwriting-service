namespace UnderwritingService.Application.Common.Security;

/// <summary>
/// Permission codes that guard this service (business document section 10, in the platform's <c>resource:action</c>
/// form). <c>underwriting:review|approve|reject|request_information</c> are already in Identity's RBAC catalog; the
/// others must be added there (and granted to roles) before real tokens can call those operations.
/// </summary>
public static class UnderwritingPermissions
{
    /// <summary>underwriting.case.read: view cases, assessments and decisions (not the risk snapshot).</summary>
    public const string CaseRead = "underwriting:read";

    /// <summary>underwriting.case.create: submit underwriting requests.</summary>
    public const string CaseCreate = "underwriting:create";

    /// <summary>underwriting.case.assess: run a (re)assessment.</summary>
    public const string CaseAssess = "underwriting:assess";

    /// <summary>underwriting.case.review: work on referred cases; also needed to read the risk snapshot (sensitive).</summary>
    public const string CaseReview = "underwriting:review";

    /// <summary>underwriting.case.decide, approve side: APPROVED, APPROVED_WITH_CONDITIONS.</summary>
    public const string CaseApprove = "underwriting:approve";

    /// <summary>underwriting.case.decide, decline side: DECLINED.</summary>
    public const string CaseReject = "underwriting:reject";

    /// <summary>underwriting.case.decide, information side: MORE_INFORMATION_REQUIRED.</summary>
    public const string CaseRequestInformation = "underwriting:request_information";

    /// <summary>underwriting.case.assign: assign underwriters; also lets a supervisor decide a case assigned to someone else.</summary>
    public const string CaseAssign = "underwriting:assign";

    public const string CaseCancel = "underwriting:cancel";

    /// <summary>underwriting.rule.read.</summary>
    public const string RuleRead = "underwriting_rule:read";

    /// <summary>underwriting.rule.manage: create, activate and retire rule sets.</summary>
    public const string RuleManage = "underwriting_rule:manage";

    public static readonly IReadOnlyList<string> All =
    [
        CaseRead, CaseCreate, CaseAssess, CaseReview, CaseApprove, CaseReject, CaseRequestInformation, CaseAssign, CaseCancel,
        RuleRead, RuleManage,
    ];
}
