using Creditor.Domain.Common;

namespace Creditor.Domain.AccountsPayable;

/// <summary>A positive obligation/payment amount in one supported currency (R-02/R-03).</summary>
public sealed record Money
{
    public const decimal MaximumAmount = 9_999_999.99m;
    public const string InvalidAmount = "Amount must be positive, have at most two decimals and not exceed 9999999.99.";

    public Money(decimal amount, string currency)
    {
        var errors = new Dictionary<string, string[]>();
        Currency = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (amount <= 0 || amount > MaximumAmount || decimal.Round(amount, 2) != amount)
            errors["amount"] = [InvalidAmount];
        if (Currency is not ("PEN" or "USD")) errors["currency"] = ["Currency must be PEN or USD."];
        if (errors.Count > 0) throw new DomainValidationException(errors);
        Amount = amount;
    }

    public decimal Amount { get; }
    public string Currency { get; }
}
