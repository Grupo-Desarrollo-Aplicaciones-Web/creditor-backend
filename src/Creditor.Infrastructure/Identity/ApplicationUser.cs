using Creditor.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace Creditor.Infrastructure.Identity;

/// <summary>Identity account bound to exactly one business.</summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public Guid BusinessId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public Business Business { get; set; } = null!;
}
