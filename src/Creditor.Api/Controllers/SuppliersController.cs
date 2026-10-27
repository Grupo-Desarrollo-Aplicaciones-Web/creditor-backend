using Creditor.Application.AccountsPayable;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

/// <summary>Lists and registers suppliers in the authenticated user's business.</summary>
[ApiController]
[Authorize]
[Route("api/v1/suppliers")]
public sealed class SuppliersController(IAccountsPayableService service) : ControllerBase
{
    /// <summary>Returns a paginated, optionally searched supplier list.</summary>
    [HttpGet]
    public async Task<ActionResult<PageResource<SupplierResource>>> List(
        CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? query = null)
        => Ok(await service.ListSuppliersAsync(page, pageSize, query, ct));

    /// <summary>Returns a supplier belonging to the current business, or 404.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SupplierResource>> GetById(Guid id, CancellationToken ct)
        => Ok(await service.GetSupplierAsync(id, ct));

    /// <summary>Creates a supplier; the business identifier is taken from the authenticated identity.</summary>
    [HttpPost]
    [Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(SupplierResource), StatusCodes.Status201Created)]
    public async Task<ActionResult<SupplierResource>> Create(CreateSupplierRequest request, CancellationToken ct)
    {
        var supplier = await service.CreateSupplierAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = supplier.Id }, supplier);
    }
}
