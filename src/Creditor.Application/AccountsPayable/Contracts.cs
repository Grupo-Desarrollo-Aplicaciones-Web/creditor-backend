namespace Creditor.Application.AccountsPayable;

public sealed record PageResource<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record CreateSupplierRequest(string Name, string? Email = null, string? TaxId = null, string? Phone = null);
public sealed record SupplierResource(Guid Id, Guid OrganizationId, string Name, string? Email, string? TaxId, string? Phone);

public sealed record CreatePurchaseRequest(Guid SupplierId, string Reference, string Description,
    string Currency, decimal Amount, DateOnly PurchasedOn, DateOnly DueOn);
public sealed record PurchaseResource(Guid Id, Guid OrganizationId, Guid SupplierId, string Reference,
    string Description, string Currency, decimal Amount, decimal PaidAmount, decimal Balance,
    DateOnly PurchasedOn, DateOnly DueOn, string Status, DateTimeOffset CreatedAt);
public sealed record PurchaseQuery(int Page = 1, int PageSize = 20, string? Query = null,
    Guid? SupplierId = null, string? Currency = null, string? Status = null,
    DateOnly? DueFrom = null, DateOnly? DueTo = null);

public sealed record CreatePaymentRequest(decimal Amount, DateOnly PaidOn, string? Note = null, string? Currency = null);
public sealed record PaymentResource(Guid Id, Guid OrganizationId, Guid PurchaseId, decimal Amount,
    string Currency, DateOnly PaidOn, string? Note, DateTimeOffset CreatedAt);

public sealed record ObligationSummaryResource(DateOnly AsOfDate, IReadOnlyList<CurrencySummaryResource> Currencies);
public sealed record CurrencySummaryResource(string Currency, int PurchaseCount, int OutstandingCount,
    decimal TotalAmount, decimal PaidAmount, decimal OutstandingBalance, decimal OverdueBalance, decimal DueSoonBalance);

/// <summary>Business operations used by REST controllers independently of the persistence adapter.</summary>
public interface IAccountsPayableService
{
    Task<PageResource<SupplierResource>> ListSuppliersAsync(int page, int pageSize, string? query, CancellationToken ct);
    Task<SupplierResource> GetSupplierAsync(Guid id, CancellationToken ct);
    Task<SupplierResource> CreateSupplierAsync(CreateSupplierRequest request, CancellationToken ct);
    Task<PageResource<PurchaseResource>> ListPurchasesAsync(PurchaseQuery query, CancellationToken ct);
    Task<PurchaseResource> GetPurchaseAsync(Guid id, CancellationToken ct);
    Task<PurchaseResource> CreatePurchaseAsync(CreatePurchaseRequest request, CancellationToken ct);
    Task<PageResource<PaymentResource>> ListPaymentsAsync(Guid purchaseId, int page, int pageSize, CancellationToken ct);
    Task<PaymentResource> GetPaymentAsync(Guid purchaseId, Guid id, CancellationToken ct);
    Task<PaymentResource> CreatePaymentAsync(Guid purchaseId, CreatePaymentRequest request, CancellationToken ct);
    Task<byte[]> ExportPurchasesAsync(PurchaseQuery query, CancellationToken ct);
    Task<ObligationSummaryResource> GetSummaryAsync(PurchaseQuery query, CancellationToken ct);
}
