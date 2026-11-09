using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Creditor.IntegrationTests;

internal static class ApiScenario
{
    internal const string Password = "Creditor!2026Testing";
    internal static string PurchasedOn => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)).ToString("yyyy-MM-dd");
    internal static string PaidOn => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)).ToString("yyyy-MM-dd");
    internal static string DueOn => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(20)).ToString("yyyy-MM-dd");

    internal static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"Expected {(int)expected}, got {(int)response.StatusCode}. Body: {content}");
        using var document = JsonDocument.Parse(content);
        return document.RootElement.Clone();
    }

    internal static async Task<TestAccount> RegisterAsync(CreditorApiFactory factory, string? email = null)
    {
        var client = factory.CreateApiClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            businessName = "Integration Test Business",
            name = "Test Owner",
            email = email ?? $"owner-{Guid.NewGuid():N}@example.com",
            password = Password
        });
        var session = await ReadAsync(response, HttpStatusCode.Created);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("accessToken").GetString());
        return new TestAccount(client, session);
    }

    internal static async Task<JsonElement> CreateSupplierAsync(HttpClient client, string name = "Supplier North") =>
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/suppliers", new
        {
            name,
            email = "supplier@example.com",
            taxId = "DEMO-ONLY-001",
            phone = ""
        }), HttpStatusCode.Created);

    internal static async Task<JsonElement> CreatePurchaseAsync(HttpClient client, Guid supplierId,
        string reference = "F001-100", decimal amount = 100m, string currency = "PEN", string? dueOn = null) =>
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/purchases", new
        {
            supplierId,
            reference,
            description = "Inventory purchased on credit",
            currency,
            amount,
            purchasedOn = PurchasedOn,
            dueOn = dueOn ?? DueOn
        }), HttpStatusCode.Created);

    internal static async Task<(JsonElement Supplier, JsonElement Purchase)> CreateObligationAsync(HttpClient client,
        decimal amount = 100m, string currency = "PEN")
    {
        var supplier = await CreateSupplierAsync(client);
        var purchase = await CreatePurchaseAsync(client, supplier.GetProperty("id").GetGuid(), amount: amount, currency: currency);
        return (supplier, purchase);
    }

    internal static async Task AssertSequentialPaymentsAsync(HttpClient client)
    {
        var (_, purchase) = await CreateObligationAsync(client, amount: 800m);
        var purchaseId = purchase.GetProperty("id").GetGuid();
        var path = $"/api/v1/purchases/{purchaseId}";
        var first = await ReadAsync(await PayAsync(client, purchaseId, 300m), HttpStatusCode.Created);
        var second = await ReadAsync(await PayAsync(client, purchaseId, 50m), HttpStatusCode.Created);
        var updated = await ReadAsync(await client.GetAsync(path), HttpStatusCode.OK);
        Assert.Equal(450m, updated.GetProperty("balance").GetDecimal());
        Assert.Equal(350m, updated.GetProperty("paidAmount").GetDecimal());
        var history = await ReadAsync(await client.GetAsync(path + "/payments"), HttpStatusCode.OK);
        var amounts = history.GetProperty("items").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetGuid(), item => item.GetProperty("amount").GetDecimal());
        Assert.Equal(2, amounts.Count);
        Assert.Equal(300m, amounts[first.GetProperty("id").GetGuid()]);
        Assert.Equal(50m, amounts[second.GetProperty("id").GetGuid()]);
    }

    internal static Task<HttpResponseMessage> PayAsync(HttpClient client, Guid purchaseId, decimal amount,
        string? currency = null, string? paidOn = null) => client.PostAsJsonAsync($"/api/v1/purchases/{purchaseId}/payments", new
        {
            amount,
            currency,
            paidOn = paidOn ?? PaidOn,
            note = "Integration test transfer"
        });
}

internal sealed class TestAccount(HttpClient client, JsonElement session) : IDisposable
{
    internal HttpClient Client { get; } = client;
    internal JsonElement Session { get; } = session;
    internal JsonElement User => Session.GetProperty("user");
    internal Guid BusinessId => User.GetProperty("businessId").GetGuid();
    public void Dispose() => Client.Dispose();
}
