using System.ComponentModel.DataAnnotations;

namespace Creditor.Api.Security;

public sealed class JwtOptions
{
    [Required, MinLength(32)] public string SigningKey { get; set; } = string.Empty;
    [Required] public string Issuer { get; set; } = "creditor-api";
    [Required] public string Audience { get; set; } = "creditor-web-app";
    [Range(5, 120)] public int ExpirationMinutes { get; set; } = 30;
}
