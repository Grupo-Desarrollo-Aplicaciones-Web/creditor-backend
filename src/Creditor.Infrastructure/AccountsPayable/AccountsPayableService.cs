using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Creditor.Application.AccountsPayable;
using Creditor.Application.Common;
using Creditor.Domain.AccountsPayable;
using Creditor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Creditor.Infrastructure.AccountsPayable;

/// <summary>Persists business-scoped obligations and enforces aggregate payment invariants.</summary>
public sealed class AccountsPayableService(CreditorDbContext db, ICurrentUser currentUser, IClock clock)
    : IAccountsPayableService
{
    private const decimal MaximumAmount = 999999999999.99m;
    private const int MaximumExportRows = 10000;
    private static readonly string[] Statuses = ["pending", "dueSoon", "overdue", "settled"];

    public async Task<PageResource<SupplierResource>> ListSuppliersAsync(int page, int pageSize, string? query, CancellationToken ct)
    {
        ValidatePaging(page, pageSize);
        var suppliers = db.Suppliers.AsNoTracking().Where(supplier => supplier.BusinessId == currentUser.BusinessId);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var search = query.Trim().ToUpperInvariant();
            if (search.Length > 200) throw Validation("query", "Search text cannot exceed 200 characters.");
            suppliers = suppliers.Where(supplier => supplier.Name.ToUpper().Contains(search));
        }
        var count = await suppliers.CountAsync(ct);
        var items = await suppliers.OrderBy(supplier => supplier.Name).ThenBy(supplier => supplier.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items.Select(ToResource).ToList(), page, pageSize, count);
    }

    public async Task<SupplierResource> GetSupplierAsync(Guid id, CancellationToken ct)
    {
        var supplier = await db.Suppliers.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id && item.BusinessId == currentUser.BusinessId, ct)
            ?? throw NotFound();
        return ToResource(supplier);
    }

    public async Task<SupplierResource> CreateSupplierAsync(CreateSupplierRequest request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var name = (request.Name ?? string.Empty).Trim();
        var email = EmptyToNull(request.Email);
        var taxId = EmptyToNull(request.TaxId);
        var phone = EmptyToNull(request.Phone);
        if (name.Length is < 2 or > 160) errors["name"] = ["Name must contain between 2 and 160 characters."];
        if (email is not null && (email.Length > 254 || !new EmailAddressAttribute().IsValid(email)))
            errors["email"] = ["Enter a valid email address of at most 254 characters."];
        if (taxId?.Length > 32) errors["taxId"] = ["Tax identifier cannot exceed 32 characters."];
        if (phone?.Length > 30) errors["phone"] = ["Phone cannot exceed 30 characters."];
        ThrowValidation(errors);
        var supplier = new Supplier(currentUser.BusinessId, name, email, taxId, phone, clock.UtcNow);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(ct);
        return ToResource(supplier);
    }

    public async Task<PageResource<PurchaseResource>> ListPurchasesAsync(PurchaseQuery query, CancellationToken ct)
    {
        ValidatePaging(query.Page, query.PageSize);
        var purchases = FilterPurchases(query);
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            // Status depends on exact decimal balances and today's date. Evaluate the scoped
            // aggregates consistently for PostgreSQL and SQLite instead of converting money to double.
            var candidates = await purchases.Include(purchase => purchase.Payments).ToListAsync(ct);
            var matching = candidates.Where(purchase => purchase.StatusOn(clock.Today) == query.Status)
                .OrderBy(purchase => purchase.DueOn).ThenBy(purchase => purchase.Id).ToList();
            return new(matching.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
                .Select(ToResource).ToList(), query.Page, query.PageSize, matching.Count);
        }
        var count = await purchases.CountAsync(ct);
        var items = await purchases.Include(purchase => purchase.Payments)
            .OrderBy(purchase => purchase.DueOn).ThenBy(purchase => purchase.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        return new(items.Select(ToResource).ToList(), query.Page, query.PageSize, count);
    }

    public async Task<PurchaseResource> GetPurchaseAsync(Guid id, CancellationToken ct)
        => ToResource(await FindPurchaseAsync(id, tracking: false, ct));

    public async Task<PurchaseResource> CreatePurchaseAsync(CreatePurchaseRequest request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var reference = (request.Reference ?? string.Empty).Trim();
        var description = (request.Description ?? string.Empty).Trim();
        var currency = (request.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (request.SupplierId == Guid.Empty) errors["supplierId"] = ["Select a supplier."];
        if (reference.Length is < 2 or > 80) errors["reference"] = ["Reference must contain between 2 and 80 characters."];
        if (description.Length is < 3 or > 200) errors["description"] = ["Description must contain between 3 and 200 characters."];
        if (currency is not ("PEN" or "USD")) errors["currency"] = ["Currency must be PEN or USD."];
        if (!ValidAmount(request.Amount)) errors["amount"] = ["Amount must be positive, have at most two decimals and not exceed 999999999999.99."];
        if (request.PurchasedOn == default || request.PurchasedOn > clock.Today)
            errors["purchasedOn"] = ["Purchase date must be valid and cannot be in the future."];
        if (request.DueOn == default || request.DueOn < request.PurchasedOn)
            errors["dueOn"] = ["Due date must be valid and cannot precede the purchase date."];
        ThrowValidation(errors);
        if (!await db.Suppliers.AnyAsync(supplier => supplier.Id == request.SupplierId
                && supplier.BusinessId == currentUser.BusinessId, ct)) throw NotFound();
        var normalizedReference = reference.ToUpperInvariant();
        if (await db.Purchases.AnyAsync(purchase => purchase.BusinessId == currentUser.BusinessId
                && purchase.SupplierId == request.SupplierId && purchase.NormalizedReference == normalizedReference, ct))
            throw new ApiException("duplicate_reference", 409);
        var purchase = new Purchase(currentUser.BusinessId, request.SupplierId, reference, description,
            currency, request.Amount, request.PurchasedOn, request.DueOn, clock.UtcNow);
        db.Purchases.Add(purchase);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException exception) when (IsDuplicateReference(exception))
        { throw new ApiException("duplicate_reference", 409); }
        return ToResource(purchase);
    }

    public async Task<PageResource<PaymentResource>> ListPaymentsAsync(Guid purchaseId, int page, int pageSize, CancellationToken ct)
    {
        ValidatePaging(page, pageSize);
        await EnsurePurchaseExistsAsync(purchaseId, ct);
        var payments = db.Payments.AsNoTracking().Where(payment => payment.PurchaseId == purchaseId
            && payment.BusinessId == currentUser.BusinessId);
        var count = await payments.CountAsync(ct);
        var items = await payments.OrderBy(payment => payment.PaidOn).ThenBy(payment => payment.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items.Select(ToResource).ToList(), page, pageSize, count);
    }

    public async Task<PaymentResource> GetPaymentAsync(Guid purchaseId, Guid id, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id
            && item.PurchaseId == purchaseId && item.BusinessId == currentUser.BusinessId, ct) ?? throw NotFound();
        return ToResource(payment);
    }

    public async Task<PaymentResource> CreatePaymentAsync(Guid purchaseId, CreatePaymentRequest request, CancellationToken ct)
    {
        var purchase = await FindPurchaseAsync(purchaseId, tracking: true, ct);
        var errors = new Dictionary<string, string[]>();
        if (!ValidAmount(request.Amount)) errors["amount"] = ["Amount must be positive, have at most two decimals and not exceed 999999999999.99."];
        else if (request.Amount > purchase.Balance) errors["amount"] = ["Payment cannot exceed the remaining balance."];
        if (request.PaidOn == default || request.PaidOn < purchase.PurchasedOn || request.PaidOn > clock.Today)
            errors["paidOn"] = ["Payment date must be between the purchase date and today."];
        if (request.Note?.Length > 200) errors["note"] = ["Note cannot exceed 200 characters."];
        if (request.Currency is not null && request.Currency.Trim().ToUpperInvariant() != purchase.Currency)
            errors["currency"] = ["Payment currency must match the purchase currency."];
        ThrowValidation(errors, 422);
        var payment = new Payment(currentUser.BusinessId, purchase.Id, request.Amount, purchase.Currency,
            request.PaidOn, EmptyToNull(request.Note), clock.UtcNow);
        purchase.RecordPayment(payment);
        db.Payments.Add(payment);
        try
        {
            // A single SaveChanges writes the payment and the version update in one transaction.
            // A stale aggregate version causes the entire save to roll back, including the payment.
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { throw new ApiException("concurrent_update", 409); }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteErrorCode: 5 or 6 })
        { throw new ApiException("concurrent_update", 409); }
        return ToResource(payment);
    }

    public async Task<byte[]> ExportPurchasesAsync(PurchaseQuery query, CancellationToken ct)
    {
        var today = clock.Today;
        var filtered = FilterPurchases(query).Include(purchase => purchase.Payments)
            .OrderBy(purchase => purchase.DueOn).ThenBy(purchase => purchase.Id);
        List<Purchase> candidates;
        if (string.IsNullOrWhiteSpace(query.Status))
            candidates = await filtered.Take(MaximumExportRows + 1).ToListAsync(ct);
        else
        {
            var scoped = await filtered.ToListAsync(ct);
            candidates = scoped.Where(purchase => purchase.StatusOn(today) == query.Status)
                .Take(MaximumExportRows + 1).ToList();
        }
        if (candidates.Count > MaximumExportRows)
            throw new ApiException("export_limit_exceeded", 422,
                new() { ["filters"] = ["Narrow the filters to export at most 10000 purchases."] });
        var output = new StringBuilder("id,supplierId,reference,description,currency,amount,paidAmount,balance,purchasedOn,dueOn,status\r\n");
        foreach (var purchase in candidates)
        {
            var row = ToResource(purchase);
            output.AppendJoin(',', new[] { row.Id.ToString(), row.SupplierId.ToString(), Csv(row.Reference), Csv(row.Description),
                row.Currency, row.Amount.ToString("F2", CultureInfo.InvariantCulture), row.PaidAmount.ToString("F2", CultureInfo.InvariantCulture),
                row.Balance.ToString("F2", CultureInfo.InvariantCulture), row.PurchasedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.DueOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), row.Status });
            output.Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    private IQueryable<Purchase> FilterPurchases(PurchaseQuery query)
    {
        var errors = new Dictionary<string, string[]>();
        var currency = EmptyToNull(query.Currency)?.ToUpperInvariant();
        if (currency is not null and not ("PEN" or "USD")) errors["currency"] = ["Currency must be PEN or USD."];
        if (!string.IsNullOrWhiteSpace(query.Status) && !Statuses.Contains(query.Status)) errors["status"] = ["Status must be pending, dueSoon, overdue or settled."];
        if (query.DueFrom.HasValue && query.DueTo.HasValue && query.DueFrom > query.DueTo) errors["dueTo"] = ["The end date cannot precede the start date."];
        var search = EmptyToNull(query.Query)?.ToUpperInvariant();
        if (search?.Length > 200) errors["query"] = ["Search text cannot exceed 200 characters."];
        ThrowValidation(errors);
        var purchases = db.Purchases.AsNoTracking().Where(purchase => purchase.BusinessId == currentUser.BusinessId);
        if (query.SupplierId.HasValue) purchases = purchases.Where(purchase => purchase.SupplierId == query.SupplierId.Value);
        if (currency is not null) purchases = purchases.Where(purchase => purchase.Currency == currency);
        if (query.DueFrom.HasValue) purchases = purchases.Where(purchase => purchase.DueOn >= query.DueFrom.Value);
        if (query.DueTo.HasValue) purchases = purchases.Where(purchase => purchase.DueOn <= query.DueTo.Value);
        if (search is not null)
        {
            var suppliers = db.Suppliers.Where(supplier => supplier.BusinessId == currentUser.BusinessId
                && supplier.Name.ToUpper().Contains(search)).Select(supplier => supplier.Id);
            purchases = purchases.Where(purchase => purchase.Reference.ToUpper().Contains(search)
                || purchase.Description.ToUpper().Contains(search) || suppliers.Contains(purchase.SupplierId));
        }
        return purchases;
    }

    private async Task<Purchase> FindPurchaseAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var purchases = db.Purchases.Where(purchase => purchase.Id == id && purchase.BusinessId == currentUser.BusinessId);
        purchases = tracking ? purchases.AsTracking() : purchases.AsNoTracking();
        return await purchases.Include(purchase => purchase.Payments).SingleOrDefaultAsync(ct) ?? throw NotFound();
    }

    private async Task EnsurePurchaseExistsAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Purchases.AnyAsync(purchase => purchase.Id == id && purchase.BusinessId == currentUser.BusinessId, ct))
            throw NotFound();
    }

    private static bool IsDuplicateReference(DbUpdateException exception) => exception.InnerException switch
    {
        PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_purchases_supplier_reference" } => true,
        SqliteException { SqliteExtendedErrorCode: 2067 } sqlite => sqlite.Message.Contains("NormalizedReference", StringComparison.Ordinal),
        _ => false
    };

    private static bool ValidAmount(decimal amount) => amount > 0 && amount <= MaximumAmount && decimal.Round(amount, 2) == amount;
    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ApiException NotFound() => new("resource_not_found", 404);
    private static ApiException Validation(string field, string message) => new("validation_failed", 400, new() { [field] = [message] });
    private static void ThrowValidation(Dictionary<string, string[]> errors, int statusCode = 400)
    { if (errors.Count != 0) throw new ApiException("validation_failed", statusCode, errors); }
    private static void ValidatePaging(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw Validation("page", "Page must be positive and pageSize must be between 1 and 100.");
    }

    private static SupplierResource ToResource(Supplier supplier) => new(supplier.Id, supplier.BusinessId,
        supplier.Name, supplier.Email, supplier.TaxId, supplier.Phone);
    private PurchaseResource ToResource(Purchase purchase) => new(purchase.Id, purchase.BusinessId, purchase.SupplierId,
        purchase.Reference, purchase.Description, purchase.Currency, purchase.Amount, purchase.PaidAmount, purchase.Balance,
        purchase.PurchasedOn, purchase.DueOn, purchase.StatusOn(clock.Today), purchase.CreatedAt);
    private static PaymentResource ToResource(Payment payment) => new(payment.Id, payment.BusinessId, payment.PurchaseId,
        payment.Amount, payment.Currency, payment.PaidOn, payment.Note, payment.CreatedAt);
    private static string Csv(string value)
    {
        // Prevent a user-entered description or reference from becoming a spreadsheet formula.
        if (value.Length > 0 && "=+-@\t\r\n".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
