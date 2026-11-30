using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Creditor.Api.Persistence;

/// <summary>Scaffolds provider-specific migrations without running the API.</summary>
public sealed class CreditorDesignTimeFactory : IDesignTimeDbContextFactory<CreditorDbContext>
{
    public CreditorDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("Database__Provider") ?? "MySql";
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Creditor");
        var options = new DbContextOptionsBuilder<CreditorDbContext>();
        if (provider == "Postgres")
            options.UseNpgsql(connection ?? "Host=localhost;Database=creditor;Username=creditor",
                postgres => postgres.MigrationsAssembly("Creditor.Api"));
        else if (provider == "MySql")
            options.UseMySql(connection ?? "Server=localhost;Database=creditor;User ID=creditor",
                new MySqlServerVersion(new Version(8, 4, 0)),
                mysql => mysql.MigrationsAssembly("Creditor.Migrations.MySql"));
        else throw new InvalidOperationException("Migration scaffolding supports MySql or Postgres.");
        return new CreditorDbContext(options.Options);
    }
}
