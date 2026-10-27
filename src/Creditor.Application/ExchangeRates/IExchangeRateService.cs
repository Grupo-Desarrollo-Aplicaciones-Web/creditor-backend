namespace Creditor.Application.ExchangeRates;

/// <summary>Retrieves the last published reference quote for the currencies supported by CREDITOR.</summary>
public interface IExchangeRateService
{
    Task<ExchangeRateResource> GetAsync(
        string baseCurrency,
        string targetCurrency,
        CancellationToken cancellationToken = default);
}
