using Creditor.Application.AccountsPayable;
using Creditor.Application.Common;
using Creditor.Domain.AccountsPayable;
using Creditor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Creditor.Infrastructure.AccountsPayable;

/// <summary>Persists a purchase and its payments atomically with optimistic concurrency.</summary>
public sealed class EfAccountsPayableRepository(CreditorDbContext db) : IAccountsPayableRepository
{
    public Task<bool> SupplierExistsAsync(Guid businessId, Guid supplierId, CancellationToken ct)
        => db.Suppliers.AnyAsync(supplier => supplier.Id == supplierId && supplier.BusinessId == businessId, ct);
    public Task<bool> ReferenceExistsAsync(Guid businessId, Guid supplierId, string normalizedReference, CancellationToken ct)
        => db.Purchases.AnyAsync(purchase => purchase.BusinessId == businessId && purchase.SupplierId == supplierId
            && purchase.NormalizedReference == normalizedReference, ct);
    public Task<Purchase?> FindPurchaseAsync(Guid businessId, Guid id, CancellationToken ct)
        => db.Purchases.AsTracking().Include(purchase => purchase.Payments)
            .SingleOrDefaultAsync(purchase => purchase.Id == id && purchase.BusinessId == businessId, ct);
    public void Add(Supplier supplier) => db.Suppliers.Add(supplier);
    public void Add(Purchase purchase) => db.Purchases.Add(purchase);
    // Explicitly insert the new child before EF detects changes on the tracked purchase.
    public void Add(Payment payment) => db.Payments.Add(payment);

    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ApiException("concurrent_update", 409); }
        catch (DbUpdateException exception) when (MySqlErrors.IsContention(exception.InnerException))
        { throw new ApiException("concurrent_update", 409); }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteErrorCode: 5 or 6 })
        { throw new ApiException("concurrent_update", 409); }
        catch (DbUpdateException exception) when (IsDuplicateReference(exception))
        { throw new ApiException("duplicate_reference", 409); }
    }

    private static bool IsDuplicateReference(DbUpdateException exception) => exception.InnerException switch
    {
        PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_purchases_supplier_reference" } => true,
        SqliteException { SqliteExtendedErrorCode: 2067 } sqlite => sqlite.Message.Contains("NormalizedReference", StringComparison.Ordinal),
        _ => MySqlErrors.IsDuplicate(exception.InnerException, "ux_purchases_supplier_reference")
    };
}
