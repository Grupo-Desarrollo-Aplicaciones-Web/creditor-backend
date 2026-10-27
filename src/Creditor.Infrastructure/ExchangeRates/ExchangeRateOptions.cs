using System.ComponentModel.DataAnnotations;

namespace Creditor.Infrastructure.ExchangeRates;

/// <summary>Controls the public BCRPData source and the bounded cache; it contains no API credentials.</summary>
public sealed class ExchangeRateOptions : IValidatableObject
{
    public const string SectionName = "ExchangeRates";

    public string BaseUrl { get; set; } = "https://estadisticas.bcrp.gob.pe/";

    [Range(60, 1440)]
    public int CacheMinutes { get; set; } = 60;

    [Range(7, 90)]
    public int LookbackDays { get; set; } = 30;

    [Range(1, 30)]
    public int MaxAgeDays { get; set; } = 7;

    public static bool IsValidBaseUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Equals("estadisticas.bcrp.gob.pe", StringComparison.OrdinalIgnoreCase)
        && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment)
        && uri.AbsolutePath == "/";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MaxAgeDays > LookbackDays)
            yield return new ValidationResult("MaxAgeDays cannot exceed LookbackDays.", [nameof(MaxAgeDays)]);
    }
}
