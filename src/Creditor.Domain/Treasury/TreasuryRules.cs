using Creditor.Domain.Common;

namespace Creditor.Domain.Treasury;

public static class TreasuryRules
{
    public const long MaximumCents = 999_999_999;
    public static long Cents(decimal amount, string field = "amount")
    {
        if (amount <= 0 || amount > 9_999_999.99m || decimal.Round(amount, 2) != amount)
            throw Invalid(field, "Amount must be positive, have at most two decimals and not exceed 9999999.99.");
        return decimal.ToInt64(amount * 100);
    }
    public static string Text(string? value, string field, int maximum)
    {
        var text = value?.Trim() ?? "";
        if (text.Length < 2 || text.Length > maximum || text.Any(char.IsControl))
            throw Invalid(field, $"Enter between 2 and {maximum} characters without control characters.");
        return text;
    }
    public static string Currency(string? value)
    {
        var currency = value?.Trim().ToUpperInvariant() ?? "";
        if (currency is not ("PEN" or "USD")) throw Invalid("currency", "Currency must be PEN or USD.");
        return currency;
    }
    public static void RequiredId(Guid id, string field)
    { if (id == Guid.Empty) throw Invalid(field, "A valid identifier is required."); }
    public static DomainValidationException Invalid(string field, string message) => new(new() { [field] = [message] });
}

public sealed record AllocationDraft(Guid OwnerId, Guid ResponsibleId, Guid? ProjectId, decimal Amount);
public sealed record MovementDraft(string Direction, string Kind, decimal Amount, DateOnly BookedOn,
    string Reference, string Description, Guid CounterpartyId, IReadOnlyList<AllocationDraft> Allocations, string? Currency = null);

public sealed class TreasuryConflictException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
