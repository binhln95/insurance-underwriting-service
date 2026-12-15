namespace UnderwritingService.Application.Common.Exceptions;

/// <summary>The request conflicts with existing data, e.g. a quote number already used.</summary>
public sealed class ConflictException(string code, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    /// <summary>Stable, machine-readable reason, e.g. <c>underwriting.case_already_open</c>.</summary>
    public string Code { get; } = code;
}
