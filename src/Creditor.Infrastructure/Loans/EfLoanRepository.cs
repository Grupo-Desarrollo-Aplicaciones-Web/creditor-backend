using Creditor.Application.Loans;
using Creditor.Domain.Loans;
using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Creditor.Infrastructure.Loans;

public sealed class EfLoanRepository(CreditorDbContext db) : ILoanRepository
{
    public async Task<(IReadOnlyList<Loan> Items, int Total)> ListAsync(Guid businessId, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Loans.AsNoTracking().Where(loan => loan.BusinessId == businessId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(loan => loan.CreatedAt).ThenBy(loan => loan.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).Include(loan => loan.Installments).ToListAsync(ct);
        return (items, total);
    }

    public Task<Loan?> FindAsync(Guid businessId, Guid id, CancellationToken ct)
        => db.Loans.AsNoTracking().Include(loan => loan.Installments)
            .SingleOrDefaultAsync(loan => loan.Id == id && loan.BusinessId == businessId, ct);

    public async Task AddAsync(Loan loan, CancellationToken ct)
    {
        db.Loans.Add(loan);
        await db.SaveChangesAsync(ct);
    }
}
