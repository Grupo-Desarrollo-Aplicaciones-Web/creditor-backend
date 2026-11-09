namespace Creditor.Domain.Treasury;

/// <summary>A person/company, independent of login roles and account ownership permissions.</summary>
public sealed class Party
{
    private Party() { }
    public Party(Guid businessId, string name, string type, Guid actor, DateTimeOffset at)
    {
        TreasuryRules.RequiredId(businessId, "businessId");
        TreasuryRules.RequiredId(actor, "actor");
        Name = TreasuryRules.Text(name, "name", 160);
        Type = type?.Trim().ToLowerInvariant() ?? "";
        if (Type is not ("person" or "company")) throw TreasuryRules.Invalid("type", "Choose person or company.");
        Id = Guid.NewGuid(); BusinessId = businessId; CreatedBy = actor; CreatedAt = at;
    }
    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public string Name { get; private set; } = "";
    public string Type { get; private set; } = "";
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
