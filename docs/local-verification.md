# Local backend verification

Verification date: 27 October 2026 (America/Lima). This is evidence for the local backend increment, separate from AV2 publication.

## Environment and automated verification

- Windows x64, .NET SDK 8.0.400, .NET runtime 8.0.8.
- Target framework: .NET 8. EF Core/Identity/JWT packages pinned to 8.0.33; PostgreSQL provider 8.0.11.
- Command: `scripts/Verify-Local.ps1`.
- Build: passed with zero warnings and zero errors.
- Test result: **86 passed, 0 failed, 0 not executed**, out of 86 tests.
- Raw result, retained locally: `artifacts/test-results/backend-integration.trx`.
- Tests exercise the real HTTP pipeline with isolated relational SQLite databases, roles, tenants, balances, concurrent payments, persistence, private documents, language, filters, CSV and OpenAPI. BCRP edge cases use controlled HTTP responses.
- PostgreSQL migration model check: no pending model changes.
- Idempotent PostgreSQL script generated at `artifacts/creditor-postgresql.sql`.
- `dotnet publish -c Release` passed. The output under `artifacts/publish` was checked to exclude `appsettings.Local.json`.
- `docker compose config --quiet` passed without starting a container.

## Kestrel HTTP verification

A real process listened on `http://localhost:5188` using an isolated local smoke database and synthetic records. Final run: `2026-10-27T18:03:20.083586+00:00`. No account passwords or bearer tokens are retained in this report or the summary.

| Check | Observed HTTP status |
| --- | --- |
| /health/live | 200 |
| /health/ready | 200 |
| /swagger/v1/swagger.json | 200 |
| register | 201 |
| authenticated account | 200 |
| create supplier | 201 |
| create purchase | 201 |
| record payment | 201 |
| reject overpayment | 422 |
| read balance | 200 |
| private receipt upload | 201 |
| private receipt download | 200 |
| reject anonymous document access | 401 |
| filtered CSV export | 200 |
| live BCRP reference | 200 |

A PEN 100 purchase followed by a PEN 30 payment produced a remaining balance of PEN 70. A payment of PEN 71 was rejected. The private download matched the uploaded bytes and used attachment disposition. The CSV contained the filtered purchase and its remaining balance.

Raw smoke summary, retained locally: `artifacts/smoke/summary.json`.

## External provider result and corrections

The authenticated BCRP endpoint returned HTTP 200. It reported an observation dated `2026-10-26` and preserved the provider attribution and retrieval timestamp. Its quote is a reference, not an executed currency conversion.

The initial live check exposed BCRP returning diagnostic HTML after JSON for an unrecognized/missing User-Agent. The adapter now sends a compatible identified client and requests JSON. It continues to reject contaminated responses. Regression tests cover the real payload, client identification, missing observations, Spanish/English month names, invalid dates, cache behavior, cancellation, staleness and century boundaries.

Other defects caught and corrected by verification: query-prefix binding in list/CSV search; global OpenAPI bearer security incorrectly inherited by public onboarding; and payload-too-large errors being converted to HTTP 400.

## Boundaries and next verification

- PostgreSQL migrations and SQL are prepared, but no real PostgreSQL server was exercised because the local Docker engine was stopped. Before AV2 deployment, run the migrations and the critical payment/tenant flows against PostgreSQL.
- SQLite schema initialization is for new development/test files. It is not a production migration strategy.
- Source configuration and private local credentials remain on this machine. No remote, push, deployment, release branch or tag was created.
- The Vue application still needs its separate HTTP-adapter integration and authenticated workflows.
- The owned HTTP verification server was stopped after checking the flow; port 5188 is available for the next local run.
