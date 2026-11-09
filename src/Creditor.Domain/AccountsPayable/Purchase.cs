using Creditor.Domain.Common;

namespace Creditor.Domain.AccountsPayable;

/// <summary>A supplier obligation; its balance is derived from its recorded payments.</summary>
public sealed class Purchase
{
    private readonly List<Payment> _payments = [];
    public static readonly DateOnly EarliestPurchaseDate = new(2000, 1, 1);
    public static readonly DateOnly LatestDueDate = new(2100, 12, 31);

    private Purchase() { }

    public Purchase(Guid businessId, Guid supplierId, string reference, string description,
        string currency, decimal amount, DateOnly purchasedOn, DateOnly dueOn, DateTimeOffset createdAt, DateOnly today)
    {
        var money = new Money(amount, currency);
        reference = (reference ?? string.Empty).Trim();
        description = (description ?? string.Empty).Trim();
        var errors = new Dictionary<string, string[]>();
        if (businessId == Guid.Empty) errors["businessId"] = ["A business is required."];
        if (supplierId == Guid.Empty) errors["supplierId"] = ["Select a supplier."];
        if (reference.Length is < 2 or > 80) errors["reference"] = ["Reference must contain between 2 and 80 characters."];
        if (description.Length is < 3 or > 200) errors["description"] = ["Description must contain between 3 and 200 characters."];
        if (purchasedOn < EarliestPurchaseDate || purchasedOn > today)
            errors["purchasedOn"] = ["Purchase date must be between 2000-01-01 and today."];
        if (dueOn < purchasedOn || dueOn > LatestDueDate)
            errors["dueOn"] = ["Due date must be between the purchase date and 2100-12-31."];
        if (errors.Count > 0) throw new DomainValidationException(errors);
        Id = Guid.NewGuid();
        BusinessId = businessId;
        SupplierId = supplierId;
        Reference = reference;
        NormalizedReference = reference.ToUpperInvariant();
        Description = description;
        Currency = money.Currency;
        Amount = money.Amount;
        PurchasedOn = purchasedOn;
        DueOn = dueOn;
        CreatedAt = createdAt;
        Version = Guid.NewGuid();
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid SupplierId { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public string NormalizedReference { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string Currency { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public DateOnly PurchasedOn { get; private set; }
    public DateOnly DueOn { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid Version { get; private set; }
    public IReadOnlyCollection<Payment> Payments => _payments.AsReadOnly();

    public decimal PaidAmount => Payments.Sum(payment => payment.Amount);
    public decimal Balance => Amount - PaidAmount;

    /// <summary>Returns a date-sensitive status without persisting an expiring status column.</summary>
    public string StatusOn(DateOnly today) => Balance == 0 ? "settled"
        : DueOn < today ? "overdue"
        : DueOn <= today.AddDays(7) ? "dueSoon" : "pending";

    /// <summary>Changes the aggregate version so concurrent writers cannot both consume the same balance.</summary>
    public Payment RecordPayment(decimal amount, DateOnly paidOn, string? note,
        string? currency, DateTimeOffset createdAt, DateOnly today)
    {
        var money = new Money(amount, currency ?? Currency);
        var errors = new Dictionary<string, string[]>();
        if (money.Amount > Balance) errors["amount"] = ["Payment cannot exceed the remaining balance."];
        if (money.Currency != Currency) errors["currency"] = ["Payment currency must match the purchase currency."];
        if (paidOn < PurchasedOn || paidOn > today)
            errors["paidOn"] = ["Payment date must be between the purchase date and today."];
        if (note?.Length > 200) errors["note"] = ["Note cannot exceed 200 characters."];
        if (errors.Count > 0) throw new DomainValidationException(errors);
        var payment = new Payment(BusinessId, Id, money.Amount, Currency, paidOn,
            string.IsNullOrWhiteSpace(note) ? null : note.Trim(), createdAt);
        _payments.Add(payment);
        Version = Guid.NewGuid();
        return payment;
    }
}
