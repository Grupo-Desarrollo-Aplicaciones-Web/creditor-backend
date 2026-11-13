using System.Net;
using System.Net.Http.Json;
using Creditor.Domain.AccountsPayable;
using Creditor.Domain.Attachments;
using Creditor.Domain.Identity;
using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Creditor.IntegrationTests;

public sealed class PostgresMigrationFactAttribute : FactAttribute
{
    public PostgresMigrationFactAttribute() => Skip = MigrationDatabase.SkipReason;
}

public sealed class PostgresMigrationTheoryAttribute : TheoryAttribute
{
    public PostgresMigrationTheoryAttribute() => Skip = MigrationDatabase.SkipReason;
}

[Trait("Category", "PostgresMigrations")]
public sealed class PostgresMigrationTests
{
    private const string Initial = "20261027174437_InitialIdentityAndAccountsPayable";
    private const string WithDocuments = "20261027174945_AddPrivateReceiptsAndVouchers";
    private const string WithBounds = "20261102131516_EnforceReportedFinancialBounds";
    private const string WithTreasury = "20261102135106_AddTreasuryLedger";

    [PostgresMigrationFact]
    public async Task EmptyDatabaseAppliesTheWholeChainAndReapplyingIsANoOp()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        await using var db = database.Context();
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
        await db.Database.MigrateAsync();
        await AssertLatestAsync(db);
        Assert.Empty(await db.Businesses.ToListAsync());
        Assert.Empty(await db.Users.ToListAsync());
        Assert.Empty(await db.CashAccounts.ToListAsync());
        await db.Database.MigrateAsync();
        await AssertLatestAsync(db);
    }

    [PostgresMigrationTheory]
    [InlineData(Initial, false)]
    [InlineData(WithDocuments, true)]
    [InlineData(WithBounds, true)]
    [InlineData(WithTreasury, true)]
    public async Task UpgradesEveryHistoricalVersionWithSeededPurchasesAndPayments(string start, bool hasDocuments)
    {
        await using var database = await MigrationDatabase.CreateAsync();
        await using var db = database.Context();
        await db.GetService<IMigrator>().MigrateAsync(start);
        var pen = await SeedLegacyAsync(db, "PEN", hasDocuments);
        var usd = await SeedLegacyAsync(db, "USD", hasDocuments);
        var originalVersion = pen.Version;
        db.ChangeTracker.Clear();

        await db.Database.MigrateAsync();
        await AssertLatestAsync(db);

        var loaded = await db.Purchases.Include(purchase => purchase.Payments).SingleAsync(purchase => purchase.Id == pen.Id);
        Assert.Equal(originalVersion, loaded.Version);
        Assert.Equal(69.76m, loaded.Balance);
        Assert.Equal("USD", (await db.Purchases.SingleAsync(purchase => purchase.Id == usd.Id)).Currency);
        Assert.Equal(2, await db.Businesses.CountAsync());
        Assert.Equal(2, await db.Suppliers.CountAsync());
        Assert.Equal(2, await db.Payments.CountAsync());
        Assert.Equal(hasDocuments ? 2 : 0, await db.Attachments.CountAsync());
        if (hasDocuments)
        {
            var voucher = await db.Attachments.SingleAsync(document => document.PurchaseId == pen.Id);
            Assert.Equal(pen.Payments.Single().Id, voucher.PaymentId);
            Assert.Equal("demo-voucher.pdf", voucher.FileName);
        }
        Assert.Empty(await db.CashAccounts.ToListAsync());
    }

    [PostgresMigrationTheory]
    [InlineData("""UPDATE purchases SET "Amount" = 10000000""", "ck_purchases_amount")]
    [InlineData("""UPDATE purchases SET "PurchasedOn" = '1999-12-31'""", "ck_purchases_date_bounds")]
    [InlineData("""UPDATE purchases SET "DueOn" = '2101-01-01'""", "ck_purchases_date_bounds")]
    [InlineData("""UPDATE payments SET "Amount" = 10000000""", "ck_payments_amount")]
    public async Task InvalidLegacyRowsAbortWithoutLosingDataAndUpgradeAfterExplicitRepair(string sql, string constraint)
    {
        await using var database = await MigrationDatabase.CreateAsync();
        await using var db = database.Context();
        await db.GetService<IMigrator>().MigrateAsync(WithDocuments);
        var purchase = await SeedLegacyAsync(db, "PEN", hasDocuments: true);
        db.ChangeTracker.Clear();

        await database.ExecuteAsync(sql);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, failure.SqlState);
        Assert.Equal(constraint, failure.ConstraintName);
        Assert.Equal(new[] { Initial, WithDocuments }, await db.Database.GetAppliedMigrationsAsync());
        Assert.Equal(1, await db.Purchases.CountAsync());
        Assert.Equal(1, await db.Payments.CountAsync());
        Assert.Equal(1, await db.Attachments.CountAsync());

        await database.ExecuteAsync("""UPDATE purchases SET "Amount" = 100.01, "PurchasedOn" = '2026-01-01', "DueOn" = '2026-02-01'""");
        await database.ExecuteAsync("""UPDATE payments SET "Amount" = 30.25""");
        await db.Database.MigrateAsync();
        await AssertLatestAsync(db);
        Assert.Equal(purchase.Id, (await db.Purchases.SingleAsync()).Id);
    }

    [PostgresMigrationFact]
    public async Task GeneratedIdempotentScriptRunsTwiceOnAnEmptyDatabase()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        await using var db = database.Context();
        var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        await database.ExecuteAsync(sql);
        await AssertLatestAsync(db);
        var seeded = await SeedLegacyAsync(db, "PEN", hasDocuments: true);
        await database.ExecuteAsync(sql);
        await AssertLatestAsync(db);
        Assert.Equal(seeded.Id, (await db.Purchases.SingleAsync()).Id);
        Assert.Equal(1, await db.Attachments.CountAsync());
    }

    [PostgresMigrationFact]
    public async Task TreasuryDowngradeAndReupgradeKeepEarlierFixture()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        await using var db = database.Context();
        await db.Database.MigrateAsync();
        var seeded = await SeedLegacyAsync(db, "PEN", hasDocuments: true);
        await db.GetService<IMigrator>().MigrateAsync(WithBounds);
        Assert.Equal(new[] { Initial, WithDocuments, WithBounds }, await db.Database.GetAppliedMigrationsAsync());
        await db.Database.MigrateAsync();
        await AssertLatestAsync(db);
        Assert.Equal(seeded.Id, (await db.Purchases.SingleAsync()).Id);
        Assert.Equal(1, await db.Attachments.CountAsync());
    }

    [PostgresMigrationFact]
    public async Task ApiStartupMigratesThenRestartPreservesUsersPaymentsAndLedger()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        const string email = "migration-owner@example.com";
        Guid purchaseId, accountId;
        using (var first = new CreditorApiFactory(postgresConnection: database.ConnectionString))
        using (var owner = await ApiScenario.RegisterAsync(first, email))
        {
            var client = owner.Client;
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
            var (_, purchase) = await ApiScenario.CreateObligationAsync(client, 125.75m);
            purchaseId = purchase.GetProperty("id").GetGuid();
            await ApiScenario.ReadAsync(await ApiScenario.PayAsync(client, purchaseId, 25.5m), HttpStatusCode.Created);
            var party = await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/treasury/parties",
                new { name = "Demo Holder", type = "person" }), HttpStatusCode.Created);
            var holderId = party.GetProperty("id").GetGuid();
            var account = await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/treasury/accounts",
                new { name = "Demo Cash", holderId, currency = "PEN", kind = "cash" }), HttpStatusCode.Created);
            accountId = account.GetProperty("id").GetGuid();
            await ApiScenario.ReadAsync(await client.PostAsJsonAsync($"/api/v1/treasury/accounts/{accountId}/movements",
                new { requestId = Guid.NewGuid(), direction = "in", kind = "opening", amount = 50.25m,
                    bookedOn = ApiScenario.PurchasedOn, reference = "DEMO-OPEN", description = "Demo opening balance",
                    counterpartyId = holderId }), HttpStatusCode.Created);
        }

        using var restarted = new CreditorApiFactory(postgresConnection: database.ConnectionString);
        using var session = restarted.CreateApiClient();
        var login = await ApiScenario.ReadAsync(await session.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = ApiScenario.Password }), HttpStatusCode.OK);
        session.DefaultRequestHeaders.Authorization = new("Bearer", login.GetProperty("accessToken").GetString());
        var obligation = await ApiScenario.ReadAsync(await session.GetAsync($"/api/v1/purchases/{purchaseId}"), HttpStatusCode.OK);
        Assert.Equal(100.25m, obligation.GetProperty("balance").GetDecimal());
        var cash = await ApiScenario.ReadAsync(await session.GetAsync($"/api/v1/treasury/accounts/{accountId}"), HttpStatusCode.OK);
        Assert.Equal(50.25m, cash.GetProperty("balance").GetDecimal());
        await using var db = database.Context();
        await AssertLatestAsync(db);
        Assert.Equal(3, await db.Roles.CountAsync());
        Assert.Equal(1, await db.Users.CountAsync());
        Assert.Equal(1, await db.Payments.CountAsync());
    }


    [PostgresMigrationFact]
    public async Task LoanScheduleSurvivesReapplyingMigrationsAndApiRestart()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        const string email = "demo-loan-owner@example.com";
        Guid id;
        using (var first = new CreditorApiFactory(postgresConnection: database.ConnectionString))
        using (var owner = await ApiScenario.RegisterAsync(first, email))
        {
            var loan = await LoanApiTests.RegisterDemoAsync(owner.Client);
            id = loan.GetProperty("loan").GetProperty("id").GetGuid();
        }
        await using (var db = database.Context())
        {
            var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
            await database.ExecuteAsync(sql);
            await AssertLatestAsync(db);
        }
        using var restarted = new CreditorApiFactory(postgresConnection: database.ConnectionString);
        using var client = await LoanApiTests.LoginAsync(restarted, email);
        await LoanApiTests.AssertDemoLoanAsync(client, id);
    }

    [PostgresMigrationFact]
    public async Task DeploymentScriptUpgradesTheSeededPaperHousePurchase()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        await using var db = database.Context();
        await db.GetService<IMigrator>().MigrateAsync(WithDocuments);
        var paperHouse = await SeedLegacyAsync(db, "PEN", hasDocuments: true, usePaperHouse: true);
        db.ChangeTracker.Clear();
        var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        await database.ExecuteAsync(sql);
        await database.ExecuteAsync(sql);
        await AssertLatestAsync(db);
        var purchase = await db.Purchases.Include(item => item.Payments).SingleAsync();
        Assert.Equal(paperHouse.Id, purchase.Id);
        Assert.Equal("F-DEMO-0042", purchase.Reference);
        Assert.Equal(800m, purchase.Amount);
        Assert.Equal(300m, purchase.PaidAmount);
        Assert.Equal(500m, purchase.Balance);
        Assert.Equal("Paper House · DEMO", (await db.Suppliers.SingleAsync()).Name);
        Assert.Equal(purchase.Payments.Single().Id, (await db.Attachments.SingleAsync()).PaymentId);
    }

    [PostgresMigrationFact]
    public async Task PostMigrationSequentialPaymentsInsertTwoHistoryEntries()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        using var factory = new CreditorApiFactory(postgresConnection: database.ConnectionString);
        using var owner = await ApiScenario.RegisterAsync(factory);
        await ApiScenario.AssertSequentialPaymentsAsync(owner.Client);
    }

    [PostgresMigrationFact]
    public async Task PostMigrationConcurrentPaymentsPreserveTheBalanceAndHistory()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        using var factory = new CreditorApiFactory(postgresConnection: database.ConnectionString);
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var id = purchase.GetProperty("id").GetGuid();

        var results = await Task.WhenAll(ApiScenario.PayAsync(owner.Client, id, 70m), ApiScenario.PayAsync(owner.Client, id, 70m));
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Created);
        var rejected = Assert.Single(results, response => response.StatusCode != HttpStatusCode.Created);
        Assert.Contains(rejected.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity });
        await using var db = database.Context();
        var loaded = await db.Purchases.Include(item => item.Payments).SingleAsync();
        Assert.Equal(30m, loaded.Balance);
        Assert.Single(loaded.Payments);
    }

    [PostgresMigrationFact]
    public async Task MigratedDatabasePersistsTheAndesAndMarinaSeedAndIgnoresAReplayedExpense()
    {
        await using var database = await MigrationDatabase.CreateAsync();
        using var factory = new CreditorApiFactory(postgresConnection: database.ConnectionString);
        using var scenario = await TreasuryScenario.CreateAsync(factory);
        await scenario.PostAsync(1000m, allocations:
            [scenario.Line(scenario.AndesId, 600m, scenario.ProjectId), scenario.Line(scenario.MarinaId, 400m)]);
        var expense = scenario.Request(250m, direction: "out", allocations: [scenario.Line(scenario.AndesId, 250m, scenario.ProjectId)]);
        await ApiScenario.ReadAsync(await scenario.PostAsync(expense), HttpStatusCode.Created);

        await using (var db = database.Context())
            await db.Database.MigrateAsync();

        var replay = await ApiScenario.ReadAsync(await scenario.PostAsync(expense), HttpStatusCode.OK);
        Assert.True(replay.GetProperty("replayed").GetBoolean());
        var account = await scenario.AccountAsync();
        Assert.Equal(750m, account.GetProperty("balance").GetDecimal());
        var funds = await ApiScenario.ReadAsync(await scenario.Client.GetAsync("/api/v1/treasury/funds"), HttpStatusCode.OK);
        var position = funds.GetProperty("accounts").EnumerateArray().Single();
        var owners = position.GetProperty("owners").EnumerateArray()
            .ToDictionary(owner => owner.GetProperty("ownerId").GetGuid(), owner => owner.GetProperty("balance").GetDecimal());
        Assert.Equal(350m, owners[scenario.AndesId]);
        Assert.Equal(400m, owners[scenario.MarinaId]);
        Assert.False(owners.ContainsKey(scenario.HolderId));
        var history = await ApiScenario.ReadAsync(await scenario.Client.GetAsync(scenario.AccountPath + "/movements"), HttpStatusCode.OK);
        Assert.Equal(2, history.GetProperty("totalCount").GetInt32());
    }

    private static async Task AssertLatestAsync(CreditorDbContext db)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(db.Database.GetMigrations(), applied);
        Assert.Contains(WithTreasury, applied);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private static async Task<Purchase> SeedLegacyAsync(CreditorDbContext db, string currency, bool hasDocuments, bool usePaperHouse = false)
    {
        var date = new DateOnly(2026, 1, 1);
        var now = new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
        var business = new Business { Name = $"DEMO migration {currency}", CreatedAt = now };
        var supplier = new Supplier(business.Id, usePaperHouse ? "Paper House · DEMO" : "DEMO supplier", "supplier@example.com", "DEMO-TAX", null, now);
        var purchase = new Purchase(business.Id, supplier.Id, usePaperHouse ? "F-DEMO-0042" : "DEMO-0001", "Demo credit inventory",
            currency, usePaperHouse ? 800m : 100.01m, date, date.AddMonths(1), now, date.AddDays(9));
        var payment = purchase.RecordPayment(usePaperHouse ? 300m : 30.25m, date.AddDays(1), "Demo partial payment", currency, now, date.AddDays(9));
        db.AddRange(business, supplier, purchase);
        if (hasDocuments)
            db.Attachments.Add(new Attachment(business.Id, purchase.Id, payment.Id, "demo-voucher.pdf",
                "application/pdf", 16, $"{Guid.NewGuid():N}.blob", now));
        await db.SaveChangesAsync();
        return purchase;
    }
}

