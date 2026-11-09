namespace Creditor.Domain.Treasury;

/// <summary>A purpose for allocations; its optional budget is a plan, never cash.</summary>
public sealed class Project
{
    private Project() { }
    public Project(Guid businessId, string name, Guid ownerId, Guid responsibleId, string currency,
        decimal? budgetAmount, Guid actor, DateTimeOffset at)
    {
        TreasuryRules.RequiredId(businessId, "businessId");
        TreasuryRules.RequiredId(ownerId, "ownerId");
        TreasuryRules.RequiredId(responsibleId, "responsibleId");
        TreasuryRules.RequiredId(actor, "actor");
        Name = TreasuryRules.Text(name, "name", 160); Currency = TreasuryRules.Currency(currency);
        BudgetCents = budgetAmount.HasValue ? TreasuryRules.Cents(budgetAmount.Value, "budgetAmount") : null;
        Id = Guid.NewGuid(); BusinessId = businessId; OwnerId = ownerId; ResponsibleId = responsibleId;
        CreatedBy = actor; CreatedAt = at;
    }
    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public string Name { get; private set; } = "";
    public Guid OwnerId { get; private set; }
    public Guid ResponsibleId { get; private set; }
    public string Currency { get; private set; } = "";
    public long? BudgetCents { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
