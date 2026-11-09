using Creditor.Application.AccountsPayable;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

/// <summary>Reads and records payments without exceeding a purchase's remaining balance.</summary>
[ApiController]
[Authorize]
[Route("api/v1/purchases/{purchaseId:guid}/payments")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
public sealed class PaymentsController(IAccountsPayableService service) : ControllerBase
{
    /// <summary>Returns the paginated payment history of a purchase in the current business.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PageResource<PaymentResource>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PageResource<PaymentResource>>> List(
        Guid purchaseId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        => Ok(await service.ListPaymentsAsync(purchaseId, page, pageSize, ct));

    /// <summary>Returns one payment, concealing records from other businesses.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PaymentResource), StatusCodes.Status200OK)]
    public async Task<ActionResult<PaymentResource>> GetById(Guid purchaseId, Guid id, CancellationToken ct)
        => Ok(await service.GetPaymentAsync(purchaseId, id, ct));

    /// <summary>Atomically records a payment using optimistic aggregate concurrency control.</summary>
    [HttpPost]
    [Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(PaymentResource), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PaymentResource>> Create(Guid purchaseId, CreatePaymentRequest request, CancellationToken ct)
    {
        var payment = await service.CreatePaymentAsync(purchaseId, request, ct);
        return CreatedAtAction(nameof(GetById), new { purchaseId, id = payment.Id }, payment);
    }
}
