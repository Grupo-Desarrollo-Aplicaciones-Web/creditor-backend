using System.Net;
using System.Net.Http.Json;

namespace Creditor.IntegrationTests;

public sealed class ApiContractTests
{
    [Fact]
    public async Task HealthChecksAndOpenApiAreAvailable()
    {
        using var factory = new CreditorApiFactory();
        using var client = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        var document = await ApiScenario.ReadAsync(await client.GetAsync("/swagger/v1/swagger.json"), HttpStatusCode.OK);
        var paths = document.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/auth/login", out _));
        Assert.True(paths.TryGetProperty("/api/v1/purchases", out _));
        Assert.True(paths.TryGetProperty("/api/v1/purchases/{purchaseId}/payments", out _) ||
            paths.TryGetProperty("/api/v1/purchases/{id}/payments", out _));
        var security = document.GetProperty("components").GetProperty("securitySchemes");
        Assert.Contains(security.EnumerateObject(), scheme =>
            scheme.Value.TryGetProperty("scheme", out var value) &&
            string.Equals(value.GetString(), "bearer", StringComparison.OrdinalIgnoreCase));
        foreach (var path in new[] { "/api/v1/auth/register", "/api/v1/auth/login" })
        {
            var operation = paths.GetProperty(path).GetProperty("post");
            var hasRequirements = operation.TryGetProperty("security", out var requirements)
                || document.TryGetProperty("security", out requirements);
            var allowsAnonymous = !hasRequirements || requirements.GetArrayLength() == 0
                || requirements.EnumerateArray().Any(requirement => !requirement.EnumerateObject().Any());
            Assert.True(allowsAnonymous,
                "Public onboarding must not inherit a bearer requirement from the OpenAPI document.");
        }
        var protectedOperation = paths.GetProperty("/api/v1/purchases").GetProperty("get");
        Assert.True(protectedOperation.TryGetProperty("security", out var protectedRequirements)
            || document.TryGetProperty("security", out protectedRequirements));
        Assert.NotEmpty(protectedRequirements.EnumerateArray());
        Assert.All(protectedRequirements.EnumerateArray(), requirement => Assert.True(requirement.TryGetProperty("Bearer", out _)));
    }

    [Fact]
    public async Task FinancialOpenApiDescribesEnforcedLimitsAndFailureResponses()
    {
        using var factory = new CreditorApiFactory();
        using var client = factory.CreateApiClient();
        var document = await ApiScenario.ReadAsync(await client.GetAsync("/swagger/v1/swagger.json"), HttpStatusCode.OK);
        var schemas = document.GetProperty("components").GetProperty("schemas");
        var purchase = schemas.GetProperty("CreatePurchaseRequest");
        Assert.Equal(9_999_999.99m, purchase.GetProperty("properties").GetProperty("amount").GetProperty("maximum").GetDecimal());
        Assert.Equal(0.01m, purchase.GetProperty("properties").GetProperty("amount").GetProperty("multipleOf").GetDecimal());
        Assert.Contains(purchase.GetProperty("required").EnumerateArray(), property => property.GetString() == "supplierId");
        Assert.True(purchase.TryGetProperty("example", out _));
        var paths = document.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/purchases/summary", out _));
        var summarySuccess = paths.GetProperty("/api/v1/purchases/summary").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.EndsWith("/ObligationSummaryResource", summarySuccess.GetProperty("$ref").GetString());
        var purchaseResponses = paths.GetProperty("/api/v1/purchases").GetProperty("post").GetProperty("responses");
        foreach (var status in new[] { "201", "400", "401", "403", "404", "409" })
            Assert.True(purchaseResponses.TryGetProperty(status, out _), status);
        var paymentResponses = paths.GetProperty("/api/v1/purchases/{purchaseId}/payments").GetProperty("post").GetProperty("responses");
        Assert.True(paymentResponses.TryGetProperty("422", out _));
        Assert.True(paymentResponses.TryGetProperty("409", out _));
    }

    [Fact]
    public async Task ApiErrorsUseProblemDetailsAndSupportSpanish()
    {
        using var factory = new CreditorApiFactory();
        using var english = factory.CreateApiClient();
        english.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US");
        using var spanish = factory.CreateApiClient();
        spanish.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-419");

        var enResponse = await english.GetAsync("/api/v1/auth/me");
        var esResponse = await spanish.GetAsync("/api/v1/auth/me");
        Assert.Equal("application/problem+json", enResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("application/problem+json", esResponse.Content.Headers.ContentType?.MediaType);
        var en = await ApiScenario.ReadAsync(enResponse, HttpStatusCode.Unauthorized);
        var es = await ApiScenario.ReadAsync(esResponse, HttpStatusCode.Unauthorized);
        Assert.Equal(en.GetProperty("code").GetString(), es.GetProperty("code").GetString());
        Assert.NotEqual(en.GetProperty("detail").GetString(), es.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task CorsAllowsConfiguredFrontendButNotAnUnknownOrigin()
    {
        using var factory = new CreditorApiFactory();
        using var client = factory.CreateApiClient();
        using var allowed = new HttpRequestMessage(HttpMethod.Options, "/api/v1/purchases");
        allowed.Headers.Add("Origin", "http://localhost:5174");
        allowed.Headers.Add("Access-Control-Request-Method", "POST");
        allowed.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
        var allowedResponse = await client.SendAsync(allowed);
        Assert.True(allowedResponse.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowedOrigins));
        Assert.Equal("http://localhost:5174", Assert.Single(allowedOrigins));

        using var denied = new HttpRequestMessage(HttpMethod.Options, "/api/v1/purchases");
        denied.Headers.Add("Origin", "https://untrusted.example");
        denied.Headers.Add("Access-Control-Request-Method", "POST");
        var deniedResponse = await client.SendAsync(denied);
        Assert.False(deniedResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task FieldValidationMessagesAreLocalizedWithoutChangingTheirKeys()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        owner.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US");
        var english = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/suppliers", new
        {
            name = "X"
        }), HttpStatusCode.BadRequest);
        owner.Client.DefaultRequestHeaders.AcceptLanguage.Clear();
        owner.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-419");
        var spanish = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/suppliers", new
        {
            name = "X"
        }), HttpStatusCode.BadRequest);
        var englishMessage = english.GetProperty("errors").GetProperty("name")[0].GetString();
        var spanishMessage = spanish.GetProperty("errors").GetProperty("name")[0].GetString();
        Assert.False(string.IsNullOrWhiteSpace(spanishMessage));
        Assert.NotEqual(englishMessage, spanishMessage);
        Assert.Equal(english.GetProperty("code").GetString(), spanish.GetProperty("code").GetString());
    }
}
