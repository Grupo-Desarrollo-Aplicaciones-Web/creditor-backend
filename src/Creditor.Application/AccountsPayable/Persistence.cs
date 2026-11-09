using Creditor.Domain.AccountsPayable;

namespace Creditor.Application.AccountsPayable;

/// <summary>Aggregate persistence port; implementations must scope every lookup to the business.</summary>
public interface IAccountsPayableRepository
{
    Task<bool> SupplierExistsAsync(Guid businessId, Guid supplierId, CancellationToken ct);
    Task<bool> ReferenceExistsAsync(Guid businessId, Guid supplierId, string normalizedReference, CancellationToken ct);
    Task<Purchase?> FindPurchaseAsync(Guid businessId, Guid id, CancellationToken ct);
    void Add(Supplier supplier);
    void Add(Purchase purchase);
    void Update(Purchase purchase);
    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>Read projections; implementations expose resources without leaking IQueryable or EF types.</summary>
public interface IAccountsPayableQueries
{
    Task<PageResource<SupplierResource>> ListSuppliersAsync(int page, int pageSize, string? query, CancellationToken ct);
    Task<SupplierResource> GetSupplierAsync(Guid id, CancellationToken ct);
    Task<PageResource<PurchaseResource>> ListPurchasesAsync(PurchaseQuery query, CancellationToken ct);
    Task<PurchaseResource> GetPurchaseAsync(Guid id, CancellationToken ct);
    Task<PageResource<PaymentResource>> ListPaymentsAsync(Guid purchaseId, int page, int pageSize, CancellationToken ct);
    Task<PaymentResource> GetPaymentAsync(Guid purchaseId, Guid id, CancellationToken ct);
    Task<ObligationSummaryResource> GetSummaryAsync(PurchaseQuery query, CancellationToken ct);
    Task<byte[]> ExportPurchasesAsync(PurchaseQuery query, CancellationToken ct);
}
