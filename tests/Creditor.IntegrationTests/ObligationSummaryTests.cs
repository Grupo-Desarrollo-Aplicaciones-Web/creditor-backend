using System.Net;
using System.Net.Http.Json;

namespace Creditor.IntegrationTests;

public sealed class ObligationSummaryTests
{
    [Fact]
    public async Task SummarySeparatesCurrenciesSpansAllPagesAndExcludesOtherBusinesses()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        using var outsider = await ApiScenario.RegisterAsync(factory);
        var supplier = await ApiScenario.CreateSupplierAsync(owner.Client);
        var supplierId = supplier.GetProperty("id").GetGuid();
        var overdue = await ApiScenario.CreatePurchaseAsync(owner.Client, supplierId, "PEN-01", 100m,
            dueOn: ApiScenario.PurchasedOn);
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, overdue.GetProperty("id").GetGuid(), 30m), HttpStatusCode.Created);
        await ApiScenario.CreatePurchaseAsync(owner.Client, supplierId, "PEN-02", 50m,
            dueOn: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)).ToString("yyyy-MM-dd"));
        var settled = await ApiScenario.CreatePurchaseAsync(owner.Client, supplierId, "USD-01", 20m, "USD");
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, settled.GetProperty("id").GetGuid(), 20m), HttpStatusCode.Created);
        await ApiScenario.CreatePurchaseAsync(owner.Client, supplierId, "USD-02", 40m, "USD");
        await ApiScenario.CreateObligationAsync(outsider.Client, 999m);

        var summary = await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/purchases/summary?page=2&pageSize=1"), HttpStatusCode.OK);
        var groups = summary.GetProperty("currencies").EnumerateArray().ToList();
        Assert.Equal(2, groups.Count);
        var pen = groups.Single(group => group.GetProperty("currency").GetString() == "PEN");
        Assert.Equal(2, pen.GetProperty("purchaseCount").GetInt32());
        Assert.Equal(150m, pen.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(30m, pen.GetProperty("paidAmount").GetDecimal());
        Assert.Equal(120m, pen.GetProperty("outstandingBalance").GetDecimal());
        Assert.Equal(70m, pen.GetProperty("overdueBalance").GetDecimal());
        Assert.Equal(50m, pen.GetProperty("dueSoonBalance").GetDecimal());
        var usd = groups.Single(group => group.GetProperty("currency").GetString() == "USD");
        Assert.Equal(2, usd.GetProperty("purchaseCount").GetInt32());
        Assert.Equal(1, usd.GetProperty("outstandingCount").GetInt32());
        Assert.Equal(40m, usd.GetProperty("outstandingBalance").GetDecimal());

        var filtered = await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/purchases/summary?currency=PEN&status=overdue"), HttpStatusCode.OK);
        var filteredPen = filtered.GetProperty("currencies")[0];
        Assert.Equal(1, filteredPen.GetProperty("purchaseCount").GetInt32());
        Assert.Equal(70m, filteredPen.GetProperty("outstandingBalance").GetDecimal());
        Assert.Equal(0m, filtered.GetProperty("currencies")[1].GetProperty("totalAmount").GetDecimal());

        var inaccessible = await ApiScenario.ReadAsync(await outsider.Client.GetAsync($"/api/v1/purchases/summary?supplierId={supplierId}"), HttpStatusCode.OK);
        Assert.All(inaccessible.GetProperty("currencies").EnumerateArray(), currency => Assert.Equal(0, currency.GetProperty("purchaseCount").GetInt32()));
    }

    [Fact]
    public async Task SummaryRequiresAuthenticationAndValidatesFilters()
    {
        using var factory = new CreditorApiFactory();
        using var anonymous = factory.CreateApiClient();
        await ApiScenario.ReadAsync(await anonymous.GetAsync("/api/v1/purchases/summary"), HttpStatusCode.Unauthorized);
        using var owner = await ApiScenario.RegisterAsync(factory);
        foreach (var filter in new[] { "currency=EUR", "status=unknown", "dueFrom=2026-11-02&dueTo=2026-01-01", "page=0" })
            await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/purchases/summary?" + filter), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReportLimitsAreEnforcedThroughHttpWithSpanishFieldDetails()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var supplier = await ApiScenario.CreateSupplierAsync(owner.Client);
        owner.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-419");
        var baseline = new Dictionary<string, object?>
        {
            ["supplierId"] = supplier.GetProperty("id").GetGuid(), ["reference"] = "BOUNDS-001",
            ["description"] = "Inventory", ["currency"] = "PEN", ["amount"] = 100m,
            ["purchasedOn"] = ApiScenario.PurchasedOn, ["dueOn"] = ApiScenario.DueOn
        };
        var cases = new (string Field, object Value, string Expected)[]
        {
            ("amount", 10_000_000m, "9999999.99"),
            ("purchasedOn", "1999-12-31", "2000-01-01"),
            ("dueOn", "2101-01-01", "2100-12-31")
        };
        foreach (var (field, value, expected) in cases)
        {
            var request = new Dictionary<string, object?>(baseline) { [field] = value };
            var error = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/purchases", request), HttpStatusCode.BadRequest);
            Assert.Contains(expected, error.GetProperty("errors").GetProperty(field)[0].GetString());
        }
        var list = await ApiScenario.ReadAsync(await owner.Client.GetAsync("/api/v1/purchases"), HttpStatusCode.OK);
        Assert.Equal(0, list.GetProperty("totalCount").GetInt32());
    }
}
