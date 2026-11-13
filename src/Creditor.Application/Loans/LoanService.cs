using Creditor.Application.AccountsPayable;
using Creditor.Application.Common;
using Creditor.Domain.Common;
using Creditor.Domain.Loans;

namespace Creditor.Application.Loans;

public sealed record RegisterLoanRequest(string Name, string Currency, decimal Principal, DateOnly FirstDueOn,
    IReadOnlyList<decimal> Installments, decimal? AnnualRate = null);

public sealed record LoanSummary(Guid Id, string Name, string Currency, decimal Principal, decimal? AnnualRate,
    string Frequency, int InstallmentCount, DateOnly? NextDueOn);

public sealed record LoanInstallmentResource(int Number, DateOnly DueOn, decimal Amount);

public sealed record LoanDetail(LoanSummary Loan, IReadOnlyList<LoanInstallmentResource> Installments);

public interface ILoanRepository
{
    Task<(IReadOnlyList<Loan> Items, int Total)> ListAsync(Guid businessId, int page, int pageSize, CancellationToken ct);
    Task<Loan?> FindAsync(Guid businessId, Guid id, CancellationToken ct);
    Task AddAsync(Loan loan, CancellationToken ct);
}

public sealed class LoanService(ILoanRepository repository, ICurrentUser user, IClock clock)
{
    public async Task<PageResource<LoanSummary>> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new ApiException("validation_failed", 400,
                new Dictionary<string, string[]> { ["page"] = ["Page must be positive and pageSize must be between 1 and 100."] });
        var (items, total) = await repository.ListAsync(user.BusinessId, page, pageSize, ct);
        var today = clock.Today;
        return new(items.Select(loan => Summary(loan, today)).ToList(), page, pageSize, total);
    }

    public async Task<LoanDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var loan = await repository.FindAsync(user.BusinessId, id, ct)
            ?? throw new ApiException("resource_not_found", 404);
        return Detail(loan, clock.Today);
    }

    public async Task<LoanDetail> RegisterAsync(RegisterLoanRequest request, CancellationToken ct)
    {
        Loan loan;
        try
        {
            loan = new Loan(user.BusinessId, request.Name, request.Currency, request.Principal,
                request.AnnualRate, request.FirstDueOn, request.Installments, clock.UtcNow);
        }
        catch (DomainValidationException exception)
        {
            throw new ApiException("validation_failed", 422,
                exception.Errors.ToDictionary(entry => entry.Key, entry => entry.Value));
        }
        await repository.AddAsync(loan, ct);
        return Detail(loan, clock.Today);
    }

    private static LoanSummary Summary(Loan loan, DateOnly today) => new(
        loan.Id, loan.Name, loan.Currency, loan.PrincipalCents / 100m, loan.AnnualRateBasisPoints / 100m,
        "monthly", loan.Installments.Count, loan.Installments.Where(item => item.DueOn >= today)
            .Select(item => (DateOnly?)item.DueOn).Min());

    private static LoanDetail Detail(Loan loan, DateOnly today) => new(Summary(loan, today),
        loan.Installments.OrderBy(item => item.Number)
            .Select(item => new LoanInstallmentResource(item.Number, item.DueOn, item.AmountCents / 100m)).ToList());
}
