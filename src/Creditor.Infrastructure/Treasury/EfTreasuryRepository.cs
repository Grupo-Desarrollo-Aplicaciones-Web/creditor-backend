using Creditor.Application.Common;
using Creditor.Application.Treasury;
using Creditor.Domain.Treasury;
using Creditor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Creditor.Infrastructure.Treasury;

public sealed class EfTreasuryRepository(CreditorDbContext db) : ITreasuryRepository
{
    public Task<Party?> FindPartyAsync(Guid businessId, Guid id, CancellationToken ct)
        => db.TreasuryParties.AsNoTracking().SingleOrDefaultAsync(party => party.Id == id && party.BusinessId == businessId, ct);
    public Task<Project?> FindProjectAsync(Guid businessId, Guid id, CancellationToken ct)
        => db.TreasuryProjects.AsNoTracking().SingleOrDefaultAsync(project => project.Id == id && project.BusinessId == businessId, ct);
    public Task<CashOperation?> FindOperationAsync(Guid businessId, Guid requestId, CancellationToken ct)
        => db.CashOperations.AsNoTracking().SingleOrDefaultAsync(operation => operation.BusinessId == businessId && operation.RequestId == requestId, ct);
    public Task<CashAccount?> FindAccountAsync(Guid businessId, Guid id, bool tracking, CancellationToken ct)
    {
        var query = Accounts(businessId).Where(account => account.Id == id);
        return (tracking ? query.AsTracking() : query.AsNoTracking()).SingleOrDefaultAsync(ct);
    }
    public async Task<IReadOnlyList<Party>> ListPartiesAsync(Guid businessId, CancellationToken ct)
        => await db.TreasuryParties.AsNoTracking().Where(party => party.BusinessId == businessId).OrderBy(party => party.Name).ThenBy(party => party.Id).ToListAsync(ct);
    public async Task<IReadOnlyList<Project>> ListProjectsAsync(Guid businessId, CancellationToken ct)
        => await db.TreasuryProjects.AsNoTracking().Where(project => project.BusinessId == businessId).OrderBy(project => project.Name).ThenBy(project => project.Id).ToListAsync(ct);
    public async Task<IReadOnlyList<CashAccount>> ListAccountsAsync(Guid businessId, CancellationToken ct)
        => await Accounts(businessId).AsNoTracking().OrderBy(account => account.Name).ThenBy(account => account.Id).ToListAsync(ct);
    private IQueryable<CashAccount> Accounts(Guid businessId)
        => db.CashAccounts.Where(account => account.BusinessId == businessId).Include(account => account.Movements)
            .ThenInclude(movement => movement.Allocations).Include(account => account.Operations).AsSingleQuery();
    public void Add(Party party) => db.TreasuryParties.Add(party);
    public void Add(Project project) => db.TreasuryProjects.Add(project);
    public void Add(CashAccount account) => db.CashAccounts.Add(account);
    public void Update(CashAccount account)
    {
        foreach (var movement in account.Movements)
        {
            if (db.Entry(movement).State == EntityState.Detached) db.CashMovements.Add(movement);
            foreach (var allocation in movement.Allocations)
                if (db.Entry(allocation).State == EntityState.Detached) db.FundAllocations.Add(allocation);
        }
        foreach (var operation in account.Operations)
            if (db.Entry(operation).State == EntityState.Detached) db.CashOperations.Add(operation);
    }
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ApiException("concurrent_update", 409); }
        catch (DbUpdateException exception) when (MySqlErrors.IsContention(exception.InnerException))
        { throw new ApiException("concurrent_update", 409); }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteErrorCode: 5 or 6 })
        { throw new ApiException("concurrent_update", 409); }
        catch (DbUpdateException exception) when (Duplicate(exception) is not null)
        { throw new ApiException(Duplicate(exception)!, 409); }
    }
    private static string? Duplicate(DbUpdateException exception)
    {
        var constraint = exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
            ? postgres.ConstraintName : null;
        if (constraint == "ux_treasury_operation_request") return "idempotency_conflict";
        if (constraint == "ux_treasury_movement_reference") return "duplicate_movement_reference";
        if (exception.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 } sqlite)
        {
            if (sqlite.Message.Contains("RequestId", StringComparison.Ordinal)) return "idempotency_conflict";
            if (sqlite.Message.Contains("NormalizedReference", StringComparison.Ordinal)) return "duplicate_movement_reference";
        }
        if (MySqlErrors.IsDuplicate(exception.InnerException, "ux_treasury_operation_request")) return "idempotency_conflict";
        if (MySqlErrors.IsDuplicate(exception.InnerException, "ux_treasury_movement_reference")) return "duplicate_movement_reference";
        return null;
    }
}
