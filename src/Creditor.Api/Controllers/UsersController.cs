using Creditor.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

[ApiController, Route("api/v1/users"), Authorize(Roles = "Owner")]
public sealed class UsersController(IIdentityService identity) : ControllerBase
{
    /// <summary>Adds a finance administrator or read-only member to the owner's business.</summary>
    [HttpPost]
    public async Task<ActionResult<UserResource>> Create(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var resource = await identity.CreateUserAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, resource);
    }
}
