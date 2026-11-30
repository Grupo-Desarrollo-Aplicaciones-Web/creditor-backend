using System.Net;
using System.Net.Http.Json;

namespace Creditor.IntegrationTests;

public sealed class TenantIsolationTests
{
    [Fact]
    public async Task AnotherBusinessCannotListReadOrPayAnObligation()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        using var outsider = await ApiScenario.RegisterAsync(factory);
        var (supplier, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var purchaseId = purchase.GetProperty("id").GetGuid();
        var supplierId = supplier.GetProperty("id").GetGuid();

        var suppliers = await ApiScenario.ReadAsync(await outsider.Client.GetAsync("/api/v1/suppliers"), HttpStatusCode.OK);
        var purchases = await ApiScenario.ReadAsync(await outsider.Client.GetAsync("/api/v1/purchases"), HttpStatusCode.OK);
        Assert.Empty(suppliers.GetProperty("items").EnumerateArray());
        Assert.Empty(purchases.GetProperty("items").EnumerateArray());
        await ApiScenario.ReadAsync(await outsider.Client.GetAsync($"/api/v1/suppliers/{supplierId}"), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await outsider.Client.GetAsync($"/api/v1/purchases/{purchaseId}"), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await outsider.Client.GetAsync($"/api/v1/purchases/{purchaseId}/payments"), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(outsider.Client, purchaseId, 20m), HttpStatusCode.NotFound);

        var ownPurchase = await ApiScenario.ReadAsync(await owner.Client.GetAsync($"/api/v1/purchases/{purchaseId}"), HttpStatusCode.OK);
        Assert.Equal(100m, ownPurchase.GetProperty("balance").GetDecimal());
    }

    [Fact]
    public async Task PurchaseCannotReferenceASupplierFromAnotherBusiness()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        using var outsider = await ApiScenario.RegisterAsync(factory);
        var supplier = await ApiScenario.CreateSupplierAsync(owner.Client);
        var response = await outsider.Client.PostAsJsonAsync("/api/v1/purchases", new
        {
            supplierId = supplier.GetProperty("id").GetGuid(),
            reference = "FOREIGN-001", description = "Attempted cross-business reference",
            currency = "PEN", amount = 100m, purchasedOn = ApiScenario.PurchasedOn, dueOn = ApiScenario.DueOn
        });
        await ApiScenario.ReadAsync(response, HttpStatusCode.NotFound);
        var purchases = await ApiScenario.ReadAsync(await outsider.Client.GetAsync("/api/v1/purchases"), HttpStatusCode.OK);
        Assert.Equal(0, purchases.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task ResourceOwnershipComesFromTheAuthenticatedUser()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        using var other = await ApiScenario.RegisterAsync(factory);
        var supplier = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/suppliers", new
        {
            name = "Server scoped supplier", organizationId = other.BusinessId, businessId = other.BusinessId
        }), HttpStatusCode.Created);
        Assert.Equal(owner.BusinessId, supplier.GetProperty("organizationId").GetGuid());
        var purchase = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/purchases", new
        {
            supplierId = supplier.GetProperty("id").GetGuid(), organizationId = other.BusinessId,
            reference = "SCOPE-001", description = "Server scoped purchase", currency = "PEN", amount = 25m,
            purchasedOn = ApiScenario.PurchasedOn, dueOn = ApiScenario.DueOn
        }), HttpStatusCode.Created);
        Assert.Equal(owner.BusinessId, purchase.GetProperty("organizationId").GetGuid());
    }
}
