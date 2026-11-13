using Creditor.Domain.AccountsPayable;
using Creditor.Domain.Common;

namespace Creditor.Domain.Loans;

/// <summary>A recorded financing agreement with the monthly amounts agreed with the lender.</summary>
public sealed class Loan
{
    private readonly List<LoanInstallment> _installments = [];
    private Loan() { }

    public Loan(Guid businessId, string name, string currency, decimal principal, decimal? annualRate,
        DateOnly firstDueOn, IReadOnlyList<decimal> amounts, DateTimeOffset createdAt)
    {
        var money = new Money(principal, currency);
        Name = name?.Trim() ?? "";
        if (Name.Length is < 2 or > 120)
            throw Invalid("name", "Enter a loan name between 2 and 120 characters.");
        if (annualRate is < 0 or > 100 || (annualRate.HasValue && decimal.Round(annualRate.Value, 2) != annualRate))
            throw Invalid("annualRate", "Enter a rate from 0 to 100 with at most two decimal places.");
        if (amounts is null || amounts.Count is < 1 or > 60)
            throw Invalid("installments", "Enter between 1 and 60 monthly installments.");
        var months = (firstDueOn.Year - 2000) * 12 + firstDueOn.Month - 1;
        if (months < 0 || months + amounts.Count - 1 >= 1212)
            throw Invalid("firstDueOn", "Installment dates must be between 2000-01-01 and 2100-12-31.");

        Id = Guid.NewGuid();
        BusinessId = businessId;
        Currency = money.Currency;
        PrincipalCents = (long)(money.Amount * 100m);
        AnnualRateBasisPoints = annualRate.HasValue ? (int)(annualRate.Value * 100m) : null;
        CreatedAt = createdAt;

        for (var index = 0; index < amounts.Count; index++)
        {
            var amount = amounts[index];
            if (amount <= 0 || amount > Money.MaximumAmount || decimal.Round(amount, 2) != amount)
                throw Invalid("installments", "Each installment must be positive, have at most two decimals and not exceed 9999999.99.");
            _installments.Add(new LoanInstallment(Id, businessId, index + 1, firstDueOn.AddMonths(index),
                (long)(amount * 100m)));
        }
        if (_installments.Sum(item => item.AmountCents) < PrincipalCents)
            throw Invalid("installments", "The sum of scheduled installments must cover the principal.");
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public string Name { get; private set; } = "";
    public string Currency { get; private set; } = "";
    public long PrincipalCents { get; private set; }
    public int? AnnualRateBasisPoints { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public IReadOnlyList<LoanInstallment> Installments => _installments.AsReadOnly();

    private static DomainValidationException Invalid(string field, string message)
        => new(new Dictionary<string, string[]> { [field] = [message] });
}

public sealed class LoanInstallment
{
    private LoanInstallment() { }

    internal LoanInstallment(Guid loanId, Guid businessId, int number, DateOnly dueOn, long amountCents)
    {
        LoanId = loanId;
        BusinessId = businessId;
        Number = number;
        DueOn = dueOn;
        AmountCents = amountCents;
    }

    public Guid LoanId { get; private set; }
    public Guid BusinessId { get; private set; }
    public int Number { get; private set; }
    public DateOnly DueOn { get; private set; }
    public long AmountCents { get; private set; }
}
