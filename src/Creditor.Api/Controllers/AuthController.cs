using Creditor.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Creditor.Api.Controllers;

[ApiController, Route("api/v1/auth")]
public sealed class AuthController(IIdentityService identity) : ControllerBase
{
    /// <summary>Creates a new business and its owner; joining an existing business requires its owner.</summary>
    [HttpPost("register"), AllowAnonymous, EnableRateLimiting("authentication")]
    [ProducesResponseType<AuthResource>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthResource>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var resource = await identity.RegisterAsync(request, cancellationToken);
        return Created("/api/v1/auth/me", resource);
    }

    /// <summary>Authenticates an account and issues a short-lived bearer token.</summary>
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("authentication")]
    public async Task<ActionResult<AuthResource>> Login(LoginRequest request, CancellationToken cancellationToken) =>
        Ok(await identity.LoginAsync(request, cancellationToken));

    /// <summary>Returns the authenticated user's account and business.</summary>
    [HttpGet("me"), Authorize]
    public async Task<ActionResult<UserResource>> Me(CancellationToken cancellationToken) =>
        Ok(await identity.MeAsync(cancellationToken));
}
