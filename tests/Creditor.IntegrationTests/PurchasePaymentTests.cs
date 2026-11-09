using System.Net;
using System.Net.Http.Json;

namespace Creditor.IntegrationTests;

public sealed class PurchasePaymentTests
{
    [Fact]
    public async Task SequentialPaymentsInsertTwoHistoryEntries()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        await ApiScenario.AssertSequentialPaymentsAsync(owner.Client);
    }

    [Fact]
    public async Task PaymentUpdatesBalanceAndHistoryWithoutChangingCurrency()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var id = purchase.GetProperty("id").GetGuid();
        var payment = await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 30m), HttpStatusCode.Created);
        Assert.Equal(id, payment.GetProperty("purchaseId").GetGuid());
        Assert.Equal(owner.BusinessId, payment.GetProperty("organizationId").GetGuid());
        Assert.Equal("PEN", payment.GetProperty("currency").GetString());

        var updated = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{id}"), HttpStatusCode.OK);
        Assert.Equal(100m, updated.GetProperty("amount").GetDecimal());
        Assert.Equal(30m, updated.GetProperty("paidAmount").GetDecimal());
        Assert.Equal(70m, updated.GetProperty("balance").GetDecimal());
        var history = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{id}/payments"), HttpStatusCode.OK);
        var record = Assert.Single(history.GetProperty("items").EnumerateArray());
        Assert.Equal(payment.GetProperty("id").GetGuid(), record.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task OverpaymentIsRejectedWithoutChangingTheRecordedBalance()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var id = purchase.GetProperty("id").GetGuid();
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 30m), HttpStatusCode.Created);
        var error = await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 71m), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("validation_failed", error.GetProperty("code").GetString());
        var updated = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{id}"), HttpStatusCode.OK);
        Assert.Equal(70m, updated.GetProperty("balance").GetDecimal());
        var history = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{id}/payments"), HttpStatusCode.OK);
        Assert.Equal(1, history.GetProperty("totalCount").GetInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100.001)]
    public async Task PaymentRequiresAPositiveAmountWithAtMostTwoDecimalPlaces(double amount)
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client, amount: 200m);
        var id = purchase.GetProperty("id").GetGuid();
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, Convert.ToDecimal(amount)), HttpStatusCode.UnprocessableEntity);
        var updated = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{id}"), HttpStatusCode.OK);
        Assert.Equal(200m, updated.GetProperty("balance").GetDecimal());
    }

    [Fact]
    public async Task PaymentCannotChangeCurrencyOrFallOutsideTheValidDateRange()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var id = purchase.GetProperty("id").GetGuid();
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 1m, currency: "USD"), HttpStatusCode.UnprocessableEntity);
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 1m,
            paidOn: DateOnly.Parse(ApiScenario.PurchasedOn).AddDays(-1).ToString("yyyy-MM-dd")), HttpStatusCode.UnprocessableEntity);
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 1m,
            paidOn: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3)).ToString("yyyy-MM-dd")), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task SettledPurchaseHasZeroBalanceAndCannotReceiveAnotherPayment()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client, amount: 100m);
        var id = purchase.GetProperty("id").GetGuid();
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 100m), HttpStatusCode.Created);
        var updated = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{id}"), HttpStatusCode.OK);
        Assert.Equal("settled", updated.GetProperty("status").GetString());
        Assert.Equal(0m, updated.GetProperty("balance").GetDecimal());
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, id, 0.01m), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task PurchaseReferenceIsUniquePerSupplierIgnoringCaseAndWhitespace()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (supplier, _) = await ApiScenario.CreateObligationAsync(owner.Client);
        var error = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/purchases", new
        {
            supplierId = supplier.GetProperty("id").GetGuid(), reference = "  f001-100  ",
            description = "Duplicate purchase", currency = "PEN", amount = 20m,
            purchasedOn = ApiScenario.PurchasedOn, dueOn = ApiScenario.DueOn
        }), HttpStatusCode.Conflict);
        Assert.Equal("duplicate_reference", error.GetProperty("code").GetString());

        var anotherSupplier = await ApiScenario.CreateSupplierAsync(owner.Client, "Another supplier");
        await ApiScenario.CreatePurchaseAsync(owner.Client, anotherSupplier.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task PurchaseValidationRejectsInvalidCurrencyAmountAndDates()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var supplier = await ApiScenario.CreateSupplierAsync(owner.Client);
        var baseline = new Dictionary<string, object?>
        {
            ["supplierId"] = supplier.GetProperty("id").GetGuid(), ["reference"] = "INVALID-001",
            ["description"] = "Validation example", ["currency"] = "PEN", ["amount"] = 100m,
            ["purchasedOn"] = ApiScenario.PurchasedOn, ["dueOn"] = ApiScenario.DueOn
        };
        var invalid = new (string Field, object? Value)[]
        {
            ("currency", "EUR"), ("amount", 0m), ("amount", -10m), ("amount", 10.001m),
            ("purchasedOn", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)).ToString("yyyy-MM-dd")),
            ("dueOn", DateOnly.Parse(ApiScenario.PurchasedOn).AddDays(-1).ToString("yyyy-MM-dd"))
        };
        foreach (var (field, value) in invalid)
        {
            var body = new Dictionary<string, object?>(baseline) { [field] = value };
            await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/purchases", body), HttpStatusCode.BadRequest);
        }
        var page = await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/purchases"), HttpStatusCode.OK);
        Assert.Equal(0, page.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task PurchaseListsApplyFiltersAndPaginationBeforeReturningResults()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var supplier = await ApiScenario.CreateSupplierAsync(owner.Client);
        var id = supplier.GetProperty("id").GetGuid();
        await ApiScenario.CreatePurchaseAsync(owner.Client, id, "PEN-001", currency: "PEN");
        await ApiScenario.CreatePurchaseAsync(owner.Client, id, "USD-001", currency: "USD");
        await ApiScenario.CreatePurchaseAsync(owner.Client, id, "PEN-002", currency: "PEN");

        var page = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases?currency=PEN&supplierId={id}&page=2&pageSize=1"), HttpStatusCode.OK);
        Assert.Equal(2, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, page.GetProperty("page").GetInt32());
        Assert.Equal(1, page.GetProperty("pageSize").GetInt32());
        Assert.Equal("PEN", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("currency").GetString());

        var searched = await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/purchases?query=USD-001"), HttpStatusCode.OK);
        Assert.Equal("USD-001", Assert.Single(searched.GetProperty("items").EnumerateArray()).GetProperty("reference").GetString());
        var incompatibleFilters = await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/purchases?query=USD-001&currency=PEN"), HttpStatusCode.OK);
        Assert.Empty(incompatibleFilters.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task TwoConcurrentPaymentsCannotOverdrawTheSamePurchase()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var id = purchase.GetProperty("id").GetGuid();

        var responses = await Task.WhenAll(ApiScenario.PayAsync(owner.Client, id, 70m), ApiScenario.PayAsync(owner.Client, id, 70m));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var rejected = Assert.Single(responses, response => response.StatusCode != HttpStatusCode.Created);
        Assert.Contains(rejected.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity });
        var updated = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{id}"), HttpStatusCode.OK);
        Assert.Equal(30m, updated.GetProperty("balance").GetDecimal());
        Assert.Equal(70m, updated.GetProperty("paidAmount").GetDecimal());
        var history = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{id}/payments"), HttpStatusCode.OK);
        Assert.Equal(1, history.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task InvalidPagingAndReversedDateFiltersAreRejected()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        foreach (var query in new[]
        {
            "page=0", "pageSize=101", "page=2147483647&pageSize=100", "dueFrom=2026-11-10&dueTo=2026-11-01"
        })
            await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases?{query}"), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ExportRespectsCurrencyFilterAndEscapesSpreadsheetFormulas()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var supplier = await ApiScenario.CreateSupplierAsync(owner.Client);
        var id = supplier.GetProperty("id").GetGuid();
        await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/purchases", new
        {
            supplierId = id, reference = "FORMULA-001", description = "=SUM(1,2)", currency = "PEN",
            amount = 12.50m, purchasedOn = ApiScenario.PurchasedOn, dueOn = ApiScenario.DueOn
        }), HttpStatusCode.Created);
        await ApiScenario.CreatePurchaseAsync(owner.Client, id, "EXCLUDED-USD", currency: "USD");
        var response = await owner.Client.GetAsync("/api/v1/purchases/export?currency=PEN&query=FORMULA-001");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        var csv = await response.Content.ReadAsStringAsync();
        Assert.Contains("FORMULA-001", csv);
        Assert.DoesNotContain("EXCLUDED-USD", csv);
        Assert.Contains("\"'=SUM(1,2)\"", csv);
        Assert.Contains(",12.50,0.00,12.50,", csv);
    }

    [Fact]
    public async Task ObligationsSurviveDisposalAndCreationOfANewApplicationHost()
    {
        var databasePath = CreditorApiFactory.CreateDatabasePath();
        Guid purchaseId;
        var email = $"persistent-{Guid.NewGuid():N}@example.com";
        try
        {
            using (var first = new CreditorApiFactory(databasePath))
            using (var owner = await ApiScenario.RegisterAsync(first, email))
            {
                var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
                purchaseId = purchase.GetProperty("id").GetGuid();
                await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, purchaseId, 30m), HttpStatusCode.Created);
            }

            using var second = new CreditorApiFactory(databasePath);
            using var client = second.CreateApiClient();
            var session = await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new
            {
                email, password = ApiScenario.Password
            }), HttpStatusCode.OK);
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.GetProperty("accessToken").GetString());
            var recovered = await ApiScenario.ReadAsync(await client.GetAsync($"/api/v1/purchases/{purchaseId}"), HttpStatusCode.OK);
            Assert.Equal(70m, recovered.GetProperty("balance").GetDecimal());
        }
        finally
        {
            CreditorApiFactory.DeleteDatabase(databasePath);
        }
    }
}
