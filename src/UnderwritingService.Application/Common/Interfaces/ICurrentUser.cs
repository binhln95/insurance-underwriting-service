namespace UnderwritingService.Application.Common.Interfaces;

/// <summary>
/// The caller of the current request, from the validated access token. <see cref="UserId"/> is the Identity
/// service's user id (token <c>sub</c>): the actor recorded on submissions, assignments and decisions.
/// </summary>
public interface ICurrentUser
{
    /// <summary><c>null</c> for anonymous callers and background work.</summary>
    string? UserId { get; }

    /// <summary>
    /// Set when the caller is an end customer acting for themself (token claim <c>customer_id</c>). Such a caller
    /// only sees that customer's underwriting cases. Agents, underwriters and staff have no such claim.
    /// </summary>
    Guid? CustomerId { get; }

    /// <summary>The raw bearer token (not used for outgoing calls yet).</summary>
    string? AccessToken { get; }

    bool HasPermission(string permission);
}
