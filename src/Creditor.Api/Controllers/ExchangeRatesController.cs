using Creditor.Application.ExchangeRates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

/// <summary>Provides dated USD/PEN reference information to authenticated CREDITOR users.</summary>
[ApiController]
[Authorize]
[Route("api/v1/exchange-rates")]
public sealed class ExchangeRatesController(IExchangeRateService service) : ControllerBase
{
    /// <summary>Gets the last published SBS selling quote from BCRPData or its explicitly identified reciprocal.</summary>
    /// <remarks>Display attribution and AsOfDate. A reference quote never reprices existing purchases or payments.</remarks>
    [HttpGet]
    [HttpGet("reference")]
    [ProducesResponseType(typeof(ExchangeRateResource), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<ExchangeRateResource> Get(
        [FromQuery] string baseCurrency = "USD",
        [FromQuery] string targetCurrency = "PEN",
        CancellationToken cancellationToken = default) =>
        service.GetAsync(baseCurrency, targetCurrency, cancellationToken);
}
