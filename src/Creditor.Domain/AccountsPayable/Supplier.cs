namespace Creditor.Domain.AccountsPayable;

/// <summary>A supplier whose records belong to one business.</summary>
public sealed class Supplier
{
    private Supplier() { }

    public Supplier(Guid businessId, string name, string? email, string? taxId, string? phone, DateTimeOffset createdAt)
    {
        Id = Guid.NewGuid();
        BusinessId = businessId;
        Name = name;
        Email = email;
        TaxId = taxId;
        Phone = phone;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? TaxId { get; private set; }
    public string? Phone { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
