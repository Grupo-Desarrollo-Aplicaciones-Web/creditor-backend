using Creditor.Application.Common;
using Creditor.Domain.AccountsPayable;
using Creditor.Domain.Common;

namespace Creditor.Application.AccountsPayable;

/// <summary>Coordinates use cases through domain objects and persistence ports.</summary>
public sealed class AccountsPayableService(IAccountsPayableRepository repository,
    IAccountsPayableQueries queries, ICurrentUser currentUser, IClock clock) : IAccountsPayableService
{
    public async Task<SupplierResource> CreateSupplierAsync(CreateSupplierRequest request, CancellationToken ct)
    {
        Supplier supplier;
        try { supplier = new(currentUser.BusinessId, request.Name, request.Email, request.TaxId, request.Phone, clock.UtcNow); }
        catch (DomainValidationException exception) { throw Invalid(exception, 400); }
        repository.Add(supplier);
        await repository.SaveChangesAsync(ct);
        return new(supplier.Id, supplier.BusinessId, supplier.Name, supplier.Email, supplier.TaxId, supplier.Phone);
    }

    public async Task<PurchaseResource> CreatePurchaseAsync(CreatePurchaseRequest request, CancellationToken ct)
    {
        Purchase purchase;
        try
        {
            purchase = new(currentUser.BusinessId, request.SupplierId, request.Reference, request.Description,
                request.Currency, request.Amount, request.PurchasedOn, request.DueOn, clock.UtcNow, clock.Today);
        }
        catch (DomainValidationException exception) { throw Invalid(exception, 400); }
        if (!await repository.SupplierExistsAsync(currentUser.BusinessId, purchase.SupplierId, ct))
            throw new ApiException("resource_not_found", 404);
        if (await repository.ReferenceExistsAsync(currentUser.BusinessId, purchase.SupplierId, purchase.NormalizedReference, ct))
            throw new ApiException("duplicate_reference", 409);
        repository.Add(purchase);
        await repository.SaveChangesAsync(ct);
        return new(purchase.Id, purchase.BusinessId, purchase.SupplierId, purchase.Reference, purchase.Description,
            purchase.Currency, purchase.Amount, purchase.PaidAmount, purchase.Balance, purchase.PurchasedOn,
            purchase.DueOn, purchase.StatusOn(clock.Today), purchase.CreatedAt);
    }

    public async Task<PaymentResource> CreatePaymentAsync(Guid purchaseId, CreatePaymentRequest request, CancellationToken ct)
    {
        var purchase = await repository.FindPurchaseAsync(currentUser.BusinessId, purchaseId, ct)
            ?? throw new ApiException("resource_not_found", 404);
        Payment payment;
        try { payment = purchase.RecordPayment(request.Amount, request.PaidOn, request.Note, request.Currency, clock.UtcNow, clock.Today); }
        catch (DomainValidationException exception) { throw Invalid(exception, 422); }
        repository.Update(purchase);
        await repository.SaveChangesAsync(ct);
        return new(payment.Id, payment.BusinessId, payment.PurchaseId, payment.Amount, payment.Currency,
            payment.PaidOn, payment.Note, payment.CreatedAt);
    }

    public Task<PageResource<SupplierResource>> ListSuppliersAsync(int page, int pageSize, string? query, CancellationToken ct)
        => queries.ListSuppliersAsync(page, pageSize, query, ct);
    public Task<SupplierResource> GetSupplierAsync(Guid id, CancellationToken ct) => queries.GetSupplierAsync(id, ct);
    public Task<PageResource<PurchaseResource>> ListPurchasesAsync(PurchaseQuery query, CancellationToken ct)
        => queries.ListPurchasesAsync(query, ct);
    public Task<PurchaseResource> GetPurchaseAsync(Guid id, CancellationToken ct) => queries.GetPurchaseAsync(id, ct);
    public Task<PageResource<PaymentResource>> ListPaymentsAsync(Guid purchaseId, int page, int pageSize, CancellationToken ct)
        => queries.ListPaymentsAsync(purchaseId, page, pageSize, ct);
    public Task<PaymentResource> GetPaymentAsync(Guid purchaseId, Guid id, CancellationToken ct)
        => queries.GetPaymentAsync(purchaseId, id, ct);
    public Task<ObligationSummaryResource> GetSummaryAsync(PurchaseQuery query, CancellationToken ct)
        => queries.GetSummaryAsync(query, ct);
    public Task<byte[]> ExportPurchasesAsync(PurchaseQuery query, CancellationToken ct) => queries.ExportPurchasesAsync(query, ct);

    private static ApiException Invalid(DomainValidationException exception, int status)
        => new("validation_failed", status, exception.Errors.ToDictionary(entry => entry.Key, entry => entry.Value));
}
