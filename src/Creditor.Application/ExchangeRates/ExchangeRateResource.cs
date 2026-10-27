namespace Creditor.Application.ExchangeRates;

/// <summary>A dated USD/PEN reference quote; it never changes stored purchase or payment currencies.</summary>
public sealed record ExchangeRateResource(
    string BaseCurrency,
    string TargetCurrency,
    decimal Rate,
    DateOnly AsOfDate,
    DateTimeOffset RetrievedAt,
    string Provider,
    string Attribution,
    string SourceUrl,
    bool IsReciprocal)
{
    /// <summary>The observation date, not an invented publication timestamp. Prefer AsOfDate in new clients.</summary>
    public DateOnly UpdatedAt => AsOfDate;
}
