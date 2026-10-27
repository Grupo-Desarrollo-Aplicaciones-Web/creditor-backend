namespace Creditor.Application.Common;

/// <summary>Provides UTC timestamps and the configured business calendar date.</summary>
public interface IClock
{
    DateOnly Today { get; }
    DateTimeOffset UtcNow { get; }
}
