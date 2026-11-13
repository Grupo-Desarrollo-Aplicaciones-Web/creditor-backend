using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;

namespace Creditor.IntegrationTests;

public sealed class LoanApiTests
{
    [Fact]
    public async Task LoanScheduleRetainsAgreedAmountsAndIsScopedToTheBusiness()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var resource = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/loans",
            new { name = "DEMO equipment", principal = 900m, currency = "PEN", annualRate = 8.5m,
                firstDueOn = "2030-01-31", installments = new[] { 300m, 305m, 310m } }), HttpStatusCode.Created);

        var loan = resource.GetProperty("loan");
        var id = loan.GetProperty("id").GetGuid();
        Assert.Equal("monthly", loan.GetProperty("frequency").GetString());
        Assert.Equal("2030-01-31", loan.GetProperty("nextDueOn").GetString());
        Assert.Equal(900m, loan.GetProperty("principal").GetDecimal());
        Assert.Equal(8.5m, loan.GetProperty("annualRate").GetDecimal());
        var schedule = resource.GetProperty("installments").EnumerateArray().ToArray();
        Assert.Equal(new[] { "2030-01-31", "2030-02-28", "2030-03-31" },
            schedule.Select(item => item.GetProperty("dueOn").GetString()));
        Assert.Equal(new[] { 300m, 305m, 310m }, schedule.Select(item => item.GetProperty("amount").GetDecimal()));

        using var other = await ApiScenario.RegisterAsync(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"/api/v1/loans/{id}")).StatusCode);
        var otherList = await ApiScenario.ReadAsync(await other.Client.GetAsync("/api/v1/loans"), HttpStatusCode.OK);
        Assert.Empty(otherList.GetProperty("items").EnumerateArray());

        const string email = "loan-reader@example.com";
        await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/users",
            new { name = "Loan reader", email, password = ApiScenario.Password, role = "Viewer" }), HttpStatusCode.Created);
        using var viewer = factory.CreateApiClient();
        var viewerSession = await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = ApiScenario.Password }), HttpStatusCode.OK);
        viewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            viewerSession.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/v1/loans/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/v1/loans", new { })).StatusCode);
    }

    [Theory]
    [InlineData("2100-12-31", 2, 100, "firstDueOn")]
    [InlineData("2030-01-31", 0, 100, "installments")]
    [InlineData("2030-01-31", 61, 100, "installments")]
    [InlineData("2030-01-31", 2, 25, "installments")]
    public async Task InvalidLoanScheduleLeavesNoRows(string firstDueOn, int count, int amount, string field)
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var error = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/loans",
            new { name = "DEMO invalid", principal = 100m, currency = "USD", firstDueOn,
                installments = Enumerable.Repeat(amount, count).ToArray() }), HttpStatusCode.UnprocessableEntity);
        Assert.True(error.GetProperty("errors").TryGetProperty(field, out _));
        var list = await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/loans"), HttpStatusCode.OK);
        Assert.Empty(list.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task ExistingSqliteDatabaseAddsLoanTablesAndPreservesPurchasesAndAccountsAcrossRestarts()
    {
        var path = CreditorApiFactory.CreateDatabasePath();
        try
        {
            const string email = "legacy-loan-owner@example.com";
            Guid purchaseId, accountId;
            using (var original = new CreditorApiFactory(path))
            using (var owner = await ApiScenario.RegisterAsync(original, email))
            {
                var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
                purchaseId = purchase.GetProperty("id").GetGuid();
                var holderId = await TreasuryScenario.PartyAsync(owner.Client, "DEMO holder", "person");
                var account = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/treasury/accounts",
                    new { name = "DEMO existing cash", kind = "cash", currency = "PEN", holderId }), HttpStatusCode.Created);
                accountId = account.GetProperty("id").GetGuid();
            }
            await using (var legacy = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = "DROP TABLE loan_installments; DROP TABLE loans;";
                await downgrade.ExecuteNonQueryAsync();
            }

            Guid loanId;
            using (var upgraded = new CreditorApiFactory(path))
            using (var client = await LoginAsync(upgraded, email))
            {
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/purchases/{purchaseId}")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/treasury/accounts/{accountId}")).StatusCode);
                var loan = await RegisterDemoAsync(client);
                loanId = loan.GetProperty("loan").GetProperty("id").GetGuid();
                await AssertDemoLoanAsync(client, loanId);
            }

            using var restarted = new CreditorApiFactory(path);
            using var renewed = await LoginAsync(restarted, email);
            await AssertDemoLoanAsync(renewed, loanId);
        }
        finally { CreditorApiFactory.DeleteDatabase(path); }
    }

    internal static async Task<HttpClient> LoginAsync(CreditorApiFactory factory, string email)
    {
        var client = factory.CreateApiClient();
        var session = await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = ApiScenario.Password }), HttpStatusCode.OK);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.GetProperty("accessToken").GetString());
        return client;
    }

    internal static async Task<System.Text.Json.JsonElement> RegisterDemoAsync(HttpClient client)
        => await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/loans",
            new { name = "DEMO supplier financing", currency = "PEN", principal = 800m, firstDueOn = "2030-04-30",
                installments = new[] { 400m, 410m } }), HttpStatusCode.Created);

    internal static async Task AssertDemoLoanAsync(HttpClient client, Guid id)
    {
        var list = await ApiScenario.ReadAsync(await client.GetAsync("/api/v1/loans"), HttpStatusCode.OK);
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        var loan = await ApiScenario.ReadAsync(await client.GetAsync($"/api/v1/loans/{id}"), HttpStatusCode.OK);
        Assert.Equal(800m, loan.GetProperty("loan").GetProperty("principal").GetDecimal());
        Assert.Equal(2, loan.GetProperty("installments").GetArrayLength());
        Assert.Equal(410m, loan.GetProperty("installments")[1].GetProperty("amount").GetDecimal());
    }
}
