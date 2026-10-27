using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Creditor.Api.Persistence;

/// <summary>Creates PostgreSQL migrations without needing running services or JWT secrets.</summary>
public sealed class CreditorDesignTimeFactory : IDesignTimeDbContextFactory<CreditorDbContext>
{
    public CreditorDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Creditor")
            ?? "Host=localhost;Port=5432;Database=creditor;Username=creditor";
        var options = new DbContextOptionsBuilder<CreditorDbContext>()
            .UseNpgsql(connection, postgres => postgres.MigrationsAssembly("Creditor.Api")).Options;
        return new CreditorDbContext(options);
    }
}
