using System.ComponentModel.DataAnnotations;

namespace Creditor.Application.Identity;

public sealed record RegisterRequest(
    [Required, StringLength(120, MinimumLength = 2)] string BusinessName,
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 12)] string Password);

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record CreateUserRequest(
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 12)] string Password,
    [Required] string Role);

public sealed record UserResource(Guid Id, Guid BusinessId, string Name, string Email, string Role);
public sealed record AuthResource(string AccessToken, DateTimeOffset ExpiresAt, UserResource User);

/// <summary>Supports business onboarding, authentication and owner-managed membership.</summary>
public interface IIdentityService
{
    Task<AuthResource> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);
    Task<AuthResource> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<UserResource> MeAsync(CancellationToken cancellationToken);
    Task<UserResource> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken);
}

public interface ITokenIssuer
{
    AuthResource Issue(UserResource user);
}
