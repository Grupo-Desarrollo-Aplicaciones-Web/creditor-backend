using Creditor.Domain.Loans;
using Microsoft.EntityFrameworkCore;

namespace Creditor.Infrastructure.Persistence;

public sealed partial class CreditorDbContext
{
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<LoanInstallment> LoanInstallments => Set<LoanInstallment>();
}
