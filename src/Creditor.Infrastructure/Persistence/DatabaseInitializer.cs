using Creditor.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Creditor.Infrastructure.Persistence;

/// <summary>Applies provider-specific relational migrations or the isolated SQLite schema.</summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CreditorDbContext>();
        if (db.Database.IsSqlite())
        {
            await db.Database.EnsureCreatedAsync(cancellationToken);
            try { _ = await db.CashAccounts.AsNoTracking().AnyAsync(cancellationToken); }
            catch (Microsoft.Data.Sqlite.SqliteException exception) when (exception.SqliteErrorCode == 1)
            {
                throw new InvalidOperationException("The SQLite schema is older than this backend. Existing data was preserved. Use scripts/Start-IsolatedTreasury.ps1 or a separate fresh development database; use PostgreSQL migrations for upgrades.", exception);
            }
            await EnsureSqliteLoanSchemaAsync(db, cancellationToken);
        }
        else
            await db.Database.MigrateAsync(cancellationToken);
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var name in Roles.All)
        {
            if (await roles.RoleExistsAsync(name)) continue;
            var result = await roles.CreateAsync(new IdentityRole<Guid>(name));
            if (!result.Succeeded) throw new InvalidOperationException("Unable to initialize application roles.");
        }
    }

    private static async Task EnsureSqliteLoanSchemaAsync(CreditorDbContext db, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var tables = await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*) AS "Value" FROM sqlite_schema
            WHERE type = 'table' AND name IN ('loans', 'loan_installments')
            """).SingleAsync(ct);
        if (tables == 1)
            throw new InvalidOperationException("The local loan schema is incomplete. Existing data was preserved.");
        if (tables == 0)
        {
            var schema = new MigrationBuilder(db.Database.ProviderName);
            LoanSchema.AddTo(schema);
            var generator = db.GetService<IMigrationsSqlGenerator>();
            foreach (var command in generator.Generate(schema.Operations))
                await db.Database.ExecuteSqlRawAsync(command.CommandText, ct);
        }
        await transaction.CommitAsync(ct);
    }
}
