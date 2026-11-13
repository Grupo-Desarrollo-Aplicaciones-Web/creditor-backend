using Creditor.Application.AccountsPayable;
using Creditor.Application.Loans;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/loans")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
public sealed class LoansController(LoanService service) : ControllerBase
{
    /// <summary>Lists recorded loans and their next scheduled due date.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PageResource<LoanSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PageResource<LoanSummary>>> List(CancellationToken ct,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        => Ok(await service.ListAsync(page, pageSize, ct));

    /// <summary>Returns the original agreement and its monthly schedule.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(LoanDetail), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LoanDetail>> GetById(Guid id, CancellationToken ct)
        => Ok(await service.GetAsync(id, ct));

    /// <summary>Records the agreed amounts and calculates monthly due dates from the first due date.</summary>
    [HttpPost]
    [Authorize(Roles = "Owner,FinanceAdmin")]
    [ProducesResponseType(typeof(LoanDetail), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<LoanDetail>> Create(RegisterLoanRequest request, CancellationToken ct)
    {
        var loan = await service.RegisterAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = loan.Loan.Id }, loan);
    }
}