internal sealed class MigrationDatabase : IAsyncDisposable
{
    internal const string ConnectionVariable = "CREDITOR_MIGRATION_POSTGRES";
    internal static string? SkipReason => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable))
        ? $"Set {ConnectionVariable} to run against a local PostgreSQL test instance." : null;
    private readonly string _name = $"creditor_migration_{Guid.NewGuid():N}";
    private readonly string _admin;

    private MigrationDatabase()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(ConnectionVariable));
        if (settings.Host is not ("localhost" or "127.0.0.1" or "::1") || settings.Database != "postgres")
            throw new InvalidOperationException("Migration tests require a loopback server and the postgres maintenance database.");
        settings.Pooling = false;
        _admin = settings.ConnectionString;
        settings.Database = _name;
        ConnectionString = settings.ConnectionString;
    }

    internal string ConnectionString { get; }

    internal static async Task<MigrationDatabase> CreateAsync()
    {
        var database = new MigrationDatabase();
        await ExecuteAsync(database._admin, $"""CREATE DATABASE "{database._name}" """);
        return database;
    }

    internal CreditorDbContext Context() => new(new DbContextOptionsBuilder<CreditorDbContext>()
        .UseNpgsql(ConnectionString, provider => provider.MigrationsAssembly("Creditor.Api")).Options);

    internal Task ExecuteAsync(string sql) => ExecuteAsync(ConnectionString, sql);

    private static async Task ExecuteAsync(string connection, string sql)
    {
        await using var database = new NpgsqlConnection(connection);
        await database.OpenAsync();
        await using var command = new NpgsqlCommand(sql, database);
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync() => await ExecuteAsync(_admin, $"""DROP DATABASE "{_name}" WITH (FORCE)""");
}
