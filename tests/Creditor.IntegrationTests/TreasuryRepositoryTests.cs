using Creditor.Application.Common;
using Creditor.Application.Treasury;
using Creditor.Domain.Treasury;
using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Creditor.IntegrationTests;

public sealed class TreasuryRepositoryTests
{
    [Fact]
    public async Task OlderSqliteDatabaseIsRefusedWithoutDeletingItsData()
    {
        var path = CreditorApiFactory.CreateDatabasePath();
        try
        {
            await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync(); using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE legacy_sentinel (Value TEXT NOT NULL); INSERT INTO legacy_sentinel VALUES ('preserve-me');";
                await command.ExecuteNonQueryAsync();
            }
            using (var factory = new CreditorApiFactory(path))
            {
                var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateApiClient());
                Assert.Contains("Existing data was preserved", exception.Message);
            }
            await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync(); using var command = connection.CreateCommand();
                command.CommandText = "SELECT Value FROM legacy_sentinel";
                Assert.Equal("preserve-me", await command.ExecuteScalarAsync());
            }
        }
        finally { CreditorApiFactory.DeleteDatabase(path); }
    }

    [Fact]
    public async Task NewAggregateChildrenAreInsertedAndDoNotMasqueradeAsConcurrentUpdates()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        using var scope = factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITreasuryRepository>();
        var db = scope.ServiceProvider.GetRequiredService<CreditorDbContext>();
        var account = (await repository.FindAccountAsync(s.Owner.BusinessId, s.AccountId, true, default))!;
        account.PostMovement(new("in", "thirdParty", 100m, DateOnly.Parse(ApiScenario.PaidOn), "CHILD-001", "Explicit new entries", s.HolderId,
            [new(s.AndesId, s.HolderId, s.ProjectId, 100m)]), Guid.NewGuid(), new string('a', 64), s.Owner.User.GetProperty("id").GetGuid(),
            DateTimeOffset.UtcNow, DateOnly.FromDateTime(DateTime.UtcNow));
        repository.Update(account);
        Assert.All(db.ChangeTracker.Entries().Where(entry => entry.Entity is CashMovement or FundAllocation or CashOperation),
            entry => Assert.Equal(EntityState.Added, entry.State));
        await repository.SaveChangesAsync(default);
        Assert.Equal(1, await db.FundAllocations.CountAsync()); Assert.Equal(1, await db.CashOperations.CountAsync());
    }

    [Fact]
    public async Task StaleAggregateSaveRollsBackItsCashAllocationAndCommandReceipt()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        await s.PostAsync(100m, allocations: [s.Line(s.AndesId, 100m)]);
        using var first = factory.Services.CreateScope(); using var second = factory.Services.CreateScope();
        var a = first.ServiceProvider.GetRequiredService<ITreasuryRepository>(); var b = second.ServiceProvider.GetRequiredService<ITreasuryRepository>();
        var accountA = (await a.FindAccountAsync(s.Owner.BusinessId, s.AccountId, true, default))!;
        var accountB = (await b.FindAccountAsync(s.Owner.BusinessId, s.AccountId, true, default))!;
        void Spend(CashAccount account) => account.PostMovement(new("out", "expense", 80m, DateOnly.Parse(ApiScenario.PaidOn),
            Guid.NewGuid().ToString(), "Competing recorded expense", s.HolderId, [new(s.AndesId, s.HolderId, null, 80m)]),
            Guid.NewGuid(), new string('a', 64), s.Owner.User.GetProperty("id").GetGuid(), DateTimeOffset.UtcNow, DateOnly.FromDateTime(DateTime.UtcNow));
        Spend(accountA); Spend(accountB); a.Update(accountA); b.Update(accountB);
        await a.SaveChangesAsync(default);
        var error = await Assert.ThrowsAsync<ApiException>(() => b.SaveChangesAsync(default));
        Assert.Equal("concurrent_update", error.Code);
        using var verification = factory.Services.CreateScope(); var db = verification.ServiceProvider.GetRequiredService<CreditorDbContext>();
        Assert.Equal(2, await db.CashMovements.CountAsync()); Assert.Equal(2, await db.FundAllocations.CountAsync()); Assert.Equal(2, await db.CashOperations.CountAsync());
        Assert.Equal(20m, (await s.AccountAsync()).GetProperty("balance").GetDecimal());
    }
}
