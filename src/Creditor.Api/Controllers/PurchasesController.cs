using Creditor.Application.AccountsPayable;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

/// <summary>Queries and registers supplier obligations in the current business.</summary>
[ApiController]
[Authorize]
[Route("api/v1/purchases")]
public sealed class PurchasesController(IAccountsPayableService service) : ControllerBase
{
    /// <summary>Filters purchases by text, supplier, currency, status and due-date range.</summary>
    [HttpGet]
    public async Task<ActionResult<PageResource<PurchaseResource>>> List([FromQuery] PurchaseQuery filters, CancellationToken ct)
        => Ok(await service.ListPurchasesAsync(filters, ct));

    /// <summary>Returns purchase totals calculated from the associated payments.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PurchaseResource>> GetById(Guid id, CancellationToken ct)
        => Ok(await service.GetPurchaseAsync(id, ct));

    /// <summary>Creates a purchase with a unique reference per supplier.</summary>
    [HttpPost]
    [Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(PurchaseResource), StatusCodes.Status201Created)]
    public async Task<ActionResult<PurchaseResource>> Create(CreatePurchaseRequest request, CancellationToken ct)
    {
        var purchase = await service.CreatePurchaseAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = purchase.Id }, purchase);
    }

    /// <summary>Exports the filtered obligations as UTF-8 CSV; amounts remain separated by currency.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] PurchaseQuery filters, CancellationToken ct)
        => File(await service.ExportPurchasesAsync(filters, ct), "text/csv; charset=utf-8", "creditor-obligations.csv");
}
