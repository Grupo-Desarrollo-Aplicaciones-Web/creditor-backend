using Creditor.Application.AccountsPayable;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

/// <summary>Lists and registers suppliers in the authenticated user's business.</summary>
[ApiController]
[Authorize]
[Route("api/v1/suppliers")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
public sealed class SuppliersController(IAccountsPayableService service) : ControllerBase
{
    /// <summary>Returns a paginated, optionally searched supplier list.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PageResource<SupplierResource>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PageResource<SupplierResource>>> List(
        CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? query = null)
        => Ok(await service.ListSuppliersAsync(page, pageSize, query, ct));

    /// <summary>Returns a supplier belonging to the current business, or 404.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(SupplierResource), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupplierResource>> GetById(Guid id, CancellationToken ct)
        => Ok(await service.GetSupplierAsync(id, ct));

    /// <summary>Creates a supplier; the business identifier is taken from the authenticated identity.</summary>
    [HttpPost]
    [Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(SupplierResource), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SupplierResource>> Create(CreateSupplierRequest request, CancellationToken ct)
    {
        var supplier = await service.CreateSupplierAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = supplier.Id }, supplier);
    }
}
