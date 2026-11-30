using System.Net;
using System.Net.Http.Json;

namespace Creditor.IntegrationTests;

public sealed class ScalarDocumentationTests
{
    [Fact]
    public async Task ScalarCanOpenWithoutLoginAndUsesTheExistingOpenApiContract()
    {
        using var factory = new CreditorApiFactory();
        using var client = factory.CreateApiClient();
        var response = await client.GetAsync("/scalar/v1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("text/html", response.Content.Headers.ContentType?.MediaType);
        var page = await response.Content.ReadAsStringAsync();
        Assert.Contains("CREDITOR API", page);
        Assert.Contains("swagger/v1/swagger.json", page);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/scalar/scalar.js")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/scalar/scalar.aspnetcore.js")).StatusCode);
        Assert.DoesNotContain(CreditorApiFactory.SigningKey, page);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/loans")).StatusCode);
    }

    [Fact]
    public async Task LoanContractDescribesThePersistedScheduleAndRoleProtection()
    {
        using var factory = new CreditorApiFactory();
        using var client = factory.CreateApiClient();
        var document = await ApiScenario.ReadAsync(await client.GetAsync("/swagger/v1/swagger.json"), HttpStatusCode.OK);
        var schema = document.GetProperty("components").GetProperty("schemas").GetProperty("RegisterLoanRequest");
        var fields = schema.GetProperty("properties");
        Assert.Equal(9999999.99m, fields.GetProperty("principal").GetProperty("maximum").GetDecimal());
        Assert.Equal(60, fields.GetProperty("installments").GetProperty("maxItems").GetInt32());
        Assert.Equal(1, fields.GetProperty("installments").GetProperty("minItems").GetInt32());
        Assert.Contains("does not calculate", fields.GetProperty("annualRate").GetProperty("description").GetString());
        var operation = document.GetProperty("paths").GetProperty("/api/v1/loans").GetProperty("post");
        Assert.NotEmpty(operation.GetProperty("security").EnumerateArray());
        foreach (var status in new[] { "201", "400", "401", "403", "422" })
            Assert.True(operation.GetProperty("responses").TryGetProperty(status, out _));
    }

    [Fact]
    public async Task InvalidLoanHasSpecificSpanishFieldFeedback()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        owner.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-419");
        var error = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/loans",
            new { name = "DEMO loan", currency = "PEN", principal = 100m, annualRate = 101m,
                firstDueOn = "2030-01-01", installments = new[] { 100m } }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("tasa", error.GetProperty("errors").GetProperty("annualRate")[0].GetString());
    }
}
