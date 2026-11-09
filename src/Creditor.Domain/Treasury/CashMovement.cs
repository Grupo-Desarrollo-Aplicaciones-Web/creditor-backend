namespace Creditor.Domain.Treasury;

/// <summary>An append-only manual cash record; classification is appended to its unassigned remainder.</summary>
public sealed class CashMovement
{
    private readonly List<FundAllocation> _allocations = [];
    private CashMovement() { }
    internal CashMovement(Guid businessId, Guid accountId, MovementDraft draft, Guid actor, DateTimeOffset at, DateOnly today)
    {
        var cents = TreasuryRules.Cents(draft.Amount);
        if (draft.Direction is not ("in" or "out")) throw TreasuryRules.Invalid("direction", "Choose in or out.");
        if (draft.Kind is not ("income" or "expense" or "thirdParty" or "reimbursement" or "loan" or "opening" or "unclassified" or "collection"))
            throw TreasuryRules.Invalid("kind", "Choose a supported manual movement kind.");
        if ((draft.Kind is "income" or "thirdParty" or "opening" or "collection") && draft.Direction != "in"
            || draft.Kind == "expense" && draft.Direction != "out")
            throw TreasuryRules.Invalid("direction", "Direction does not match the movement kind.");
        if (draft.BookedOn < new DateOnly(2000, 1, 1) || draft.BookedOn > new DateOnly(2100, 12, 31) || draft.BookedOn > today)
            throw TreasuryRules.Invalid("bookedOn", "Movement date must be between 2000-01-01 and today's business date.");
        TreasuryRules.RequiredId(draft.CounterpartyId, "counterpartyId");
        Id = Guid.NewGuid(); BusinessId = businessId; AccountId = accountId;
        SignedCents = draft.Direction == "in" ? cents : -cents;
        Kind = draft.Kind; BookedOn = draft.BookedOn;
        Reference = TreasuryRules.Text(draft.Reference, "reference", 80); NormalizedReference = Reference.ToUpperInvariant();
        Description = TreasuryRules.Text(draft.Description, "description", 200); CounterpartyId = draft.CounterpartyId;
        CreatedBy = actor; CreatedAt = at;
    }
    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid AccountId { get; private set; }
    public long SignedCents { get; private set; }
    public string Kind { get; private set; } = "";
    public DateOnly BookedOn { get; private set; }
    public string Reference { get; private set; } = "";
    public string NormalizedReference { get; private set; } = "";
    public string Description { get; private set; } = "";
    public Guid CounterpartyId { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public IReadOnlyCollection<FundAllocation> Allocations => _allocations.AsReadOnly();
    public long UnassignedCents => Math.Abs(SignedCents) - _allocations.Sum(allocation => allocation.Cents);
    internal void Append(IReadOnlyList<FundAllocation> allocations) => _allocations.AddRange(allocations);
}

public sealed class FundAllocation
{
    private FundAllocation() { }
    internal FundAllocation(CashMovement movement, AllocationDraft draft, Guid actor, DateTimeOffset at)
    {
        TreasuryRules.RequiredId(draft.OwnerId, "ownerId");
        TreasuryRules.RequiredId(draft.ResponsibleId, "responsibleId");
        if (draft.ProjectId.HasValue) TreasuryRules.RequiredId(draft.ProjectId.Value, "projectId");
        Cents = TreasuryRules.Cents(draft.Amount);
        Id = Guid.NewGuid(); BusinessId = movement.BusinessId; AccountId = movement.AccountId; MovementId = movement.Id;
        OwnerId = draft.OwnerId; ResponsibleId = draft.ResponsibleId; ProjectId = draft.ProjectId;
        CreatedBy = actor; CreatedAt = at;
    }
    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid MovementId { get; private set; }
    public Guid OwnerId { get; private set; }
    public Guid ResponsibleId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public long Cents { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}

/// <summary>A persisted command identity/audit record, committed with the aggregate mutation.</summary>
public sealed class CashOperation
{
    private CashOperation() { }
    internal CashOperation(CashAccount account, Guid movementId, Guid requestId, string requestHash, string kind, Guid actor, DateTimeOffset at)
    {
        TreasuryRules.RequiredId(requestId, "requestId");
        if (requestHash.Length != 64) throw TreasuryRules.Invalid("requestId", "A valid request fingerprint is required.");
        Id = Guid.NewGuid(); BusinessId = account.BusinessId; AccountId = account.Id; MovementId = movementId;
        RequestId = requestId; RequestHash = requestHash; Kind = kind; CreatedBy = actor; CreatedAt = at;
    }
    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid MovementId { get; private set; }
    public Guid RequestId { get; private set; }
    public string RequestHash { get; private set; } = "";
    public string Kind { get; private set; } = "";
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
