using System.Security.Claims;
using Creditor.Application.Common;

namespace Creditor.Api.Security;

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid UserId => Claim("sub");
    public Guid BusinessId => Claim("business_id");
    private Guid Claim(string name) => Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(name), out var id)
        && id != Guid.Empty ? id : throw new ApiException("unauthorized", 401);
}
