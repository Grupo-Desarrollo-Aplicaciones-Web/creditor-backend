using System.Net;
using System.Text;
using Creditor.Application.Common;
using Creditor.Infrastructure.ExchangeRates;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Creditor.IntegrationTests;

public sealed class ExchangeRatesTests
{
    private const string ValidResponse = """
        {
          "config": { "title": "Tipo de cambio", "series": [{ "name": "SBS Venta", "dec": "3" }] },
          "periods": [
            { "name": "23.Oct.26", "values": ["3.451"] },
            { "name": "27.Oct.26", "values": ["n.d."] },
            { "name": "26.Oct.26", "values": ["3.446"] },
            { "name": "22.Oct.26", "values": ["3.450"] }
          ]
        }
        """;

    [Fact]
    public async Task Reference_uses_latest_published_observation_and_discloses_its_date()
    {
        using var harness = new Harness((_, _) => Task.FromResult(Json(ValidResponse)));
        var result = await harness.Service.GetAsync(" usd ", "pen");

        Assert.Equal("USD", result.BaseCurrency);
        Assert.Equal("PEN", result.TargetCurrency);
        Assert.Equal(3.446m, result.Rate);
        Assert.Equal(new DateOnly(2026, 10, 26), result.AsOfDate);
        Assert.Equal(result.AsOfDate, result.UpdatedAt);
        Assert.Equal(harness.Clock.UtcNow, result.RetrievedAt);
        Assert.False(result.IsReciprocal);
        Assert.Contains("BCRP", result.Provider);
        Assert.Contains("Banco Central", result.Attribution);
        Assert.Contains("PD04640PD", result.SourceUrl);
        Assert.Equal("/estadisticas/series/api/PD04640PD/json/2026-09-27/2026-10-27/ing",
            harness.Handler.LastUri!.AbsolutePath);
    }

    [Fact]
    public async Task Opposite_direction_is_identified_as_reciprocal_and_reuses_cached_source()
    {
        using var harness = new Harness((_, _) => Task.FromResult(Json(ValidResponse)));
        var direct = await harness.Service.GetAsync("USD", "PEN");
        var inverse = await harness.Service.GetAsync("PEN", "USD");

        Assert.Equal(decimal.Round(1m / direct.Rate, 12), inverse.Rate);
        Assert.True(inverse.IsReciprocal);
        Assert.Equal(direct.AsOfDate, inverse.AsOfDate);
        Assert.Equal(direct.RetrievedAt, inverse.RetrievedAt);
        Assert.Equal(1, harness.Handler.Calls);
    }

