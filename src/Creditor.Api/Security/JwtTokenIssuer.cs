using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Creditor.Application.Common;
using Creditor.Application.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Creditor.Api.Security;

public sealed class JwtTokenIssuer(IOptions<JwtOptions> options, IClock clock) : ITokenIssuer
{
    public AuthResource Issue(UserResource user)
    {
        var settings = options.Value;
        var expiresAt = clock.UtcNow.AddMinutes(settings.ExpirationMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim("business_id", user.BusinessId.ToString()),
            new Claim("role", user.Role)
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience, claims,
            notBefore: clock.UtcNow.UtcDateTime, expires: expiresAt.UtcDateTime, signingCredentials: credentials);
        return new AuthResource(new JwtSecurityTokenHandler().WriteToken(token), expiresAt, user);
    }
}
