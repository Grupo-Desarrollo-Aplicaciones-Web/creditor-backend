namespace Creditor.Domain.Treasury;

/// <summary>Consistency boundary for cash, economic-owner balances and command deduplication.</summary>
public sealed class CashAccount
{
    private readonly List<CashMovement> _movements = [];
    private readonly List<CashOperation> _operations = [];
    private CashAccount() { }
    public CashAccount(Guid businessId, string name, string currency, Guid holderId, string kind, string? ending,
        Guid actor, DateTimeOffset at)
    {
        TreasuryRules.RequiredId(businessId, "businessId"); TreasuryRules.RequiredId(holderId, "holderId");
        TreasuryRules.RequiredId(actor, "actor");
        Name = TreasuryRules.Text(name, "name", 160); Currency = TreasuryRules.Currency(currency);
        Kind = kind?.Trim().ToLowerInvariant() ?? "";
        if (Kind is not ("bank" or "cash")) throw TreasuryRules.Invalid("kind", "Choose bank or cash.");
        Ending = ending?.Trim() ?? "";
        if (Ending.Length > 4 || Ending.Any(c => c is < '0' or > '9'))
            throw TreasuryRules.Invalid("ending", "Use at most four digits; do not submit a full bank account number.");
        Id = Guid.NewGuid(); BusinessId = businessId; HolderId = holderId; CreatedBy = actor; CreatedAt = at; Version = Guid.NewGuid();
    }
    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public string Name { get; private set; } = "";
    public string Currency { get; private set; } = "";
    public Guid HolderId { get; private set; }
    public string Kind { get; private set; } = "";
    public string Ending { get; private set; } = "";
    public Guid Version { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public IReadOnlyCollection<CashMovement> Movements => _movements.AsReadOnly();
    public IReadOnlyCollection<CashOperation> Operations => _operations.AsReadOnly();
    public long BalanceCents => _movements.Sum(movement => movement.SignedCents);
    public long OwnerBalanceCents(Guid ownerId) => _movements.Sum(movement => Math.Sign(movement.SignedCents)
        * movement.Allocations.Where(allocation => allocation.OwnerId == ownerId).Sum(allocation => allocation.Cents));
    public long UnassignedBalanceCents => BalanceCents - _movements.Sum(movement => Math.Sign(movement.SignedCents)
        * movement.Allocations.Sum(allocation => allocation.Cents));

    public CashMovement PostMovement(MovementDraft draft, Guid requestId, string requestHash, Guid actor, DateTimeOffset at, DateOnly today)
    {
        ValidateCommand(requestId, actor);
        if (draft.Currency is not null && TreasuryRules.Currency(draft.Currency) != Currency)
            throw TreasuryRules.Invalid("currency", "Movement currency must match the account currency.");
        var movement = new CashMovement(BusinessId, Id, draft, actor, at, today);
        if (_movements.Any(existing => existing.NormalizedReference == movement.NormalizedReference))
            throw new TreasuryConflictException("duplicate_movement_reference");
        if (movement.Kind == "opening" && _movements.Count > 0)
            throw TreasuryRules.Invalid("kind", "An opening balance must be the first movement of the account.");
        var allocations = BuildAllocations(movement, draft.Allocations, actor, at);
        EnsureBalances(BalanceCents + movement.SignedCents, Math.Sign(movement.SignedCents), allocations);
        var operation = new CashOperation(this, movement.Id, requestId, requestHash, "movement", actor, at);
        movement.Append(allocations); _movements.Add(movement); _operations.Add(operation); Version = Guid.NewGuid();
        return movement;
    }

    public CashMovement Allocate(Guid movementId, IReadOnlyList<AllocationDraft> drafts, Guid requestId, string requestHash,
        Guid actor, DateTimeOffset at)
    {
        ValidateCommand(requestId, actor);
        var movement = _movements.SingleOrDefault(item => item.Id == movementId)
            ?? throw TreasuryRules.Invalid("movementId", "Movement does not belong to this account.");
        if (drafts.Count == 0) throw TreasuryRules.Invalid("allocations", "Submit at least one allocation.");
        var allocations = BuildAllocations(movement, drafts, actor, at);
        EnsureBalances(BalanceCents, Math.Sign(movement.SignedCents), allocations);
        var operation = new CashOperation(this, movement.Id, requestId, requestHash, "allocate", actor, at);
        movement.Append(allocations); _operations.Add(operation); Version = Guid.NewGuid();
        return movement;
    }

    private static List<FundAllocation> BuildAllocations(CashMovement movement, IReadOnlyList<AllocationDraft> drafts,
        Guid actor, DateTimeOffset at)
    {
        if (drafts.Count > 100) throw TreasuryRules.Invalid("allocations", "Submit at most 100 allocations per command.");
        var allocations = drafts.Select(draft => new FundAllocation(movement, draft, actor, at)).ToList();
        if (allocations.Sum(allocation => allocation.Cents) > movement.UnassignedCents)
            throw TreasuryRules.Invalid("allocations", "Allocations cannot exceed the movement's unassigned amount.");
        return allocations;
    }

    private void EnsureBalances(long nextBalance, int sign, IReadOnlyList<FundAllocation> additions)
    {
        if (nextBalance < 0) throw TreasuryRules.Invalid("amount", "The account has insufficient recorded cash.");
        if (nextBalance > TreasuryRules.MaximumCents) throw TreasuryRules.Invalid("amount", "The account balance cannot exceed 9999999.99.");
        var owners = _movements.SelectMany(movement => movement.Allocations).Select(allocation => allocation.OwnerId)
            .Concat(additions.Select(allocation => allocation.OwnerId)).Distinct().ToList();
        var balances = owners.Select(owner => OwnerBalanceCents(owner)
            + sign * additions.Where(allocation => allocation.OwnerId == owner).Sum(allocation => allocation.Cents)).ToList();
        if (balances.Any(balance => balance < 0)) throw TreasuryRules.Invalid("allocations", "The economic owner has insufficient funds in this account.");
        if (balances.Sum() > nextBalance)
            throw TreasuryRules.Invalid("allocations", "The unassigned cash is insufficient; specify the economic owner's funds being spent.");
    }

    private void ValidateCommand(Guid requestId, Guid actor)
    {
        TreasuryRules.RequiredId(requestId, "requestId"); TreasuryRules.RequiredId(actor, "actor");
        if (_operations.Any(operation => operation.RequestId == requestId))
            throw new TreasuryConflictException("idempotency_conflict");
    }
}
