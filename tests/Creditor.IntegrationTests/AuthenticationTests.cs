using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Creditor.IntegrationTests;

public sealed class AuthenticationTests
{
    [Fact]
    public async Task RegistrationAndLoginReturnTheSameServerAssignedIdentity()
    {
        using var factory = new CreditorApiFactory();
        using var account = await ApiScenario.RegisterAsync(factory);
        Assert.Equal("Owner", account.User.GetProperty("role").GetString());
        Assert.NotEqual(Guid.Empty, account.BusinessId);

        var me = await ApiScenario.ReadAsync(await account.Client.GetAsync("/api/v1/auth/me"), HttpStatusCode.OK);
        Assert.Equal(account.User.GetProperty("id").GetGuid(), me.GetProperty("id").GetGuid());
        Assert.Equal(account.BusinessId, me.GetProperty("businessId").GetGuid());
        Assert.False(me.TryGetProperty("passwordHash", out _));

        using var anonymous = factory.CreateApiClient();
        var session = await ApiScenario.ReadAsync(await anonymous.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = account.User.GetProperty("email").GetString(),
            password = ApiScenario.Password
        }), HttpStatusCode.OK);
        Assert.Equal(account.BusinessId, session.GetProperty("user").GetProperty("businessId").GetGuid());
        Assert.False(string.IsNullOrWhiteSpace(session.GetProperty("accessToken").GetString()));
        Assert.True(session.GetProperty("expiresAt").GetDateTimeOffset() > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task ProtectedEndpointsRejectAnonymousRequests()
    {
        using var factory = new CreditorApiFactory();
        using var client = factory.CreateApiClient();
        foreach (var path in new[] { "/api/v1/auth/me", "/api/v1/suppliers", "/api/v1/purchases" })
        {
            var error = await ApiScenario.ReadAsync(await client.GetAsync(path), HttpStatusCode.Unauthorized);
            Assert.Equal(401, error.GetProperty("status").GetInt32());
        }
    }

    [Fact]
    public async Task InvalidPasswordCannotAuthenticate()
    {
        using var factory = new CreditorApiFactory();
        using var account = await ApiScenario.RegisterAsync(factory);
        using var client = factory.CreateApiClient();
        var error = await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = account.User.GetProperty("email").GetString(),
            password = "Incorrect!2026"
        }), HttpStatusCode.Unauthorized);
        Assert.False(error.TryGetProperty("accessToken", out _));
    }

    [Fact]
    public async Task InvalidAndExpiredSignaturesCannotAccessTheApi()
    {
        using var factory = new CreditorApiFactory();
        using var account = await ApiScenario.RegisterAsync(factory);
        using var client = factory.CreateApiClient();
        var token = account.Session.GetProperty("accessToken").GetString()!;
        var parts = token.Split('.');
        parts[2] = (parts[2][0] == 'A' ? "B" : "A") + parts[2][1..];
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", string.Join('.', parts));
        await ApiScenario.ReadAsync(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized);

        var handler = new JwtSecurityTokenHandler();
        var original = handler.ReadJwtToken(token);
        var expired = new JwtSecurityToken("creditor-api", "creditor-web-app", original.Claims,
            DateTime.UtcNow.AddHours(-2), DateTime.UtcNow.AddHours(-1),
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(CreditorApiFactory.SigningKey)),
                SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", handler.WriteToken(expired));
        await ApiScenario.ReadAsync(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RegistrationCannotSelectAnExistingBusiness()
    {
        using var factory = new CreditorApiFactory();
        using var first = await ApiScenario.RegisterAsync(factory);
        using var client = factory.CreateApiClient();
        var session = await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            businessName = "Independent Test Business",
            businessId = first.BusinessId,
            name = "Another Owner",
            email = $"independent-{Guid.NewGuid():N}@example.com",
            password = ApiScenario.Password
        }), HttpStatusCode.Created);
        Assert.NotEqual(first.BusinessId, session.GetProperty("user").GetProperty("businessId").GetGuid());
    }

    [Fact]
    public async Task OwnerCanCreateViewerButViewerCannotWriteOrCreateUsers()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        await ApiScenario.CreateSupplierAsync(owner.Client);
        var email = $"viewer-{Guid.NewGuid():N}@example.com";
        var member = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/users", new
        {
            name = "Test Viewer", email, password = ApiScenario.Password, role = "Viewer"
        }), HttpStatusCode.Created);
        Assert.Equal(owner.BusinessId, member.GetProperty("businessId").GetGuid());

        using var viewer = factory.CreateApiClient();
        var login = await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email, password = ApiScenario.Password
        }), HttpStatusCode.OK);
        viewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetProperty("accessToken").GetString());
        var suppliers = await ApiScenario.ReadAsync(await viewer.GetAsync("/api/v1/suppliers"), HttpStatusCode.OK);
        Assert.Single(suppliers.GetProperty("items").EnumerateArray());
        await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync("/api/v1/suppliers", new { name = "Forbidden supplier" }), HttpStatusCode.Forbidden);
        await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync("/api/v1/users", new
        {
            name = "Escalated", email = "escalated@example.com", password = ApiScenario.Password, role = "FinanceAdmin"
        }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task MemberCreationCannotAssignOwnerRoleOrAnotherBusiness()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        using var other = await ApiScenario.RegisterAsync(factory);
        await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/users", new
        {
            name = "Rejected Owner", email = $"escalation-{Guid.NewGuid():N}@example.com",
            password = ApiScenario.Password, role = "Owner"
        }), HttpStatusCode.BadRequest);

        var member = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/users", new
        {
            name = "Test Finance Admin", email = $"finance-{Guid.NewGuid():N}@example.com",
            password = ApiScenario.Password, role = "FinanceAdmin", businessId = other.BusinessId
        }), HttpStatusCode.Created);
        Assert.Equal(owner.BusinessId, member.GetProperty("businessId").GetGuid());
        Assert.Equal("FinanceAdmin", member.GetProperty("role").GetString());
    }

    [Fact]
    public async Task FinanceAdministratorCanRecordPurchasesAndPaymentsForTheirBusiness()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var email = $"finance-writer-{Guid.NewGuid():N}@example.com";
        await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/users", new
        {
            name = "Finance Writer", email, password = ApiScenario.Password, role = "FinanceAdmin"
        }), HttpStatusCode.Created);
        using var finance = factory.CreateApiClient();
        var login = await ApiScenario.ReadAsync(await finance.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email, password = ApiScenario.Password
        }), HttpStatusCode.OK);
        finance.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetProperty("accessToken").GetString());
        var (_, purchase) = await ApiScenario.CreateObligationAsync(finance);
        Assert.Equal(owner.BusinessId, purchase.GetProperty("organizationId").GetGuid());
        await ApiScenario.ReadAsync(await ApiScenario.PayAsync(finance, purchase.GetProperty("id").GetGuid(), 30m), HttpStatusCode.Created);
    }

    [Fact]
    public async Task FiveFailedPasswordsLockTheAccountEvenWhenTheNextPasswordIsCorrect()
    {
        using var factory = new CreditorApiFactory();
        using var account = await ApiScenario.RegisterAsync(factory);
        using var client = factory.CreateApiClient();
        var email = account.User.GetProperty("email").GetString();
        for (var attempt = 0; attempt < 5; attempt++)
            await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new
            {
                email, password = "WrongPassword!2026"
            }), HttpStatusCode.Unauthorized);

        await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email, password = ApiScenario.Password
        }), HttpStatusCode.Unauthorized);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CreditorDbContext>();
        var user = await db.Users.SingleAsync(item => item.Email == email);
        Assert.NotNull(user.LockoutEnd);
        Assert.True(user.LockoutEnd > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task FailedRegistrationDoesNotLeaveAnOrphanBusinessOrAnotherAccount()
    {
        using var factory = new CreditorApiFactory();
        using var client = factory.CreateApiClient();
        await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            businessName = "Rejected Business", name = "Test Applicant",
            email = $"weak-{Guid.NewGuid():N}@example.com", password = "longbutmissingrequiredcomplexity"
        }), HttpStatusCode.BadRequest);
        await AssertIdentityCountsAsync(factory, 0, 0);

        using var account = await ApiScenario.RegisterAsync(factory);
        await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            businessName = "Duplicate Business", name = "Duplicate Applicant",
            email = account.User.GetProperty("email").GetString()!.ToUpperInvariant(),
            password = ApiScenario.Password
        }), HttpStatusCode.Conflict);
        await AssertIdentityCountsAsync(factory, 1, 1);
    }

    private static async Task AssertIdentityCountsAsync(CreditorApiFactory factory, int businesses, int users)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CreditorDbContext>();
        Assert.Equal(businesses, await db.Businesses.CountAsync());
        Assert.Equal(users, await db.Users.CountAsync());
    }
}
