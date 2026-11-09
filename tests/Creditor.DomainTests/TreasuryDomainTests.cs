using Creditor.Domain.Common;
using Creditor.Domain.Treasury;

namespace Creditor.DomainTests;

public sealed class TreasuryDomainTests
{
    private static readonly Guid Actor = Guid.NewGuid(), Holder = Guid.NewGuid(), Andes = Guid.NewGuid(), Marina = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 11, 2);
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly string Hash = new('a', 64);
    private static CashAccount Account() => new(Guid.NewGuid(), "Recorded cash", "USD", Holder, "bank", "1234", Actor, Now);
    private static AllocationDraft Line(Guid owner, decimal amount) => new(owner, Holder, null, amount);
    private static MovementDraft Draft(decimal amount, string direction = "in", params AllocationDraft[] lines)
        => new(direction, direction == "in" ? "thirdParty" : "expense", amount, Today, Guid.NewGuid().ToString(), "Recorded funds", Holder, lines);
    private static CashMovement Post(CashAccount account, MovementDraft draft)
        => account.PostMovement(draft, Guid.NewGuid(), Hash, Actor, Now, Today);

    [Fact]
    public void AccountHolderIsNotAutomaticallyAnEconomicOwner()
    {
        var account = Account();
        Post(account, Draft(1000m, "in", Line(Andes, 600m), Line(Marina, 400m)));
        Post(account, Draft(250m, "out", Line(Andes, 250m)));
        Assert.Equal(75000, account.BalanceCents);
        Assert.Equal(35000, account.OwnerBalanceCents(Andes));
        Assert.Equal(40000, account.OwnerBalanceCents(Marina));
        Assert.Equal(0, account.OwnerBalanceCents(Holder));
        Assert.Equal(0, account.UnassignedBalanceCents);
        Assert.Equal(account.BalanceCents, account.OwnerBalanceCents(Andes) + account.OwnerBalanceCents(Marina) + account.UnassignedBalanceCents);
        Assert.All(account.Operations, operation => Assert.Equal(Actor, operation.CreatedBy));
    }

    [Fact]
    public void RejectedOwnerSpendingLeavesCashHistoryAllocationsAndVersionUnchanged()
    {
        var account = Account();
        var receipt = Post(account, Draft(100m, "in", Line(Andes, 100m)));
        var version = account.Version;
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(1m, "out", Line(Holder, 1m))));
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(101m, "out", Line(Andes, 101m))));
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(1m, "out")));
        Assert.Equal(10000, account.BalanceCents); Assert.Equal(version, account.Version);
        Assert.Single(account.Movements); Assert.Single(receipt.Allocations); Assert.Single(account.Operations);
    }

    [Fact]
    public void ClassifyingSpentUnassignedCashCannotOverstateOwnerFunds()
    {
        var account = Account();
        var receipt = Post(account, Draft(100m, "in", Line(Andes, 20m)));
        Post(account, Draft(50m, "out"));
        var version = account.Version;
        Assert.Throws<DomainValidationException>(() => account.Allocate(receipt.Id, [Line(Andes, 40m)], Guid.NewGuid(), Hash, Actor, Now));
        Assert.Equal(version, account.Version); Assert.Single(receipt.Allocations);
        account.Allocate(receipt.Id, [Line(Marina, 30m)], Guid.NewGuid(), Hash, Actor, Now);
        Assert.Equal(5000, account.BalanceCents); Assert.Equal(0, account.UnassignedBalanceCents);
        Assert.Equal(2000, account.OwnerBalanceCents(Andes)); Assert.Equal(3000, account.OwnerBalanceCents(Marina));
        Assert.Equal(5000, receipt.UnassignedCents); // Historical classification remainder differs from available cash.
    }

    [Fact]
    public void AllocationIsAppendOnlyAndCannotExceedTheMovementRemainder()
    {
        var account = Account(); var receipt = Post(account, Draft(100m));
        account.Allocate(receipt.Id, [Line(Andes, 60m)], Guid.NewGuid(), Hash, Actor, Now);
        Assert.Throws<DomainValidationException>(() => account.Allocate(receipt.Id, [Line(Marina, 41m)], Guid.NewGuid(), Hash, Actor, Now));
        account.Allocate(receipt.Id, [Line(Marina, 40m)], Guid.NewGuid(), Hash, Actor, Now);
        Assert.Equal(10000, account.BalanceCents); Assert.Equal(2, receipt.Allocations.Count);
        Assert.Throws<NotSupportedException>(() => ((ICollection<FundAllocation>)receipt.Allocations).Clear());
        Assert.Throws<NotSupportedException>(() => ((ICollection<CashMovement>)account.Movements).Clear());
        Assert.Empty(typeof(CashMovement).GetConstructors()); Assert.Empty(typeof(FundAllocation).GetConstructors());
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(1.001)] [InlineData(10000000)]
    public void InvalidMoneyCannotBecomeCash(double amount)
    { Assert.Throws<DomainValidationException>(() => Post(Account(), Draft(Convert.ToDecimal(amount)))); }

    [Fact]
    public void AccountMaximumAndOpeningPositionAreEnforced()
    {
        var account = Account(); Post(account, Draft(9_999_999.99m) with { Kind = "opening" });
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(0.01m)));
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(1m) with { Kind = "opening" }));
        Assert.Single(account.Movements);
    }

    [Theory]
    [InlineData("1999-12-31")] [InlineData("2026-11-03")] [InlineData("2101-01-01")]
    public void CashMovementsCannotBeFutureDatedOrOutsideSupportedDates(string date)
    { Assert.Throws<DomainValidationException>(() => Post(Account(), Draft(1m) with { BookedOn = DateOnly.Parse(date) })); }

    [Fact]
    public void CurrencyKindReferenceAndCommandIdentityCannotBeSilentlyChanged()
    {
        var account = Account(); var id = Guid.NewGuid(); var draft = Draft(100m) with { Reference = " ref-01 " };
        account.PostMovement(draft, id, Hash, Actor, Now, Today);
        Assert.Throws<TreasuryConflictException>(() => Post(account, draft with { Reference = "REF-01" }));
        Assert.Throws<TreasuryConflictException>(() => account.PostMovement(Draft(1m), id, Hash, Actor, Now, Today));
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(1m) with { Currency = "PEN" }));
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(1m) with { Kind = "transfer" }));
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(1m) with { Kind = "expense" }));
        Assert.Single(account.Movements); Assert.Equal("ref-01", account.Movements.Single().Reference);
    }

    [Fact]
    public void InvalidAccountMetadataAndExcessAllocationAreRejected()
    {
        Assert.Throws<DomainValidationException>(() => new CashAccount(Guid.NewGuid(), "Account", "USD", Holder, "bank", "12345", Actor, Now));
        var account = Account();
        Assert.Throws<DomainValidationException>(() => Post(account, Draft(100m, "in", Line(Andes, 100.01m))));
        Assert.Empty(account.Movements); Assert.Empty(account.Operations);
    }
}
