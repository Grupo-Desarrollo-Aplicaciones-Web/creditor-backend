using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Creditor.Application.AccountsPayable;
using Creditor.Application.Common;
using Creditor.Domain.Common;
using Creditor.Domain.Treasury;

namespace Creditor.Application.Treasury;

/// <summary>Coordinates manual treasury records; no bank or payment network is called.</summary>
public sealed class TreasuryService(ITreasuryRepository repository, ICurrentUser user, IClock clock) : ITreasuryService
{
    public async Task<PartyResource> CreatePartyAsync(CreatePartyRequest request, CancellationToken ct)
    {
        var party = Domain(() => new Party(user.BusinessId, request.Name, request.Type, user.UserId, clock.UtcNow));
        repository.Add(party); await repository.SaveChangesAsync(ct); return Map(party);
    }
    public async Task<PartyResource> GetPartyAsync(Guid id, CancellationToken ct) => Map(await PartyAsync(id, ct));
    public async Task<PageResource<PartyResource>> ListPartiesAsync(int page, int pageSize, CancellationToken ct)
    {
        ValidatePage(page, pageSize);
        return Page((await repository.ListPartiesAsync(user.BusinessId, ct)).Select(Map).ToList(), page, pageSize);
    }
    public async Task<ProjectResource> CreateProjectAsync(CreateProjectRequest request, CancellationToken ct)
    {
        var project = Domain(() => new Project(user.BusinessId, request.Name, request.OwnerId, request.ResponsibleId,
            request.Currency, request.BudgetAmount, user.UserId, clock.UtcNow));
        await PartyAsync(project.OwnerId, ct); await PartyAsync(project.ResponsibleId, ct);
        repository.Add(project); await repository.SaveChangesAsync(ct); return Map(project);
    }
    public async Task<ProjectResource> GetProjectAsync(Guid id, CancellationToken ct) => Map(await ProjectAsync(id, ct));
    public async Task<PageResource<ProjectResource>> ListProjectsAsync(int page, int pageSize, CancellationToken ct)
    {
        ValidatePage(page, pageSize);
        return Page((await repository.ListProjectsAsync(user.BusinessId, ct)).Select(Map).ToList(), page, pageSize);
    }
    public async Task<CashAccountResource> CreateAccountAsync(CreateCashAccountRequest request, CancellationToken ct)
    {
        var account = Domain(() => new CashAccount(user.BusinessId, request.Name, request.Currency, request.HolderId,
            request.Kind, request.Ending, user.UserId, clock.UtcNow));
        await PartyAsync(account.HolderId, ct);
        repository.Add(account); await repository.SaveChangesAsync(ct); return Map(account);
    }
    public async Task<CashAccountResource> GetAccountAsync(Guid id, CancellationToken ct) => Map(await AccountAsync(id, false, ct));
    public async Task<PageResource<CashAccountResource>> ListAccountsAsync(int page, int pageSize, CancellationToken ct)
    {
        ValidatePage(page, pageSize);
        return Page((await repository.ListAccountsAsync(user.BusinessId, ct)).Select(Map).ToList(), page, pageSize);
    }

