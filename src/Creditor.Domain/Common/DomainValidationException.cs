namespace Creditor.Domain.Common;

/// <summary>A rejected business operation, independent of HTTP and persistence.</summary>
public sealed class DomainValidationException(Dictionary<string, string[]> errors)
    : Exception("The operation violates a domain rule.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
