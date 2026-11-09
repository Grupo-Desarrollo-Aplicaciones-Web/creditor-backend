using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Creditor.Application.Treasury;

namespace Creditor.IntegrationTests;

internal sealed class TreasuryScenario(TestAccount account, Guid holderId, Guid andesId, Guid marinaId, Guid projectId, Guid cashAccountId) : IDisposable
{
    internal TestAccount Owner { get; } = account;
    internal HttpClient Client => Owner.Client;
    internal Guid HolderId { get; } = holderId;
    internal Guid AndesId { get; } = andesId;
    internal Guid MarinaId { get; } = marinaId;
    internal Guid ProjectId { get; } = projectId;
    internal Guid AccountId { get; } = cashAccountId;
    internal string AccountPath => $"/api/v1/treasury/accounts/{AccountId}";
    internal static async Task<TreasuryScenario> CreateAsync(CreditorApiFactory factory)
    {
        var owner = await ApiScenario.RegisterAsync(factory);
        var holder = await PartyAsync(owner.Client, "Alex", "person");
        var andes = await PartyAsync(owner.Client, "Andes", "company");
        var marina = await PartyAsync(owner.Client, "Marina", "person");
        var project = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/treasury/projects",
            new CreateProjectRequest("Event project", andes, holder, "PEN", 5000m)), HttpStatusCode.Created);
        var account = await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/treasury/accounts",
            new CreateCashAccountRequest("Recorded USD bank", "USD", holder, "bank", "1234")), HttpStatusCode.Created);
        return new(owner, holder, andes, marina, project.GetProperty("id").GetGuid(), account.GetProperty("id").GetGuid());
    }
    internal static async Task<Guid> PartyAsync(HttpClient client, string name, string type)
    {
        var party = await ApiScenario.ReadAsync(await client.PostAsJsonAsync("/api/v1/treasury/parties", new CreatePartyRequest(name, type)), HttpStatusCode.Created);
        return party.GetProperty("id").GetGuid();
    }
    internal AllocationRequest Line(Guid owner, decimal amount, Guid? project = null) => new(owner, HolderId, amount, project);
    internal PostMovementRequest Request(decimal amount, string direction = "in", IReadOnlyList<AllocationRequest>? allocations = null,
        Guid? requestId = null, string? reference = null, string? kind = null) => new(requestId ?? Guid.NewGuid(), direction,
            kind ?? (direction == "in" ? "thirdParty" : "expense"), amount, DateOnly.Parse(ApiScenario.PaidOn),
            reference ?? Guid.NewGuid().ToString(), "Manually recorded cash", HolderId, allocations);
    internal Task<HttpResponseMessage> PostAsync(PostMovementRequest request) => Client.PostAsJsonAsync(AccountPath + "/movements", request);
    internal async Task<JsonElement> PostAsync(decimal amount, string direction = "in", IReadOnlyList<AllocationRequest>? allocations = null)
        => await ApiScenario.ReadAsync(await PostAsync(Request(amount, direction, allocations)), HttpStatusCode.Created);
    internal async Task<JsonElement> AccountAsync() => await ApiScenario.ReadAsync(await Client.GetAsync(AccountPath), HttpStatusCode.OK);
    internal Task<HttpResponseMessage> AllocateAsync(Guid movementId, AppendAllocationsRequest request)
        => Client.PostAsJsonAsync(AccountPath + $"/movements/{movementId}/allocations", request);
    public void Dispose() => Owner.Dispose();
}