    public async Task<CashCommandResult> PostMovementAsync(Guid accountId, PostMovementRequest request, CancellationToken ct)
    {
        var hash = Fingerprint("movement", accountId, Guid.Empty, request);
        var replay = await ReplayAsync(request.RequestId, hash, ct);
        if (replay is not null) return replay;
        var account = await AccountAsync(accountId, true, ct);
        var allocations = Drafts(request.Allocations);
        await PartyAsync(request.CounterpartyId, ct); await CheckAllocationsAsync(allocations, ct);
        var movement = Domain(() => account.PostMovement(new(request.Direction, request.Kind, request.Amount, request.BookedOn,
            request.Reference, request.Description, request.CounterpartyId, allocations, request.Currency), request.RequestId,
            hash, user.UserId, clock.UtcNow, clock.Today));
        repository.Update(account); await repository.SaveChangesAsync(ct);
        return new(Map(movement, account.Currency), false);
    }
    public async Task<CashCommandResult> AllocateAsync(Guid accountId, Guid movementId, AppendAllocationsRequest request, CancellationToken ct)
    {
        var hash = Fingerprint("allocate", accountId, movementId, request);
        var replay = await ReplayAsync(request.RequestId, hash, ct);
        if (replay is not null) return replay;
        var account = await AccountAsync(accountId, true, ct);
        if (!account.Movements.Any(movement => movement.Id == movementId)) throw Missing();
        var allocations = Drafts(request.Allocations);
        await CheckAllocationsAsync(allocations, ct);
        var movement = Domain(() => account.Allocate(movementId, allocations, request.RequestId, hash, user.UserId, clock.UtcNow));
        repository.Update(account); await repository.SaveChangesAsync(ct);
        return new(Map(movement, account.Currency), false);
    }
    public async Task<CashMovementResource> GetMovementAsync(Guid accountId, Guid movementId, CancellationToken ct)
    {
        var account = await AccountAsync(accountId, false, ct);
        return Map(account.Movements.SingleOrDefault(movement => movement.Id == movementId) ?? throw Missing(), account.Currency);
    }
    public async Task<PageResource<CashMovementResource>> ListMovementsAsync(Guid accountId, MovementQuery query, CancellationToken ct)
    {
        ValidatePage(query.Page, query.PageSize);
        if (query.Direction is not null and not ("in" or "out")) throw Invalid("direction", "Choose in or out.");
        if (query.From > query.To) throw Invalid("to", "The end date cannot precede the start date.");
        var account = await AccountAsync(accountId, false, ct);
        var movements = account.Movements.Where(movement =>
            (query.Direction is null || (movement.SignedCents > 0 ? "in" : "out") == query.Direction)
            && (!query.From.HasValue || movement.BookedOn >= query.From.Value)
            && (!query.To.HasValue || movement.BookedOn <= query.To.Value)
            && ((!query.OwnerId.HasValue && !query.ProjectId.HasValue) || movement.Allocations.Any(allocation =>
                (!query.OwnerId.HasValue || allocation.OwnerId == query.OwnerId.Value)
                && (!query.ProjectId.HasValue || allocation.ProjectId == query.ProjectId.Value))))
            .OrderByDescending(movement => movement.BookedOn).ThenBy(movement => movement.Id)
            .Select(movement => Map(movement, account.Currency)).ToList();
        return Page(movements, query.Page, query.PageSize);
    }
    public async Task<FundsResource> GetFundsAsync(CancellationToken ct)
    {
        var accounts = await repository.ListAccountsAsync(user.BusinessId, ct);
        return new(clock.Today, accounts.Select(account => new AccountFundPosition(account.Id, account.Currency,
            Units(account.BalanceCents), Units(account.UnassignedBalanceCents), account.Movements.SelectMany(movement => movement.Allocations)
                .Select(allocation => allocation.OwnerId).Distinct().Order().Select(owner => new OwnerFundPosition(owner,
                    Units(account.OwnerBalanceCents(owner)))).ToList())).ToList());
    }
    public async Task<ProjectSummaryResource> GetProjectSummaryAsync(Guid id, CancellationToken ct)
    {
        var project = await ProjectAsync(id, ct);
        var accounts = await repository.ListAccountsAsync(user.BusinessId, ct);
        var lines = accounts.SelectMany(account => account.Movements.SelectMany(movement => movement.Allocations
            .Where(allocation => allocation.ProjectId == id).Select(allocation => new
            { account.Currency, Sign = Math.Sign(movement.SignedCents), allocation.Cents }))).ToList();
        return new(Map(project), new[] { "PEN", "USD" }.Select(currency =>
        {
            var matching = lines.Where(line => line.Currency == currency).ToList();
            var inflows = matching.Where(line => line.Sign > 0).Sum(line => line.Cents);
            var outflows = matching.Where(line => line.Sign < 0).Sum(line => line.Cents);
            return new ProjectCurrencySummary(currency, Units(inflows), Units(outflows), Units(inflows - outflows));
        }).ToList());
    }

