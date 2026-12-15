using UnderwritingService.Application.Common.Security;

namespace UnderwritingService.Api.Auth;

/// <summary>
/// Permission codes that guard this service's operations. Each is also the name of an authorization policy requiring
/// that <c>permission</c> claim.
/// </summary>
public static class Permissions
{
    public const string CaseRead = UnderwritingPermissions.CaseRead;
    public const string CaseCreate = UnderwritingPermissions.CaseCreate;
    public const string CaseAssess = UnderwritingPermissions.CaseAssess;
    public const string CaseReview = UnderwritingPermissions.CaseReview;
    public const string CaseRequestInformation = UnderwritingPermissions.CaseRequestInformation;
    public const string CaseAssign = UnderwritingPermissions.CaseAssign;
    public const string CaseCancel = UnderwritingPermissions.CaseCancel;
    public const string RuleRead = UnderwritingPermissions.RuleRead;
    public const string RuleManage = UnderwritingPermissions.RuleManage;

    public static IReadOnlyList<string> All => UnderwritingPermissions.All;
}
