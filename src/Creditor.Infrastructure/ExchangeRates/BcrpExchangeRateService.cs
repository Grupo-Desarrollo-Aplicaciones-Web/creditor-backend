using System.Globalization;
using System.Text.Json;
using Creditor.Application.Common;
using Creditor.Application.ExchangeRates;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Creditor.Infrastructure.ExchangeRates;

/// <summary>Reads BCRPData's SBS selling series PD04640PD, with attribution and without fabricated fallback quotes.</summary>
public sealed class BcrpExchangeRateService(
    HttpClient client,
    IMemoryCache cache,
    IOptions<ExchangeRateOptions> options,
    IClock clock) : IExchangeRateService
{
    private const string SeriesCode = "PD04640PD";
    private const string Provider = "BCRPData / SBS";
    private const string Attribution = "Source: Banco Central de Reserva del Peru (BCRPData), SBS selling exchange rate PD04640PD. Reference only.";
    private const string SourceUrl = "https://estadisticas.bcrp.gob.pe/estadisticas/series/diarias/resultados/PD04640PD/html";
    private static readonly SemaphoreSlim FetchGate = new(1, 1);
    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Jan"] = 1, ["Ene"] = 1, ["Feb"] = 2, ["Mar"] = 3,
        ["Apr"] = 4, ["Abr"] = 4, ["May"] = 5, ["Jun"] = 6,
        ["Jul"] = 7, ["Aug"] = 8, ["Ago"] = 8,
        ["Sep"] = 9, ["Sept"] = 9, ["Set"] = 9,
        ["Oct"] = 10, ["Nov"] = 11, ["Dec"] = 12, ["Dic"] = 12
    };

    /// <inheritdoc />
    public async Task<ExchangeRateResource> GetAsync(
        string baseCurrency,
        string targetCurrency,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var source = Normalize(baseCurrency);
        var target = Normalize(targetCurrency);
        if (source == target)
            throw new ApiException("invalid_currency", 400);

        var settings = options.Value;
        if (!ExchangeRateOptions.IsValidBaseUrl(settings.BaseUrl)
            || settings.CacheMinutes is < 60 or > 1440
            || settings.LookbackDays is < 7 or > 90
            || settings.MaxAgeDays is < 1 or > 30
            || settings.MaxAgeDays > settings.LookbackDays)
            throw new InvalidOperationException("The exchange rate source configuration is invalid.");

        var today = clock.Today;
        var cacheKey = $"bcrpdata:{settings.BaseUrl}:{today:yyyy-MM-dd}:{settings.MaxAgeDays}";
        if (!cache.TryGetValue<SourceQuote>(cacheKey, out var quote) || quote is null)
        {
            await FetchGate.WaitAsync(cancellationToken);
            try
            {
                if (!cache.TryGetValue<SourceQuote>(cacheKey, out quote) || quote is null)
                {
                    quote = await FetchAsync(today, settings.LookbackDays, settings.MaxAgeDays, cancellationToken);
                    cache.Set(cacheKey, quote, TimeSpan.FromMinutes(settings.CacheMinutes));
                }
            }
            finally
            {
                FetchGate.Release();
            }
        }

        var reciprocal = source == "PEN";
        var rate = reciprocal ? decimal.Round(1m / quote.Rate, 12) : quote.Rate;
        return new ExchangeRateResource(source, target, rate, quote.Date, quote.RetrievedAt,
            Provider, Attribution, SourceUrl, reciprocal);
    }

    private async Task<SourceQuote> FetchAsync(
        DateOnly today, int lookbackDays, int maxAgeDays, CancellationToken cancellationToken)
    {
        var start = today.AddDays(-lookbackDays);
        var path = FormattableString.Invariant(
            $"estadisticas/series/api/{SeriesCode}/json/{start:yyyy-MM-dd}/{today:yyyy-MM-dd}/ing");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            // BCRP's current gateway appends a PHP diagnostic to JSON for an absent
            // or unrecognized agent. Identify this client using its compatible-agent form.
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (compatible; CREDITOR/0.1)");
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream,
                new JsonDocumentOptions { MaxDepth = 16 }, cancellationToken);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("config", out var config) || config.ValueKind != JsonValueKind.Object
                || !config.TryGetProperty("series", out var series) || series.ValueKind != JsonValueKind.Array
                || series.GetArrayLength() != 1
                || !root.TryGetProperty("periods", out var periods) || periods.ValueKind != JsonValueKind.Array)
                throw Unavailable();

            SourceQuote? last = null;
            foreach (var period in periods.EnumerateArray())
            {
                if (!TryReadObservation(period, today, out var date, out var rate)
                    || date < start || date > today || today.DayNumber - date.DayNumber > maxAgeDays
                    || (last is not null && date <= last.Date))
                    continue;
                last = new SourceQuote(rate, date, clock.UtcNow);
            }

            return last ?? throw Unavailable();
        }
        catch (HttpRequestException)
        {
            throw Unavailable();
        }
        catch (JsonException)
        {
            throw Unavailable();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unavailable();
        }
    }

    private static bool TryReadObservation(JsonElement period, DateOnly today, out DateOnly date, out decimal rate)
    {
        date = default;
        rate = default;
        if (period.ValueKind != JsonValueKind.Object
            || !period.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
            || !period.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array
            || values.GetArrayLength() != 1)
            return false;

        if (!TryParseDate(name.GetString(), today, out date))
            return false;

        var value = values[0];
        var validNumber = value.ValueKind == JsonValueKind.String
            ? decimal.TryParse(value.GetString(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out rate)
            : value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out rate);
        return validNumber && rate is > 0 and <= 1_000_000m;
    }

    private static bool TryParseDate(string? value, DateOnly today, out DateOnly date)
    {
        date = default;
        var parts = value?.Split('.');
        if (parts is not { Length: 3 }
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var day)
            || !Months.TryGetValue(parts[1], out var month)
            || parts[2].Length is not (2 or 4)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var year))
            return false;

        if (parts[2].Length == 2)
        {
            // A query spanning at most 90 days can contain only this year or the
            // preceding year. Resolve the two-digit year against that interval,
            // independently of machine calendar settings or a moving year pivot.
            if (today.Year % 100 == year) year = today.Year;
            else if (today.Year > 1 && (today.Year - 1) % 100 == year) year = today.Year - 1;
            else return false;
        }

        try { date = new DateOnly(year, month, day); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    private static string Normalize(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        return normalized is "PEN" or "USD"
            ? normalized
            : throw new ApiException("invalid_currency", 400);
    }

    private static ApiException Unavailable() => new("exchange_rate_unavailable", 503);

    private sealed record SourceQuote(decimal Rate, DateOnly Date, DateTimeOffset RetrievedAt);
}
