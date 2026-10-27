using Creditor.Domain.AccountsPayable;
using Microsoft.EntityFrameworkCore;

namespace Creditor.Infrastructure.Persistence;

public sealed partial class CreditorDbContext
{
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<Payment> Payments => Set<Payment>();
}
