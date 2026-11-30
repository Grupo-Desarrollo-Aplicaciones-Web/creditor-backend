using Creditor.Application.AccountsPayable;
using Creditor.Application.Treasury;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

/// <summary>Manual account, cash and economic-ownership records within the authenticated business.</summary>
[ApiController, Authorize, Route("api/v1/treasury")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
public sealed class TreasuryController(ITreasuryService service) : ControllerBase
{
    /// <summary>Lists people and companies; economic ownership is independent of access roles.</summary>
    [HttpGet("parties"), ProducesResponseType(typeof(PageResource<PartyResource>), 200)]
    public async Task<ActionResult<PageResource<PartyResource>>> Parties(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        => Ok(await service.ListPartiesAsync(page, pageSize, ct));
    [HttpGet("parties/{id:guid}"), ProducesResponseType(typeof(PartyResource), 200)]
    public async Task<ActionResult<PartyResource>> GetParty(Guid id, CancellationToken ct) => Ok(await service.GetPartyAsync(id, ct));
    /// <summary>Registers a person/company without creating a login or granting access.</summary>
    [HttpPost("parties"), Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(PartyResource), 201), ProducesResponseType(typeof(ProblemDetails), 403), ProducesResponseType(typeof(ProblemDetails), 422)]
    public async Task<ActionResult<PartyResource>> CreateParty(CreatePartyRequest request, CancellationToken ct)
    {
        var party = await service.CreatePartyAsync(request, ct);
        return CreatedAtAction(nameof(GetParty), new { id = party.Id }, party);
    }
    [HttpGet("projects"), ProducesResponseType(typeof(PageResource<ProjectResource>), 200)]
    public async Task<ActionResult<PageResource<ProjectResource>>> Projects(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        => Ok(await service.ListProjectsAsync(page, pageSize, ct));
    [HttpGet("projects/{id:guid}"), ProducesResponseType(typeof(ProjectResource), 200)]
    public async Task<ActionResult<ProjectResource>> GetProject(Guid id, CancellationToken ct) => Ok(await service.GetProjectAsync(id, ct));
    /// <summary>Registers a project and optional planning budget; no cash is created.</summary>
    [HttpPost("projects"), Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(ProjectResource), 201), ProducesResponseType(typeof(ProblemDetails), 403), ProducesResponseType(typeof(ProblemDetails), 422)]
    public async Task<ActionResult<ProjectResource>> CreateProject(CreateProjectRequest request, CancellationToken ct)
    {
        var project = await service.CreateProjectAsync(request, ct);
        return CreatedAtAction(nameof(GetProject), new { id = project.Id }, project);
    }
    /// <summary>Reports allocated project inflows/outflows separately by currency; budget is not cash.</summary>
    [HttpGet("projects/{id:guid}/summary"), ProducesResponseType(typeof(ProjectSummaryResource), 200)]
    public async Task<ActionResult<ProjectSummaryResource>> ProjectSummary(Guid id, CancellationToken ct) => Ok(await service.GetProjectSummaryAsync(id, ct));
    [HttpGet("accounts"), ProducesResponseType(typeof(PageResource<CashAccountResource>), 200)]
    public async Task<ActionResult<PageResource<CashAccountResource>>> Accounts(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        => Ok(await service.ListAccountsAsync(page, pageSize, ct));
    [HttpGet("accounts/{id:guid}"), ProducesResponseType(typeof(CashAccountResource), 200)]
    public async Task<ActionResult<CashAccountResource>> GetAccount(Guid id, CancellationToken ct) => Ok(await service.GetAccountAsync(id, ct));
    /// <summary>Registers a manual bank/cash account with zero balance, one currency and at most four identifying digits.</summary>
    [HttpPost("accounts"), Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(CashAccountResource), 201), ProducesResponseType(typeof(ProblemDetails), 403), ProducesResponseType(typeof(ProblemDetails), 422)]
    public async Task<ActionResult<CashAccountResource>> CreateAccount(CreateCashAccountRequest request, CancellationToken ct)
    {
        var account = await service.CreateAccountAsync(request, ct);
        return CreatedAtAction(nameof(GetAccount), new { id = account.Id }, account);
    }
    /// <summary>Lists recorded account movements, with optional date/direction/owner/project filters.</summary>
    [HttpGet("accounts/{accountId:guid}/movements"), ProducesResponseType(typeof(PageResource<CashMovementResource>), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 422)]
    public async Task<ActionResult<PageResource<CashMovementResource>>> Movements(Guid accountId, [FromQuery] MovementQuery query, CancellationToken ct)
        => Ok(await service.ListMovementsAsync(accountId, query, ct));
    [HttpGet("accounts/{accountId:guid}/movements/{movementId:guid}"), ProducesResponseType(typeof(CashMovementResource), 200)]
    public async Task<ActionResult<CashMovementResource>> GetMovement(Guid accountId, Guid movementId, CancellationToken ct)
        => Ok(await service.GetMovementAsync(accountId, movementId, ct));
    /// <summary>Atomically records cash, allocations and command identity. Same requestId/payload replays without posting twice.</summary>
    [HttpPost("accounts/{accountId:guid}/movements"), Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(CashCommandResult), 201), ProducesResponseType(typeof(CashCommandResult), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 403), ProducesResponseType(typeof(ProblemDetails), 409), ProducesResponseType(typeof(ProblemDetails), 422)]
    public async Task<ActionResult<CashCommandResult>> PostMovement(Guid accountId, PostMovementRequest request, CancellationToken ct)
    {
        var result = await service.PostMovementAsync(accountId, request, ct);
        return result.Replayed ? Ok(result) : CreatedAtAction(nameof(GetMovement), new { accountId, movementId = result.Movement.Id }, result);
    }
    /// <summary>Appends classifications to an unassigned remainder; does not change account cash or replace previous allocations.</summary>
    [HttpPost("accounts/{accountId:guid}/movements/{movementId:guid}/allocations"), Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(CashCommandResult), 200), ProducesResponseType(typeof(ProblemDetails), 403)]
    [ProducesResponseType(typeof(ProblemDetails), 409), ProducesResponseType(typeof(ProblemDetails), 422)]
    public async Task<ActionResult<CashCommandResult>> Allocate(Guid accountId, Guid movementId, AppendAllocationsRequest request, CancellationToken ct)
        => Ok(await service.AllocateAsync(accountId, movementId, request, ct));
    /// <summary>Shows cash, unassigned cash and economic-owner positions in each account; currencies are never combined.</summary>
    [HttpGet("funds"), ProducesResponseType(typeof(FundsResource), 200)]
    public async Task<ActionResult<FundsResource>> Funds(CancellationToken ct) => Ok(await service.GetFundsAsync(ct));
}
