namespace Creditor.Domain.AccountsPayable;

/// <summary>An immutable payment recorded against a purchase in the purchase currency.</summary>
public sealed class Payment
{
    private Payment() { }

    internal Payment(Guid businessId, Guid purchaseId, decimal amount, string currency,
        DateOnly paidOn, string? note, DateTimeOffset createdAt)
    {
        Id = Guid.NewGuid();
        BusinessId = businessId;
        PurchaseId = purchaseId;
        Amount = amount;
        Currency = currency;
        PaidOn = paidOn;
        Note = note;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid PurchaseId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DateOnly PaidOn { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
