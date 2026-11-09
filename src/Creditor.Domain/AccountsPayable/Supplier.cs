using System.ComponentModel.DataAnnotations;
using Creditor.Domain.Common;

namespace Creditor.Domain.AccountsPayable;

/// <summary>A supplier whose records belong to one business.</summary>
public sealed class Supplier
{
    private Supplier() { }

    public Supplier(Guid businessId, string name, string? email, string? taxId, string? phone, DateTimeOffset createdAt)
    {
        name = (name ?? string.Empty).Trim();
        email = EmptyToNull(email);
        taxId = EmptyToNull(taxId);
        phone = EmptyToNull(phone);
        var errors = new Dictionary<string, string[]>();
        if (businessId == Guid.Empty) errors["businessId"] = ["A business is required."];
        if (name.Length is < 2 or > 160) errors["name"] = ["Name must contain between 2 and 160 characters."];
        if (email is not null && (email.Length > 254 || !new EmailAddressAttribute().IsValid(email)))
            errors["email"] = ["Enter a valid email address of at most 254 characters."];
        if (taxId?.Length > 32) errors["taxId"] = ["Tax identifier cannot exceed 32 characters."];
        if (phone?.Length > 30) errors["phone"] = ["Phone cannot exceed 30 characters."];
        if (errors.Count > 0) throw new DomainValidationException(errors);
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

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