    private async Task<CashCommandResult?> ReplayAsync(Guid requestId, string hash, CancellationToken ct)
    {
        Domain(() => { TreasuryRules.RequiredId(requestId, "requestId"); return true; });
        var receipt = await repository.FindOperationAsync(user.BusinessId, requestId, ct);
        if (receipt is null) return null;
        if (receipt.RequestHash != hash) throw new ApiException("idempotency_conflict", 409);
        return new(await GetMovementAsync(receipt.AccountId, receipt.MovementId, ct), true);
    }
    private async Task CheckAllocationsAsync(IReadOnlyList<AllocationDraft> allocations, CancellationToken ct)
    {
        foreach (var id in allocations.SelectMany(allocation => new[] { allocation.OwnerId, allocation.ResponsibleId }).Distinct())
            await PartyAsync(id, ct);
        foreach (var id in allocations.Where(allocation => allocation.ProjectId.HasValue).Select(allocation => allocation.ProjectId!.Value).Distinct())
            await ProjectAsync(id, ct);
    }
    private static List<AllocationDraft> Drafts(IReadOnlyList<AllocationRequest>? requests)
    {
        if (requests?.Count > 100 || requests?.Any(request => request is null) == true)
            throw Invalid("allocations", "Submit at most 100 valid allocation records.");
        return requests?.Select(request => new AllocationDraft(request.OwnerId, request.ResponsibleId, request.ProjectId, request.Amount)).ToList() ?? [];
    }
    private async Task<Party> PartyAsync(Guid id, CancellationToken ct) => await repository.FindPartyAsync(user.BusinessId, id, ct) ?? throw Missing();
    private async Task<Project> ProjectAsync(Guid id, CancellationToken ct) => await repository.FindProjectAsync(user.BusinessId, id, ct) ?? throw Missing();
    private async Task<CashAccount> AccountAsync(Guid id, bool tracking, CancellationToken ct)
        => await repository.FindAccountAsync(user.BusinessId, id, tracking, ct) ?? throw Missing();
    private static T Domain<T>(Func<T> action)
    {
        try { return action(); }
        catch (DomainValidationException exception) { throw new ApiException("validation_failed", 422, exception.Errors.ToDictionary(entry => entry.Key, entry => entry.Value)); }
        catch (TreasuryConflictException exception) { throw new ApiException(exception.Code, 409); }
    }
    private static string Fingerprint<T>(string kind, Guid accountId, Guid movementId, T request)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}:{accountId:D}:{movementId:D}:" + JsonSerializer.Serialize(request))));
    private static void ValidatePage(int page, int size)
    { if (page < 1 || size is < 1 or > 100 || (long)(page - 1) * size > int.MaxValue) throw new ApiException("validation_failed", 400, new() { ["page"] = ["Page must be positive and pageSize must be between 1 and 100."] }); }
    private static PageResource<T> Page<T>(IReadOnlyList<T> rows, int page, int size) => new(rows.Skip((page - 1) * size).Take(size).ToList(), page, size, rows.Count);
    private static ApiException Missing() => new("resource_not_found", 404);
    private static ApiException Invalid(string field, string message) => new("validation_failed", 422, new() { [field] = [message] });
    private static decimal Units(long cents) => cents / 100m;
    private static PartyResource Map(Party party) => new(party.Id, party.Name, party.Type, party.CreatedBy, party.CreatedAt);
    private static ProjectResource Map(Project project) => new(project.Id, project.Name, project.OwnerId, project.ResponsibleId,
        project.Currency, project.BudgetCents.HasValue ? Units(project.BudgetCents.Value) : null, project.CreatedBy, project.CreatedAt);
    private static CashAccountResource Map(CashAccount account) => new(account.Id, account.Name, account.Currency, account.HolderId,
        account.Kind, account.Ending, Units(account.BalanceCents), Units(account.UnassignedBalanceCents), account.Version, account.CreatedBy, account.CreatedAt);
    private static CashMovementResource Map(CashMovement movement, string currency) => new(movement.Id, movement.AccountId, currency,
        movement.SignedCents > 0 ? "in" : "out", movement.Kind, Units(Math.Abs(movement.SignedCents)), Units(movement.SignedCents),
        Units(movement.UnassignedCents), movement.BookedOn, movement.Reference, movement.Description, movement.CounterpartyId,
        movement.Allocations.OrderBy(allocation => allocation.CreatedAt).ThenBy(allocation => allocation.Id).Select(allocation => new AllocationResource(
            allocation.Id, allocation.OwnerId, allocation.ResponsibleId, allocation.ProjectId, Units(allocation.Cents), allocation.CreatedBy, allocation.CreatedAt)).ToList(),
        movement.CreatedBy, movement.CreatedAt);
}
