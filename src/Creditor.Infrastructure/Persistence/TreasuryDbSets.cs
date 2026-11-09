using Creditor.Domain.Treasury;
using Microsoft.EntityFrameworkCore;

namespace Creditor.Infrastructure.Persistence;

public sealed partial class CreditorDbContext
{
    public DbSet<Party> TreasuryParties => Set<Party>();
    public DbSet<Project> TreasuryProjects => Set<Project>();
    public DbSet<CashAccount> CashAccounts => Set<CashAccount>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<FundAllocation> FundAllocations => Set<FundAllocation>();
    public DbSet<CashOperation> CashOperations => Set<CashOperation>();
}
