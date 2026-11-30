using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Creditor.Domain.AccountsPayable;
using Creditor.Domain.Identity;
using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MySqlConnector;

namespace Creditor.IntegrationTests;

public sealed class MySqlMigrationFactAttribute : FactAttribute
{
    public MySqlMigrationFactAttribute() => Skip = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(MySqlDatabase.ConnectionVariable))
        ? "Set CREDITOR_MIGRATION_MYSQL to a local admin connection without Database." : null;
}
public sealed class MySqlMigrationTheoryAttribute : TheoryAttribute
{
    public MySqlMigrationTheoryAttribute() => Skip = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(MySqlDatabase.ConnectionVariable))
        ? "Set CREDITOR_MIGRATION_MYSQL to a local admin connection without Database." : null;
}

[Trait("Category", "MySqlMigrations")]
public sealed class MySqlMigrationTests
{
    [MySqlMigrationFact]
    public async Task EmptyDatabaseAppliesAndReappliesMySqlMigrations()
    {
        await using var database = MySqlDatabase.Create();
        await using var db = database.Context();
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
        await db.Database.MigrateAsync();
        await AssertLatestAsync(db);
        Assert.Empty(await db.Businesses.ToListAsync());
        Assert.Empty(await db.Loans.ToListAsync());
        await db.Database.MigrateAsync();
        await AssertLatestAsync(db);
    }