    [Fact]
    public async Task Concurrent_requests_share_a_single_source_fetch()
    {
        using var harness = new Harness(async (_, token) =>
        {
            await Task.Delay(20, token);
            return Json(ValidResponse);
        });

        var quotes = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => harness.Service.GetAsync("USD", "PEN")));

        Assert.All(quotes, quote => Assert.Equal(3.446m, quote.Rate));
        Assert.Equal(1, harness.Handler.Calls);
    }

    [Theory]
    [InlineData("EUR", "PEN")]
    [InlineData("USD", "GBP")]
    [InlineData("USD", "USD")]
    [InlineData("https://example.com/", "PEN")]
    [InlineData("", "USD")]
    public async Task Unsupported_pairs_are_rejected_before_any_network_request(string source, string target)
    {
        using var harness = new Harness((_, _) => Task.FromResult(Json(ValidResponse)));
        var error = await Assert.ThrowsAsync<ApiException>(() => harness.Service.GetAsync(source, target));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal("invalid_currency", error.Code);
        Assert.Equal(0, harness.Handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Provider_http_failures_return_service_unavailable_without_fallback(HttpStatusCode status)
    {
        using var harness = new Harness((_, _) => Task.FromResult(new HttpResponseMessage(status)));
        var error = await Assert.ThrowsAsync<ApiException>(() => harness.Service.GetAsync("USD", "PEN"));

        Assert.Equal(503, error.StatusCode);
        Assert.Equal("exchange_rate_unavailable", error.Code);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"config\":{\"series\":[]},\"periods\":[]}")]
    [InlineData("{\"config\":{\"series\":[{}]},\"periods\":[{\"name\":\"27.Oct.26\",\"values\":[\"n.d.\"]}]}")]
    [InlineData("{\"config\":{\"series\":[{}]},\"periods\":[{\"name\":\"27.Oct.26\",\"values\":[\"0\"]}]}")]
    [InlineData("{\"config\":{\"series\":[{}]},\"periods\":[{\"name\":\"28.Oct.26\",\"values\":[\"3.4\"]}]}")]
    [InlineData("{\"config\":{\"series\":[{}]},\"periods\":[{\"name\":\"01.Jan.25\",\"values\":[\"3.4\"]}]}")]
    [InlineData("{\"config\":{\"series\":[{}]},\"periods\":[{\"name\":\"10.Oct.26\",\"values\":[\"3.4\"]}]}")]
    public async Task Missing_invalid_future_or_out_of_window_data_is_not_invented(string payload)
    {
        using var harness = new Harness((_, _) => Task.FromResult(Json(payload)));
        var error = await Assert.ThrowsAsync<ApiException>(() => harness.Service.GetAsync("USD", "PEN"));

        Assert.Equal(503, error.StatusCode);
        Assert.Equal("exchange_rate_unavailable", error.Code);
    }

    [Fact]
    public async Task Failed_fetch_is_not_cached_and_a_later_request_can_recover()
    {
        var attempts = 0;
        using var harness = new Harness((_, _) => Task.FromResult(
            Interlocked.Increment(ref attempts) == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Json(ValidResponse)));

        await Assert.ThrowsAsync<ApiException>(() => harness.Service.GetAsync("USD", "PEN"));
        var recovered = await harness.Service.GetAsync("USD", "PEN");

        Assert.Equal(3.446m, recovered.Rate);
        Assert.Equal(2, harness.Handler.Calls);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_misreported_as_a_provider_failure()
    {
        using var cancellation = new CancellationTokenSource();
        using var harness = new Harness((_, token) =>
        {
            cancellation.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(token);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.Service.GetAsync("USD", "PEN", cancellation.Token));
    }

    [Fact]
    public async Task Already_cancelled_request_is_observed_even_when_quote_is_cached()
    {
        using var harness = new Harness((_, _) => Task.FromResult(Json(ValidResponse)));
        await harness.Service.GetAsync("USD", "PEN");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.Service.GetAsync("USD", "PEN", cancellation.Token));
        Assert.Equal(1, harness.Handler.Calls);
    }

    [Fact]
    public async Task Provider_timeout_is_reported_as_service_unavailable()
    {
        using var harness = new Harness((_, _) => throw new TaskCanceledException("Provider timed out."));
        var error = await Assert.ThrowsAsync<ApiException>(() => harness.Service.GetAsync("USD", "PEN"));

        Assert.Equal(503, error.StatusCode);
        Assert.Equal("exchange_rate_unavailable", error.Code);
    }

    [Theory]
    [InlineData("http://estadisticas.bcrp.gob.pe/")]
    [InlineData("https://user:secret@estadisticas.bcrp.gob.pe/")]
    [InlineData("https://estadisticas.bcrp.gob.pe/?redirect=elsewhere")]
    [InlineData("https://example.com/")]
    [InlineData("https://estadisticas.bcrp.gob.pe:8443/")]
    public void Provider_configuration_rejects_insecure_or_credentialed_base_urls(string url) =>
        Assert.False(ExchangeRateOptions.IsValidBaseUrl(url));

    private static HttpResponseMessage Json(string payload) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(payload, Encoding.UTF8, "application/json")
    };

    private sealed class Harness : IDisposable
    {
        private readonly HttpClient _client;
        private readonly MemoryCache _cache = new(new MemoryCacheOptions());
        public StubHandler Handler { get; }
        public FixedClock Clock { get; } = new();
        public BcrpExchangeRateService Service { get; }

        public Harness(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        {
            Handler = new StubHandler(responder);
            _client = new HttpClient(Handler) { BaseAddress = new Uri("https://estadisticas.bcrp.gob.pe/") };
            Service = new BcrpExchangeRateService(_client, _cache, Options.Create(new ExchangeRateOptions()), Clock);
        }

        public void Dispose()
        {
            _client.Dispose();
            _cache.Dispose();
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateOnly Today => new(2026, 10, 27);
        public DateTimeOffset UtcNow => new(2026, 10, 27, 18, 0, 0, TimeSpan.Zero);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        private int _calls;
        public int Calls => _calls;
        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            LastUri = request.RequestUri;
            return responder(request, cancellationToken);
        }
    }
}
