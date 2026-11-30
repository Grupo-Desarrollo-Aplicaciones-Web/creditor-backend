using Creditor.Application.Common;
using Creditor.Application.Identity;
using Creditor.Domain.Identity;
using Creditor.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace Creditor.Infrastructure.Identity;

public sealed class IdentityService(
    CreditorDbContext db, UserManager<ApplicationUser> users, ICurrentUser actor,
    ITokenIssuer tokens, IClock clock) : IIdentityService
{
    public async Task<AuthResource> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var business = new Business { Name = request.BusinessName.Trim(), CreatedAt = clock.UtcNow };
        db.Businesses.Add(business);
        var user = NewUser(request.Name, request.Email, business.Id);
        await CreateAsync(user, request.Password, Roles.Owner);
        await transaction.CommitAsync(cancellationToken);
        return tokens.Issue(Resource(user, Roles.Owner));
    }

    public async Task<AuthResource> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || await users.IsLockedOutAsync(user))
            throw new ApiException("invalid_credentials", 401);
        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            throw new ApiException("invalid_credentials", 401);
        }
        await users.ResetAccessFailedCountAsync(user);
        var role = (await users.GetRolesAsync(user)).Single();
        return tokens.Issue(Resource(user, role));
    }

    public async Task<UserResource> MeAsync(CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || user.BusinessId != actor.BusinessId) throw new ApiException("unauthorized", 401);
        return Resource(user, (await users.GetRolesAsync(user)).Single());
    }

    public async Task<UserResource> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var owner = await users.FindByIdAsync(actor.UserId.ToString());
        if (owner is null || !await users.IsInRoleAsync(owner, Roles.Owner))
            throw new ApiException("forbidden", 403);
        if (request.Role is not (Roles.FinanceAdmin or Roles.Viewer))
            throw new ApiException("invalid_role", 400);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var user = NewUser(request.Name, request.Email, actor.BusinessId);
        await CreateAsync(user, request.Password, request.Role);
        await transaction.CommitAsync(cancellationToken);
        return Resource(user, request.Role);
    }

    private async Task CreateAsync(ApplicationUser user, string password, string role)
    {
        try
        {
            var result = await users.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                var errors = result.Errors.GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray());
                var duplicate = result.Errors.Any(x => x.Code is "DuplicateEmail" or "DuplicateUserName");
                throw new ApiException(duplicate ? "duplicate_email" : "invalid_user", duplicate ? 409 : 400, errors);
            }
            var assigned = await users.AddToRoleAsync(user, role);
            if (!assigned.Succeeded) throw new InvalidOperationException("Unable to assign account permissions.");
        }
        catch (DbUpdateException exception) when (exception.InnerException is
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } or
            SqliteException { SqliteExtendedErrorCode: 2067 } || MySqlErrors.IsDuplicate(exception.InnerException))
        {
            throw new ApiException("registration_conflict", 409);
        }
    }

    private static ApplicationUser NewUser(string name, string email, Guid businessId) => new()
    {
        Id = Guid.NewGuid(), BusinessId = businessId, FullName = name.Trim(),
        UserName = email.Trim(), Email = email.Trim(), LockoutEnabled = true,
        SecurityStamp = Guid.NewGuid().ToString()
    };

    private static UserResource Resource(ApplicationUser user, string role) =>
        new(user.Id, user.BusinessId, user.FullName, user.Email!, role);
}
