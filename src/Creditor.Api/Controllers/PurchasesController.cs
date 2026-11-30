using Creditor.Application.AccountsPayable;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

/// <summary>Queries and registers supplier obligations in the current business.</summary>
[ApiController]
[Authorize]
[Route("api/v1/purchases")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
public sealed class PurchasesController(IAccountsPayableService service) : ControllerBase
{
    /// <summary>Filters purchases by text, supplier, currency, status and due-date range.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PageResource<PurchaseResource>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PageResource<PurchaseResource>>> List([FromQuery] PurchaseQuery filters, CancellationToken ct)
        => Ok(await service.ListPurchasesAsync(filters, ct));

    /// <summary>Returns filtered totals in separate PEN/USD groups, across all matching pages.</summary>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(ObligationSummaryResource), StatusCodes.Status200OK)]
    public async Task<ActionResult<ObligationSummaryResource>> Summary([FromQuery] PurchaseQuery filters, CancellationToken ct)
        => Ok(await service.GetSummaryAsync(filters, ct));

    /// <summary>Returns purchase totals calculated from the associated payments.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PurchaseResource), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PurchaseResource>> GetById(Guid id, CancellationToken ct)
        => Ok(await service.GetPurchaseAsync(id, ct));

    /// <summary>Creates a purchase with a unique reference per supplier.</summary>
    [HttpPost]
    [Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(PurchaseResource), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PurchaseResource>> Create(CreatePurchaseRequest request, CancellationToken ct)
    {
        var purchase = await service.CreatePurchaseAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = purchase.Id }, purchase);
    }

    /// <summary>Exports the filtered obligations as UTF-8 CSV; amounts remain separated by currency.</summary>
    [HttpGet("export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Export([FromQuery] PurchaseQuery filters, CancellationToken ct)
        => File(await service.ExportPurchasesAsync(filters, ct), "text/csv; charset=utf-8", "creditor-obligations.csv");
}
