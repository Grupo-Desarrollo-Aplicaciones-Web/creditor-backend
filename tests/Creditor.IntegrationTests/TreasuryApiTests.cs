using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Creditor.Application.Treasury;
using Creditor.Domain.Treasury;
using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Creditor.IntegrationTests;

public sealed class TreasuryApiTests
{
    [Fact]
    public async Task ThirdPartyFundsAndProjectsRemainSeparateFromTheAccountHolder()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        Assert.Equal(0m, (await s.AccountAsync()).GetProperty("balance").GetDecimal());
        var receipt = await s.PostAsync(1000m, allocations: [s.Line(s.AndesId, 600m, s.ProjectId), s.Line(s.MarinaId, 400m)]);
        await s.PostAsync(250m, "out", [s.Line(s.AndesId, 250m, s.ProjectId)]);
        var account = await s.AccountAsync();
        Assert.Equal(s.HolderId, account.GetProperty("holderId").GetGuid());
        Assert.Equal(750m, account.GetProperty("balance").GetDecimal());
        Assert.Equal(0m, account.GetProperty("unassignedBalance").GetDecimal());
        var funds = await ApiScenario.ReadAsync(await s.Client.GetAsync("/api/v1/treasury/funds"), HttpStatusCode.OK);
        var position = Assert.Single(funds.GetProperty("accounts").EnumerateArray());
        var owners = position.GetProperty("owners").EnumerateArray().ToList();
        Assert.Equal(350m, owners.Single(owner => owner.GetProperty("ownerId").GetGuid() == s.AndesId).GetProperty("balance").GetDecimal());
        Assert.Equal(400m, owners.Single(owner => owner.GetProperty("ownerId").GetGuid() == s.MarinaId).GetProperty("balance").GetDecimal());
        Assert.DoesNotContain(owners, owner => owner.GetProperty("ownerId").GetGuid() == s.HolderId);
        Assert.Equal(s.Owner.User.GetProperty("id").GetGuid(), receipt.GetProperty("movement").GetProperty("createdBy").GetGuid());
        var summary = await ApiScenario.ReadAsync(await s.Client.GetAsync($"/api/v1/treasury/projects/{s.ProjectId}/summary"), HttpStatusCode.OK);
        Assert.Equal(5000m, summary.GetProperty("project").GetProperty("budgetAmount").GetDecimal());
        var currencies = summary.GetProperty("currencies");
        Assert.Equal("PEN", currencies[0].GetProperty("currency").GetString());
        Assert.Equal(0m, currencies[0].GetProperty("inflows").GetDecimal());
        Assert.Equal("USD", currencies[1].GetProperty("currency").GetString());
        Assert.Equal(600m, currencies[1].GetProperty("inflows").GetDecimal());
        Assert.Equal(250m, currencies[1].GetProperty("outflows").GetDecimal());
        Assert.Equal(350m, currencies[1].GetProperty("net").GetDecimal());
    }

    [Fact]
    public async Task AppendingAllocationsChangesOwnershipWithoutCreatingCashAndReplaysSafely()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        var receipt = await s.PostAsync(100m);
        var id = receipt.GetProperty("movement").GetProperty("id").GetGuid();
        var command = new AppendAllocationsRequest(Guid.NewGuid(), [s.Line(s.AndesId, 60m, s.ProjectId)]);
        await ApiScenario.ReadAsync(await s.AllocateAsync(id, command), HttpStatusCode.OK);
        var rejected = new AppendAllocationsRequest(Guid.NewGuid(), [s.Line(s.MarinaId, 41m)]);
        await ApiScenario.ReadAsync(await s.AllocateAsync(id, rejected), HttpStatusCode.UnprocessableEntity);
        await ApiScenario.ReadAsync(await s.AllocateAsync(id, new(Guid.NewGuid(), [s.Line(s.MarinaId, 40m)])), HttpStatusCode.OK);
        var replay = await ApiScenario.ReadAsync(await s.AllocateAsync(id, command), HttpStatusCode.OK);
        Assert.True(replay.GetProperty("replayed").GetBoolean());
        Assert.Equal(2, replay.GetProperty("movement").GetProperty("allocations").GetArrayLength());
        Assert.Equal(0m, replay.GetProperty("movement").GetProperty("unassignedAmount").GetDecimal());
        Assert.Equal(100m, (await s.AccountAsync()).GetProperty("balance").GetDecimal());
        Assert.Equal(1, (await ApiScenario.ReadAsync(await s.Client.GetAsync(s.AccountPath + "/movements"), HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task MovementRetriesAndReferenceDuplicatesCannotDoublePostCash()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        var request = s.Request(100m, allocations: [s.Line(s.AndesId, 100m)], reference: "FUND-001");
        var first = await ApiScenario.ReadAsync(await s.PostAsync(request), HttpStatusCode.Created);
        var again = await ApiScenario.ReadAsync(await s.PostAsync(request), HttpStatusCode.OK);
        Assert.True(again.GetProperty("replayed").GetBoolean());
        Assert.Equal(first.GetProperty("movement").GetProperty("id").GetGuid(), again.GetProperty("movement").GetProperty("id").GetGuid());
        var conflict = await ApiScenario.ReadAsync(await s.PostAsync(request with { Amount = 101m }), HttpStatusCode.Conflict);
        Assert.Equal("idempotency_conflict", conflict.GetProperty("code").GetString());
        var duplicate = await ApiScenario.ReadAsync(await s.PostAsync(request with { RequestId = Guid.NewGuid(), Reference = " fund-001 " }), HttpStatusCode.Conflict);
        Assert.Equal("duplicate_movement_reference", duplicate.GetProperty("code").GetString());
        var other = await ApiScenario.ReadAsync(await s.Client.PostAsJsonAsync("/api/v1/treasury/accounts",
            new CreateCashAccountRequest("Other USD account", "USD", s.HolderId, "cash")), HttpStatusCode.Created);
        await ApiScenario.ReadAsync(await s.Client.PostAsJsonAsync($"/api/v1/treasury/accounts/{other.GetProperty("id").GetGuid()}/movements", request), HttpStatusCode.Conflict);
        Assert.Equal(100m, (await s.AccountAsync()).GetProperty("balance").GetDecimal());
    }

    [Fact]
    public async Task OverspendingAnotherOwnersMoneyOrSpentUnassignedCashRollsBackEverything()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        await s.PostAsync(100m, allocations: [s.Line(s.AndesId, 100m)]);
        var baseline = await s.AccountAsync();
        s.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-419");
        var error = await ApiScenario.ReadAsync(await s.PostAsync(s.Request(1m, "out", [s.Line(s.HolderId, 1m)])), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("dueño", error.GetProperty("errors").GetProperty("allocations")[0].GetString());
        await ApiScenario.ReadAsync(await s.PostAsync(s.Request(101m, "out", [s.Line(s.AndesId, 101m)])), HttpStatusCode.UnprocessableEntity);
        await ApiScenario.ReadAsync(await s.PostAsync(s.Request(1m, "out")), HttpStatusCode.UnprocessableEntity);
        var after = await s.AccountAsync();
        Assert.Equal(baseline.GetProperty("version").GetGuid(), after.GetProperty("version").GetGuid());
        Assert.Equal(100m, after.GetProperty("balance").GetDecimal());
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<CreditorDbContext>();
        Assert.Equal(1, await db.CashMovements.CountAsync()); Assert.Equal(1, await db.FundAllocations.CountAsync());
        Assert.Equal(1, await db.CashOperations.CountAsync());
    }

    [Fact]
    public async Task ForeignPartiesProjectsAccountsAndMovementsAreInaccessible()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        using var other = await TreasuryScenario.CreateAsync(factory);
        var movement = await s.PostAsync(100m);
        var movementId = movement.GetProperty("movement").GetProperty("id").GetGuid();
        foreach (var path in new[] { s.AccountPath, s.AccountPath + "/movements", $"/api/v1/treasury/parties/{s.HolderId}",
            $"/api/v1/treasury/projects/{s.ProjectId}", $"/api/v1/treasury/projects/{s.ProjectId}/summary" })
            await ApiScenario.ReadAsync(await other.Client.GetAsync(path), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await s.Client.PostAsJsonAsync("/api/v1/treasury/accounts",
            new CreateCashAccountRequest("Forbidden holder", "USD", other.HolderId, "bank")), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await s.PostAsync(s.Request(1m, allocations: [s.Line(other.AndesId, 1m)])), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await s.PostAsync(s.Request(1m, allocations: [s.Line(s.AndesId, 1m, other.ProjectId)])), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await s.PostAsync(s.Request(1m) with { CounterpartyId = other.HolderId }), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await other.Client.PostAsJsonAsync(s.AccountPath + $"/movements/{movementId}/allocations",
            new AppendAllocationsRequest(Guid.NewGuid(), [other.Line(other.AndesId, 1m)])), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await other.Client.GetAsync(other.AccountPath + $"/movements/{movementId}"), HttpStatusCode.NotFound);
        var funds = await ApiScenario.ReadAsync(await other.Client.GetAsync("/api/v1/treasury/funds"), HttpStatusCode.OK);
        Assert.All(funds.GetProperty("accounts").EnumerateArray(), account => Assert.Equal(0m, account.GetProperty("cashBalance").GetDecimal()));
        Assert.Equal(100m, (await s.AccountAsync()).GetProperty("balance").GetDecimal());
    }

    [Fact]
    public async Task ViewerCanReadTreasuryButCannotRecordOrAllocate()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        var email = $"viewer-{Guid.NewGuid():N}@example.com";
        await ApiScenario.ReadAsync(await s.Client.PostAsJsonAsync("/api/v1/users", new { name = "Treasury viewer", email,
            password = ApiScenario.Password, role = "Viewer" }), HttpStatusCode.Created);
        using var viewer = factory.CreateApiClient();
        var login = await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync("/api/v1/auth/login", new { email, password = ApiScenario.Password }), HttpStatusCode.OK);
        viewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetProperty("accessToken").GetString());
        foreach (var path in new[] { s.AccountPath, "/api/v1/treasury/funds", "/api/v1/treasury/parties", "/api/v1/treasury/projects" })
            await ApiScenario.ReadAsync(await viewer.GetAsync(path), HttpStatusCode.OK);
        await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync(s.AccountPath + "/movements", s.Request(100m)), HttpStatusCode.Forbidden);
        await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync("/api/v1/treasury/parties", new CreatePartyRequest("Blocked party", "person")), HttpStatusCode.Forbidden);
        await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync(s.AccountPath + $"/movements/{Guid.NewGuid()}/allocations",
            new AppendAllocationsRequest(Guid.NewGuid(), [s.Line(s.AndesId, 1m)])), HttpStatusCode.Forbidden);
        using var anonymous = factory.CreateApiClient();
        await ApiScenario.ReadAsync(await anonymous.GetAsync("/api/v1/treasury/funds"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TreasuryAndCommandIdentitySurviveHostRestart()
    {
        var database = CreditorApiFactory.CreateDatabasePath();
        try
        {
            Guid accountId; Guid requestId; string token; PostMovementRequest request;
            using (var factory = new CreditorApiFactory(database))
            using (var s = await TreasuryScenario.CreateAsync(factory))
            {
                request = s.Request(100m, allocations: [s.Line(s.AndesId, 100m)]);
                requestId = request.RequestId; accountId = s.AccountId; token = s.Owner.Session.GetProperty("accessToken").GetString()!;
                await ApiScenario.ReadAsync(await s.PostAsync(request), HttpStatusCode.Created);
                await s.PostAsync(30m, "out", [s.Line(s.AndesId, 30m)]);
            }
            using (var factory = new CreditorApiFactory(database))
            using (var client = factory.CreateApiClient())
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                var replay = await ApiScenario.ReadAsync(await client.PostAsJsonAsync($"/api/v1/treasury/accounts/{accountId}/movements", request), HttpStatusCode.OK);
                Assert.True(replay.GetProperty("replayed").GetBoolean());
                var account = await ApiScenario.ReadAsync(await client.GetAsync($"/api/v1/treasury/accounts/{accountId}"), HttpStatusCode.OK);
                Assert.Equal(70m, account.GetProperty("balance").GetDecimal());
                using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<CreditorDbContext>();
                Assert.Equal(1, await db.CashOperations.CountAsync(operation => operation.RequestId == requestId));
            }
        }
        finally { CreditorApiFactory.DeleteDatabase(database); }
    }

    [Fact]
    public async Task CompetingSpendingCannotOverdrawTheAccountOrOwnersFunds()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        await s.PostAsync(100m, allocations: [s.Line(s.AndesId, 100m)]);
        var responses = await Task.WhenAll(s.PostAsync(s.Request(80m, "out", [s.Line(s.AndesId, 80m)])),
            s.PostAsync(s.Request(80m, "out", [s.Line(s.AndesId, 80m)])));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, response => Assert.Contains(response.StatusCode,
            new[] { HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity }));
        Assert.Equal(20m, (await s.AccountAsync()).GetProperty("balance").GetDecimal());
        var history = await ApiScenario.ReadAsync(await s.Client.GetAsync(s.AccountPath + "/movements"), HttpStatusCode.OK);
        Assert.Equal(2, history.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task CompetingAllocationsCannotClassifyTheSameRemainderTwice()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        var receipt = await s.PostAsync(100m); var id = receipt.GetProperty("movement").GetProperty("id").GetGuid();
        var responses = await Task.WhenAll(s.AllocateAsync(id, new(Guid.NewGuid(), [s.Line(s.AndesId, 80m)])),
            s.AllocateAsync(id, new(Guid.NewGuid(), [s.Line(s.MarinaId, 80m)])));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, response => Assert.Contains(response.StatusCode,
            new[] { HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity }));
        var account = await s.AccountAsync(); Assert.Equal(100m, account.GetProperty("balance").GetDecimal());
        Assert.Equal(20m, account.GetProperty("unassignedBalance").GetDecimal());
    }

    [Fact]
    public async Task InvalidDatesCurrencyMoneyAndNullAllocationsDoNotPostCash()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        var baseline = s.Request(100m);
        foreach (var request in new[] { baseline with { Amount = 0m }, baseline with { Amount = 1.001m },
            baseline with { Amount = 10_000_000m }, baseline with { Currency = "PEN" },
            baseline with { BookedOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)) },
            baseline with { Direction = "out", Kind = "income" }, baseline with { RequestId = Guid.Empty } })
            await ApiScenario.ReadAsync(await s.PostAsync(request), HttpStatusCode.UnprocessableEntity);
        var json = System.Text.Json.JsonSerializer.Serialize(baseline, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        json = json.Replace("\"allocations\":null", "\"allocations\":[null]", StringComparison.Ordinal);
        var malformed = await s.Client.PostAsync(s.AccountPath + "/movements", new StringContent(json, Encoding.UTF8, "application/json"));
        Assert.Contains(malformed.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });
        Assert.Equal(0m, (await s.AccountAsync()).GetProperty("balance").GetDecimal());
        await ApiScenario.ReadAsync(await s.PostAsync(baseline), HttpStatusCode.Created); // Rejected requests did not reserve this key.
    }

    [Fact]
    public async Task MovementFiltersAndPaginationUseTheAuthenticatedAccount()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        await s.PostAsync(100m, allocations: [s.Line(s.AndesId, 100m, s.ProjectId)]);
        await s.PostAsync(20m, "out", [s.Line(s.AndesId, 20m, s.ProjectId)]);
        await s.PostAsync(10m, allocations: [s.Line(s.MarinaId, 10m)]);
        var filtered = await ApiScenario.ReadAsync(await s.Client.GetAsync(s.AccountPath + $"/movements?ownerId={s.AndesId}&projectId={s.ProjectId}&pageSize=1&page=2"), HttpStatusCode.OK);
        Assert.Equal(2, filtered.GetProperty("totalCount").GetInt32()); Assert.Single(filtered.GetProperty("items").EnumerateArray());
        var outgoing = await ApiScenario.ReadAsync(await s.Client.GetAsync(s.AccountPath + "/movements?direction=out"), HttpStatusCode.OK);
        Assert.Equal(1, outgoing.GetProperty("totalCount").GetInt32());
        await s.PostAsync(20m, allocations: [s.Line(s.AndesId, 10m, s.ProjectId), s.Line(s.MarinaId, 10m)]);
        var unrelatedLines = await ApiScenario.ReadAsync(await s.Client.GetAsync(s.AccountPath + $"/movements?ownerId={s.MarinaId}&projectId={s.ProjectId}"), HttpStatusCode.OK);
        Assert.Equal(0, unrelatedLines.GetProperty("totalCount").GetInt32());
        await ApiScenario.ReadAsync(await s.Client.GetAsync(s.AccountPath + "/movements?page=0"), HttpStatusCode.BadRequest);
        await ApiScenario.ReadAsync(await s.Client.GetAsync(s.AccountPath + "/movements?from=2026-11-02&to=2026-01-01"), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task RelationalForeignKeysRejectCrossBusinessOwnershipEvenWithoutTheApplicationService()
    {
        using var factory = new CreditorApiFactory(); using var s = await TreasuryScenario.CreateAsync(factory);
        using var other = await TreasuryScenario.CreateAsync(factory);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<CreditorDbContext>();
        db.CashAccounts.Add(new CashAccount(s.Owner.BusinessId, "Invalid cross-business account", "PEN", other.HolderId,
            "cash", "", s.Owner.User.GetProperty("id").GetGuid(), DateTimeOffset.UtcNow));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task SwaggerDescribesTreasuryRequestsSchemasAndReplayResponses()
    {
        using var factory = new CreditorApiFactory(); using var client = factory.CreateApiClient();
        var document = await ApiScenario.ReadAsync(await client.GetAsync("/swagger/v1/swagger.json"), HttpStatusCode.OK);
        var operation = document.GetProperty("paths").GetProperty("/api/v1/treasury/accounts/{accountId}/movements").GetProperty("post");
        foreach (var code in new[] { "200", "201", "400", "401", "403", "404", "409", "422" })
            Assert.True(operation.GetProperty("responses").TryGetProperty(code, out _));
        var schema = document.GetProperty("components").GetProperty("schemas").GetProperty("PostMovementRequest");
        Assert.Contains(schema.GetProperty("required").EnumerateArray(), item => item.GetString() == "requestId");
        Assert.Equal(9_999_999.99m, schema.GetProperty("properties").GetProperty("amount").GetProperty("maximum").GetDecimal());
    }
}
