using Creditor.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Creditor.Infrastructure.Persistence;

/// <summary>Applies PostgreSQL migrations or creates the isolated local SQLite schema.</summary>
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
}
