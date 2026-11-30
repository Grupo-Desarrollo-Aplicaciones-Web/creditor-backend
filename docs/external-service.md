# External service: BCRPData exchange-rate reference

## Purpose and source

CREDITOR reads the last usable USD/PEN reference observation from the Banco Central de Reserva del Peru's BCRPData API. The selected daily series is **PD04640PD: TC Sistema bancario SBS (S/ por US$) - Venta**. Its unit is PEN for one USD.

This information supports a reference display in the application. It never changes a purchase's currency, recalculates historical amounts, settles a payment, or combines outstanding PEN and USD balances automatically. The inverse quote is a mathematical reciprocal of the published selling reference; it is not an SBS buying quote or an offered transaction price.

Primary sources:

- [BCRPData API documentation](https://estadisticas.bcrp.gob.pe/estadisticas/series/ayuda/api).
- [Official daily-series catalogue](https://estadisticas.bcrp.gob.pe/estadisticas/series/diarias/tipo-de-cambio-nominal).
- [Selected series](https://estadisticas.bcrp.gob.pe/estadisticas/series/diarias/resultados/PD04640PD/html).
- [BCRPData conditions of use](https://estadisticas.bcrp.gob.pe/estadisticas/series/ayuda/condiciones-de-uso), which permit reproduction when the source is cited.

No account, API key, payment, personal information, or business records are sent to this provider. Queries contain a fixed series code, a date interval, and the response-language parameter.

## API contract

Both routes invoke the same authenticated operation:

```http
GET /api/v1/exchange-rates/reference?baseCurrency=USD&targetCurrency=PEN
GET /api/v1/exchange-rates?baseCurrency=USD&targetCurrency=PEN
Authorization: Bearer <access-token>
```

Only `USD` to `PEN` and `PEN` to `USD` are supported. Currency codes are trimmed and normalized to uppercase; unknown currencies and same-currency pairs return `400` with code `invalid_currency`. The caller cannot select a provider URL or series.

Successful response fields:

| Field | Meaning |
| --- | --- |
| `baseCurrency`, `targetCurrency` | Requested direction, normalized to uppercase. |
| `rate` | Published PEN-per-USD reference, or its reciprocal rounded to 12 decimal places. |
| `asOfDate` | Actual source observation date in `YYYY-MM-DD` format. |
| `updatedAt` | Compatibility alias of `asOfDate`, also a date. It is not a publication timestamp. |
| `retrievedAt` | UTC timestamp of the successful provider retrieval. Cache hits preserve it. |
| `provider` | `BCRPData / SBS`. |
| `attribution` | Source attribution and an indication that the quote is for reference. |
| `sourceUrl` | Link to the official PD04640PD series. |
| `isReciprocal` | `true` only for the derived PEN-to-USD direction. |

The consumer must display the attribution, source link, observation date, and reciprocal indicator where the reference is shown. The backend includes this metadata; the current work does not add the display to the separate Vue application.

## Provider request and mapping

The provider path is constructed internally:

```text
https://estadisticas.bcrp.gob.pe/estadisticas/series/api/PD04640PD/json/{start-date}/{today}/ing
```

`today` comes from the configured business clock. `start-date` is `today - LookbackDays`; the default search interval is 30 days. The service expects one configured series and a `periods` array. It parses each period's date and single value, then selects the most recent positive numeric observation that is not in the future and does not exceed `MaxAgeDays`.

The live gateway was observed appending an HTML PHP diagnostic when the request did not identify a client. Requests therefore send `User-Agent: Mozilla/5.0 (compatible; CREDITOR/0.1)` and `Accept: application/json`. JSON parsing remains strict: a body containing JSON followed by HTML is rejected as an upstream failure, not partially accepted. The provider can still return Spanish month abbreviations such as `Set` despite `/ing`; an explicit English/Spanish month mapping and a validated `DateOnly` constructor avoid machine-culture differences. A two-digit year is resolved against the current or preceding year in the bounded query interval, without depending on the operating system's calendar pivot.

An observation marked `n.d.`, with invalid data, outside the search interval, or older than the freshness limit is not used. If no usable observation remains, the operation fails instead of inventing a rate or mislabelling old data as today's quote.

## Configuration and operational limits

Settings are optional because the following defaults are defined in `ExchangeRateOptions`:

```json
{
  "ExchangeRates": {
    "BaseUrl": "https://estadisticas.bcrp.gob.pe/",
    "CacheMinutes": 60,
    "LookbackDays": 30,
    "MaxAgeDays": 7
  }
}
```

- `BaseUrl` must be the official HTTPS origin on its default port, without credentials, query, fragment, or extra path.
- `CacheMinutes` is between 60 and 1,440. The in-process cache is shared between both directions. Simultaneous requests share one fetch; the business date and freshness setting form part of the cache key.
- `LookbackDays` is between 7 and 90. This bounds the source query.
- `MaxAgeDays` is between 1 and 30 and cannot exceed `LookbackDays`. This separately bounds the age of an acceptable observation, including weekends and holidays.
- The configured typed HTTP client limits the complete provider request to five seconds and the buffered response to 1 MiB.
- Failed requests are not cached. A later request may recover.
- Each backend process maintains its own cache. A future multi-instance deployment may need a distributed cache and shared request coordination.

Missing or malformed JSON, unusable observations, HTTP failures including rate limiting, and provider timeouts return `503` with code `exchange_rate_unavailable`. An authenticated user can retry later. Client cancellation propagates as cancellation, including when the quote was already cached; it is not reported as a provider outage. Authentication failures use the API's normal `401` response.

## Verification record and limitations

One real source request was verified on **27 October 2026** for the interval 1-27 October 2026 and returned HTTP `200`. In that response, the latest usable observation was **26 October 2026: 3.446 PEN per USD**; 27 October was `n.d.`. This records the inspected response, not a claim that this value is current whenever this document is read. The runtime performs its own dated query.

`ExchangeRatesTests` uses a simulated HTTP provider to cover source mapping, missing/future/stale observations, reciprocal metadata, caching and concurrent requests, invalid currencies, provider errors, recovery, timeout, cancellation, and origin validation. Automated tests do not rely on the real BCRP endpoint being available. The real request above does not prove deployment, an availability guarantee, or financial correctness for an actual transaction.

The source may be revised, may not publish on weekends or holidays, and may become unavailable or change its schema. Always retain the observation date and attribution. This integration is a local backend increment; no hosting, remote publication, or frontend integration is implied.
