using Creditor.Application.AccountsPayable;
using Creditor.Domain.Treasury;

namespace Creditor.Application.Treasury;

public sealed record CreatePartyRequest(string Name, string Type);
public sealed record PartyResource(Guid Id, string Name, string Type, Guid CreatedBy, DateTimeOffset CreatedAt);
public sealed record CreateProjectRequest(string Name, Guid OwnerId, Guid ResponsibleId, string Currency, decimal? BudgetAmount = null);
public sealed record ProjectResource(Guid Id, string Name, Guid OwnerId, Guid ResponsibleId, string Currency,
    decimal? BudgetAmount, Guid CreatedBy, DateTimeOffset CreatedAt);
public sealed record CreateCashAccountRequest(string Name, string Currency, Guid HolderId, string Kind, string? Ending = null);
public sealed record CashAccountResource(Guid Id, string Name, string Currency, Guid HolderId, string Kind, string Ending,
    decimal Balance, decimal UnassignedBalance, Guid Version, Guid CreatedBy, DateTimeOffset CreatedAt);
public sealed record AllocationRequest(Guid OwnerId, Guid ResponsibleId, decimal Amount, Guid? ProjectId = null);
public sealed record PostMovementRequest(Guid RequestId, string Direction, string Kind, decimal Amount, DateOnly BookedOn,
    string Reference, string Description, Guid CounterpartyId, IReadOnlyList<AllocationRequest>? Allocations = null, string? Currency = null);
public sealed record AppendAllocationsRequest(Guid RequestId, IReadOnlyList<AllocationRequest> Allocations);
public sealed record AllocationResource(Guid Id, Guid OwnerId, Guid ResponsibleId, Guid? ProjectId, decimal Amount,
    Guid CreatedBy, DateTimeOffset CreatedAt);
public sealed record CashMovementResource(Guid Id, Guid AccountId, string Currency, string Direction, string Kind,
    decimal Amount, decimal SignedAmount, decimal UnassignedAmount, DateOnly BookedOn, string Reference, string Description,
    Guid CounterpartyId, IReadOnlyList<AllocationResource> Allocations, Guid CreatedBy, DateTimeOffset CreatedAt);
public sealed record CashCommandResult(CashMovementResource Movement, bool Replayed);
public sealed record MovementQuery(int Page = 1, int PageSize = 20, string? Direction = null,
    Guid? OwnerId = null, Guid? ProjectId = null, DateOnly? From = null, DateOnly? To = null);
public sealed record OwnerFundPosition(Guid OwnerId, decimal Balance);
public sealed record AccountFundPosition(Guid AccountId, string Currency, decimal CashBalance, decimal UnassignedBalance,
    IReadOnlyList<OwnerFundPosition> Owners);
public sealed record FundsResource(DateOnly AsOfDate, IReadOnlyList<AccountFundPosition> Accounts);
public sealed record ProjectCurrencySummary(string Currency, decimal Inflows, decimal Outflows, decimal Net);
public sealed record ProjectSummaryResource(ProjectResource Project, IReadOnlyList<ProjectCurrencySummary> Currencies);

public interface ITreasuryService
{
    Task<PartyResource> CreatePartyAsync(CreatePartyRequest request, CancellationToken ct);
    Task<PartyResource> GetPartyAsync(Guid id, CancellationToken ct);
    Task<PageResource<PartyResource>> ListPartiesAsync(int page, int pageSize, CancellationToken ct);
    Task<ProjectResource> CreateProjectAsync(CreateProjectRequest request, CancellationToken ct);
    Task<ProjectResource> GetProjectAsync(Guid id, CancellationToken ct);
    Task<PageResource<ProjectResource>> ListProjectsAsync(int page, int pageSize, CancellationToken ct);
    Task<CashAccountResource> CreateAccountAsync(CreateCashAccountRequest request, CancellationToken ct);
    Task<CashAccountResource> GetAccountAsync(Guid id, CancellationToken ct);
    Task<PageResource<CashAccountResource>> ListAccountsAsync(int page, int pageSize, CancellationToken ct);
    Task<CashCommandResult> PostMovementAsync(Guid accountId, PostMovementRequest request, CancellationToken ct);
    Task<CashCommandResult> AllocateAsync(Guid accountId, Guid movementId, AppendAllocationsRequest request, CancellationToken ct);
    Task<CashMovementResource> GetMovementAsync(Guid accountId, Guid movementId, CancellationToken ct);
    Task<PageResource<CashMovementResource>> ListMovementsAsync(Guid accountId, MovementQuery query, CancellationToken ct);
    Task<FundsResource> GetFundsAsync(CancellationToken ct);
    Task<ProjectSummaryResource> GetProjectSummaryAsync(Guid id, CancellationToken ct);
}

public interface ITreasuryRepository
{
    Task<Party?> FindPartyAsync(Guid businessId, Guid id, CancellationToken ct);
    Task<Project?> FindProjectAsync(Guid businessId, Guid id, CancellationToken ct);
    Task<CashAccount?> FindAccountAsync(Guid businessId, Guid id, bool tracking, CancellationToken ct);
    Task<CashOperation?> FindOperationAsync(Guid businessId, Guid requestId, CancellationToken ct);
    Task<IReadOnlyList<Party>> ListPartiesAsync(Guid businessId, CancellationToken ct);
    Task<IReadOnlyList<Project>> ListProjectsAsync(Guid businessId, CancellationToken ct);
    Task<IReadOnlyList<CashAccount>> ListAccountsAsync(Guid businessId, CancellationToken ct);
    void Add(Party party);
    void Add(Project project);
    void Add(CashAccount account);
    void Update(CashAccount account);
    Task SaveChangesAsync(CancellationToken ct);
}
