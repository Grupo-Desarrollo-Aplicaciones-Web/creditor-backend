namespace Creditor.Domain.AccountsPayable;

/// <summary>A supplier obligation; its balance is derived from its recorded payments.</summary>
public sealed class Purchase
{
    private Purchase() { }

    public Purchase(Guid businessId, Guid supplierId, string reference, string description,
        string currency, decimal amount, DateOnly purchasedOn, DateOnly dueOn, DateTimeOffset createdAt)
    {
        Id = Guid.NewGuid();
        BusinessId = businessId;
        SupplierId = supplierId;
        Reference = reference;
        NormalizedReference = reference.ToUpperInvariant();
        Description = description;
        Currency = currency;
        Amount = amount;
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
    public List<Payment> Payments { get; private set; } = [];

    public decimal PaidAmount => Payments.Sum(payment => payment.Amount);
    public decimal Balance => Amount - PaidAmount;

    /// <summary>Returns a date-sensitive status without persisting an expiring status column.</summary>
    public string StatusOn(DateOnly today) => Balance == 0 ? "settled"
        : DueOn < today ? "overdue"
        : DueOn <= today.AddDays(7) ? "dueSoon" : "pending";

    /// <summary>Changes the aggregate version so concurrent writers cannot both consume the same balance.</summary>
    public void RecordPayment(Payment payment)
    {
        if (payment.BusinessId != BusinessId || payment.PurchaseId != Id || payment.Currency != Currency)
            throw new InvalidOperationException("A payment must belong to its purchase and business.");
        if (payment.Amount <= 0 || payment.Amount > Balance)
            throw new InvalidOperationException("A payment must be positive and cannot exceed the remaining balance.");
        Payments.Add(payment);
        Version = Guid.NewGuid();
    }
}
