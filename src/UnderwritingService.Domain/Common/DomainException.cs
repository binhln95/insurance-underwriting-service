namespace UnderwritingService.Domain.Common;

/// <summary>Thrown when an operation would break a business rule (an invariant) of the domain.</summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    /// <summary>Stable, machine-readable error code, e.g. <c>underwriting.case_closed</c>.</summary>
    public string Code { get; } = code;
}