    [MySqlMigrationFact]
    public async Task ApiRestartPreservesIdentityAbonosLoansAndTreasury()
    {
        await using var database = MySqlDatabase.Create();
        const string email = "demo-mysql-owner@example.com";
        Guid purchaseId, loanId, accountId;
        using (var initial = new CreditorApiFactory(mysqlConnection: database.ConnectionString))
        using (var owner = await ApiScenario.RegisterAsync(initial, email))
        {
            await ApiScenario.AssertSequentialPaymentsAsync(owner.Client);
            var list = await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/purchases"), HttpStatusCode.OK);
            purchaseId = list.GetProperty("items")[0].GetProperty("id").GetGuid();
            loanId = (await LoanApiTests.RegisterDemoAsync(owner.Client)).GetProperty("loan").GetProperty("id").GetGuid();
            var holderId = await TreasuryScenario.PartyAsync(owner.Client, "DEMO cash holder", "person");
            var account = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/treasury/accounts",
                new { name = "DEMO cash", holderId, currency = "PEN", kind = "cash" }), HttpStatusCode.Created);
            accountId = account.GetProperty("id").GetGuid();
            await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync($"/api/v1/treasury/accounts/{accountId}/movements",
                new { requestId = Guid.NewGuid(), direction = "in", kind = "opening", amount = 100.01m,
                    bookedOn = ApiScenario.PurchasedOn, reference = "DEMO-OPEN", description = "Synthetic opening",
                    counterpartyId = holderId }), HttpStatusCode.Created);
        }
        await using (var db = database.Context()) { await db.Database.MigrateAsync(); await AssertLatestAsync(db); }
        using var restarted = new CreditorApiFactory(mysqlConnection: database.ConnectionString);
        using var client = await LoanApiTests.LoginAsync(restarted, email);
        await LoanApiTests.AssertDemoLoanAsync(client, loanId);
        var purchase = await ApiScenario.ReadAsync(await client.GetAsync($"/api/v1/purchases/{purchaseId}"), HttpStatusCode.OK);
        Assert.Equal(450m, purchase.GetProperty("balance").GetDecimal());
        var cash = await ApiScenario.ReadAsync(await client.GetAsync($"/api/v1/treasury/accounts/{accountId}"), HttpStatusCode.OK);
        Assert.Equal(100.01m, cash.GetProperty("balance").GetDecimal());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        await using var verified = database.Context();
        Assert.Equal(3, await verified.Roles.CountAsync());
        Assert.Equal(1, await verified.Users.CountAsync());
        Assert.Equal(2, await verified.Payments.CountAsync());
    }

    [MySqlMigrationFact]
    public async Task GeneratedIdempotentScriptCanBeAppliedTwiceWithSeededData()
    {
        await using var database = MySqlDatabase.Create();
        await using var db = database.Context();
        var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        await ExecuteGeneratedScriptAsync(database.ConnectionString, sql);
        await AssertLatestAsync(db);
        var seeded = await SeedAsync(db);
        await ExecuteGeneratedScriptAsync(database.ConnectionString, sql);
        await AssertLatestAsync(db);
        Assert.Equal(seeded.Id, (await db.Purchases.SingleAsync()).Id);
        Assert.Equal(69.76m, (await db.Purchases.Include(item => item.Payments).SingleAsync()).Balance);
    }

    [MySqlMigrationTheory]
    [InlineData("UPDATE purchases SET Amount = 0", "ck_purchases_amount")]
    [InlineData("UPDATE purchases SET Amount = 10000000", "ck_purchases_amount")]
    [InlineData("UPDATE purchases SET Currency = 'EUR'", "ck_purchases_currency")]
    [InlineData("UPDATE purchases SET DueOn = '2101-01-01'", "ck_purchases_date_bounds")]
    [InlineData("UPDATE payments SET Amount = 0", "ck_payments_amount")]
    public async Task InvalidRowsAreRejectedWithoutLosingSyntheticRecords(string sql, string constraint)
    {
        await using var database = MySqlDatabase.Create();
        await using var db = database.Context();
        await db.Database.MigrateAsync();
        var seeded = await SeedAsync(db);
        var failure = await Assert.ThrowsAsync<MySqlException>(() => database.ExecuteAsync(sql));
        Assert.Equal(3819, failure.Number);
        Assert.Contains(constraint, failure.Message);
        db.ChangeTracker.Clear();
        Assert.Equal(69.76m, (await db.Purchases.Include(item => item.Payments).SingleAsync()).Balance);
        Assert.Equal(seeded.Id, (await db.Purchases.SingleAsync()).Id);
    }

    [MySqlMigrationFact]
    public async Task MonetaryEndpointsRetainOneCentAndMaximumAmountExactly()
    {
        await using var database = MySqlDatabase.Create();
        using var factory = new CreditorApiFactory(mysqlConnection: database.ConnectionString);
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (supplier, tiny) = await ApiScenario.CreateObligationAsync(owner.Client, .01m);
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, tiny.GetProperty("id").GetGuid(), .01m), HttpStatusCode.Created);
        var max = await ApiScenario.CreatePurchaseAsync(owner.Client, supplier.GetProperty("id").GetGuid(), reference: "DEMO-MAX", amount: 9999999.99m);
        Assert.Equal(9999999.99m, max.GetProperty("balance").GetDecimal());
        await using var db = database.Context();
        Assert.Equal(.01m, (await db.Payments.SingleAsync()).Amount);
    }

    [MySqlMigrationFact]
    public async Task CompetingAbonosCannotOverpayMigratedPurchase()
    {
        await using var database = MySqlDatabase.Create();
        using var factory = new CreditorApiFactory(mysqlConnection: database.ConnectionString);
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var id = purchase.GetProperty("id").GetGuid();
        var results = await Task.WhenAll(ApiScenario.PayAsync(owner.Client, id, 70m), ApiScenario.PayAsync(owner.Client, id, 70m));
        Assert.Single(results, item => item.StatusCode == HttpStatusCode.Created);
        var rejected = Assert.Single(results, item => item.StatusCode != HttpStatusCode.Created);
        Assert.Contains(rejected.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity });
        await using var db = database.Context();
        var saved = await db.Purchases.Include(item => item.Payments).SingleAsync();
        Assert.Equal(30m, saved.Balance);
        Assert.Single(saved.Payments);
    }

    [MySqlMigrationFact]
    public async Task ReceiptAndMultiplePaymentVouchersCoexistAndRejectDuplicateUpload()
    {
        await using var database = MySqlDatabase.Create();
        using var factory = new CreditorApiFactory(mysqlConnection: database.ConnectionString);
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var id = purchase.GetProperty("id").GetGuid();
        var first = await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 20m), HttpStatusCode.Created);
        var second = await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 10m), HttpStatusCode.Created);
        var path = $"/api/v1/purchases/{id}";
        foreach (var document in new[] { path + "/receipt",
            path + "/payments/" + first.GetProperty("id").GetGuid() + "/voucher",
            path + "/payments/" + second.GetProperty("id").GetGuid() + "/voucher" })
        {
            Assert.Equal(HttpStatusCode.Created, (await UploadAsync(owner.Client, document)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(owner.Client, document)).StatusCode);
            var download = await owner.Client.GetAsync(document);
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync());
        }
        using var outsider = await ApiScenario.RegisterAsync(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.Client.GetAsync(path + "/receipt")).StatusCode);
        await using var db = database.Context();
        Assert.Equal(3, await db.Attachments.CountAsync());
    }

    [MySqlMigrationFact]
    public async Task ConcurrentReceiptUploadsYieldOneDocumentAndOneConflict()
    {
        await using var database = MySqlDatabase.Create();
        using var factory = new CreditorApiFactory(mysqlConnection: database.ConnectionString);
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var path = $"/api/v1/purchases/{purchase.GetProperty("id").GetGuid()}/receipt";
        var results = await Task.WhenAll(UploadAsync(owner.Client, path), UploadAsync(owner.Client, path));
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        await using var db = database.Context();
        Assert.Equal(1, await db.Attachments.CountAsync());
    }

    [MySqlMigrationFact]
    public async Task CompositeForeignKeyRejectsCrossBusinessSupplier()
    {
        await using var database = MySqlDatabase.Create();
        await using var db = database.Context();
        await db.Database.MigrateAsync();
        var purchase = await SeedAsync(db);
        var other = new Business { Name = "DEMO other tenant", CreatedAt = DateTimeOffset.UtcNow };
        db.Businesses.Add(other); await db.SaveChangesAsync();
        db.Purchases.Add(new Purchase(other.Id, purchase.SupplierId, "DEMO-CROSS", "Invalid tenant link", "PEN", 1m,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), DateTimeOffset.UtcNow, new DateOnly(2026, 1, 10)));
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(1452, Assert.IsType<MySqlException>(failure.InnerException).Number);
    }


    [MySqlMigrationFact]
    public async Task UpgradePreservesSeededPurchasesPaymentsAndTreasuryReferences()
    {
        await using var database = MySqlDatabase.Create();
        await using var db = database.Context();
        await db.GetService<IMigrator>().MigrateAsync("20261113220305_InitialMySqlWorkspace");
        var purchase = await SeedAsync(db);
        var actor = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
        var party = new Creditor.Domain.Treasury.Party(purchase.BusinessId, "DEMO existing holder", "person", actor, now);
        var account = new Creditor.Domain.Treasury.CashAccount(purchase.BusinessId, "DEMO migrated account", "PEN",
            party.Id, "cash", null, actor, now);
        account.PostMovement(new("in", "opening", 100.01m, new DateOnly(2026, 1, 1), "CAFÉ",
            "Synthetic opening", party.Id, [], "PEN"), Guid.NewGuid(), new string('A', 64), actor, now, new DateOnly(2026, 1, 10));
        db.AddRange(party, account); await db.SaveChangesAsync();
        var accountId = account.Id;
        db.ChangeTracker.Clear();
        await db.Database.MigrateAsync();
        await AssertLatestAsync(db);
        var restored = await db.Purchases.Include(item => item.Payments).SingleAsync();
        Assert.Equal(purchase.Id, restored.Id);
        Assert.Equal(69.76m, restored.Balance);
        var restoredAccount = await db.CashAccounts.Include(item => item.Movements).SingleAsync();
        Assert.Equal(accountId, restoredAccount.Id);
        Assert.Equal(10001, restoredAccount.BalanceCents);
        Assert.Equal("CAFÉ", Assert.Single(restoredAccount.Movements).NormalizedReference);
    }

    [MySqlMigrationFact]
    public async Task NormalizedReferencesPreserveAccentsButDeduplicateCaseAndWhitespace()
    {
        await using var database = MySqlDatabase.Create();
        using var factory = new CreditorApiFactory(mysqlConnection: database.ConnectionString);
        using var owner = await ApiScenario.RegisterAsync(factory);
        var supplier = await ApiScenario.CreateSupplierAsync(owner.Client);
        var supplierId = supplier.GetProperty("id").GetGuid();
        await ApiScenario.CreatePurchaseAsync(owner.Client, supplierId, "CAFE");
        await ApiScenario.CreatePurchaseAsync(owner.Client, supplierId, "CAFÉ");
        var duplicate = await owner.Client.PostAsJsonAsync("/api/v1/purchases",
            new { supplierId, reference = " café ", description = "Duplicate normalized reference",
                currency = "PEN", amount = 100m, purchasedOn = ApiScenario.PurchasedOn, dueOn = ApiScenario.DueOn });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var treasury = await TreasuryScenario.CreateAsync(factory);
        await ApiScenario.ReadAsync(await treasury.PostAsync(treasury.Request(10m, reference: "CAFE")), HttpStatusCode.Created);
        await ApiScenario.ReadAsync(await treasury.PostAsync(treasury.Request(10m, reference: "CAFÉ")), HttpStatusCode.Created);
        await ApiScenario.ReadAsync(await treasury.PostAsync(treasury.Request(10m, reference: " café ")), HttpStatusCode.Conflict);
        Assert.Equal(20m, (await treasury.AccountAsync()).GetProperty("balance").GetDecimal());
    }

    private static async Task<Purchase> SeedAsync(CreditorDbContext db)
    {
        var now = new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
        var business = new Business { Name = "DEMO MySQL migration", CreatedAt = now };
        var supplier = new Supplier(business.Id, "Paper House · DEMO", "demo@example.com", "DEMO-TAX", null, now);
        var purchase = new Purchase(business.Id, supplier.Id, "F-DEMO-0042", "Synthetic inventory", "PEN", 100.01m,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), now, new DateOnly(2026, 1, 10));
        purchase.RecordPayment(30.25m, new DateOnly(2026, 1, 2), "Synthetic abono", "PEN", now, new DateOnly(2026, 1, 10));
        db.AddRange(business, supplier, purchase);
        await db.SaveChangesAsync();
        return purchase;
    }
    private static async Task AssertLatestAsync(CreditorDbContext db)
    {
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
    private static readonly byte[] Pdf = Encoding.UTF8.GetBytes("%PDF-1.4\nSynthetic receipt\n%%EOF\n");
    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string path)
    {
        using var form = new MultipartFormDataContent();
        using var file = new ByteArrayContent(Pdf);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "demo.pdf");
        return await client.PostAsync(path, form);
    }
    private static async Task ExecuteGeneratedScriptAsync(string connection, string script)
    {
        // DELIMITER is a mysql client directive, not server SQL. Preserve procedure bodies
        // as individual commands while executing the generated migration on one connection.
        await using var database = new MySqlConnection(connection);
        await database.OpenAsync();
        var delimiter = ";";
        var buffer = new StringBuilder();
        foreach (var line in script.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("DELIMITER ", StringComparison.Ordinal))
            { delimiter = trimmed["DELIMITER ".Length..]; continue; }
            buffer.AppendLine(line);
            if (!trimmed.EndsWith(delimiter, StringComparison.Ordinal)) continue;
            var commandText = buffer.ToString().TrimEnd();
            commandText = commandText[..^delimiter.Length];
            await using var command = new MySqlCommand(commandText, database);
            await command.ExecuteNonQueryAsync();
            buffer.Clear();
        }
        Assert.True(string.IsNullOrWhiteSpace(buffer.ToString()), "The generated script contained an incomplete command.");
    }
}
