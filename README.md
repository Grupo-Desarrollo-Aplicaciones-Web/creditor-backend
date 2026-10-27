# CREDITOR Backend

## Overview

CREDITOR manages supplier credit purchases, outstanding obligations and payment records for small businesses. This repository contains the local AV2 backend increment in C# and ASP.NET Core, with a relational database and business-scoped HTTP endpoints.

## Authorship

- Author: Miguel Angel Egocheaga Suyo.
- Git identity: `MIguelAngelES7 <95198651+MiguelAngel0107@users.noreply.github.com>`.
- Repository: local `creditor-backend`; no remote configured.

## Run locally

Requirements: .NET SDK 8.0.400 or a later .NET 8 feature band, and PowerShell for the initialization script. Docker is optional for the SQLite development mode.

From this repository:

```powershell
dotnet restore
.\scripts\Initialize-Local.ps1
dotnet run --project src/Creditor.Api --launch-profile http
```

Open **http://localhost:5188/swagger**. The script creates an ignored `appsettings.Local.json` with a random signing key and a local SQLite connection. It preserves existing configuration. It never creates a user or prints the key. Register your business through `POST /api/v1/auth/register`, then use the returned token in Swagger's **Authorize** dialog.

Passwords require at least 12 characters, upper/lowercase letters, a digit and a non-alphanumeric character. Business IDs, account IDs and permissions are assigned by the server. Public registration creates a new business; an owner adds members to that business through `POST /api/v1/users`.

The local HTTP profile binds only to localhost. Stop an existing instance before running another on port 5188.

## Implemented capabilities

| Capability | Behavior |
| --- | --- |
| Identity | Registration, login, current account, hashed passwords, lockout after five failures and short-lived JWTs. |
| Membership | Owner-managed FinanceAdmin and Viewer accounts. No public role or business selection. |
| Suppliers | Create, list, search and retrieve within the authenticated business. |
| Purchases | Register and retrieve obligations; paginate and filter by supplier, text, currency, status and due dates. |
| Payments | Record and list abonos; reject invalid dates, currencies and payments exceeding the balance. |
| Concurrency | A version token and a transactional save protect the purchase aggregate against simultaneous overpayments. |
| Private documents | One purchase receipt and one voucher per payment; PDF/PNG/JPEG up to 2 MiB, authenticated upload/download and no public file URLs. |
| Reporting | Filtered CSV export with invariant monetary values and spreadsheet formula protection; maximum 10,000 matching rows. |
| External service | BCRP/SBS reference exchange rate, observation date, source attribution, caching and upstream error handling. |
| API quality | OpenAPI/Swagger, English/Spanish errors, exact-origin CORS, health checks and authentication rate limits. |

`Owner` and `FinanceAdmin` can register business operations. `Viewer` can read data and download existing documents. Only an owner can create members.

## Architecture

```text
src/
  Creditor.Domain/          Business entities and invariants
  Creditor.Application/     Use-case contracts, requests and response resources
  Creditor.Infrastructure/  EF Core, Identity, private storage and BCRP adapter
  Creditor.Api/             Controllers, authentication, errors and composition
tests/
  Creditor.IntegrationTests/ Full HTTP pipeline and external-adapter tests
```

Project dependencies flow `Api -> Infrastructure -> Application -> Domain`. The domain does not depend on ASP.NET Core or EF Core. Features are organized around Identity, AccountsPayable, Attachments and ExchangeRates.

The server derives the business from validated JWT claims; it never trusts a business ID from a submitted resource. Composite foreign keys enforce business consistency. Money uses `decimal` with two fractional digits; balances and statuses are computed from purchases and their payments rather than stored separately. Business dates use `America/Lima` by default; timestamps are UTC.

## PostgreSQL

PostgreSQL is the target relational database. SQLite is only a local development/test option and is rejected in Production.

1. Copy `.env.example` to ignored `.env`, and set a unique `POSTGRES_PASSWORD`.
2. Start Docker Desktop, then run `docker compose up -d postgres`.
3. In ignored `src/Creditor.Api/appsettings.Local.json`, change `Database:Provider` to `Postgres` and set `ConnectionStrings:Creditor` with the local database connection and password. Keep `Database:MigrateOnStartup` true for the local session.
4. Run the API using the command above. The initializer applies the committed PostgreSQL migrations and creates roles without seeding accounts.

The Docker port is bound to `127.0.0.1`. Set `POSTGRES_PORT` if port 5432 is already occupied. PostgreSQL data lives in the named `creditor-postgres` volume; do not delete the volume to troubleshoot ordinary application errors.

Generate an idempotent schema script without a running database:

```powershell
dotnet tool restore
dotnet ef migrations script --idempotent --project src/Creditor.Api --startup-project src/Creditor.Api --output artifacts/creditor-postgresql.sql
```

SQLite uses `EnsureCreated` for a new local database, not PostgreSQL migrations. It cannot incrementally upgrade an older SQLite schema; preserve existing data and use a separate development database when changing the model. Deployment targets must use PostgreSQL migrations.

## Configuration

| Setting | Purpose |
| --- | --- |
| `Database:Provider` | `Postgres` or local/test `Sqlite`. |
| `ConnectionStrings:Creditor` | Connection to the selected database. |
| `Database:MigrateOnStartup` | Apply local schema initialization; false by default. |
| `Jwt:SigningKey` | Required secret with at least 32 characters; initializer creates 64 random bytes. |
| `Jwt:Issuer` / `Jwt:Audience` | Validated token issuer and audience. |
| `Jwt:ExpirationMinutes` | Access-token lifetime, default 30 minutes. |
| `Cors:AllowedOrigins` | Exact Vue origins, default localhost/127.0.0.1 on port 5174. |
| `Storage:RootPath` | Private directory outside `wwwroot`; use a persistent private volume for deployment. |
| `BusinessTimeZone` | Calendar used for purchase/payment dates, default America/Lima. |
| `ExchangeRates:*` | Official BCRP origin, cache and permitted observation age. |

Environment variables use double underscores, for example `ConnectionStrings__Creditor`. They override local JSON. `appsettings.Local.json` is loaded only in Development and is excluded from publish output. Never commit credentials or signing material. There is no built-in default password or hard-coded demo account.

English is the default for errors and documentation. Send `Accept-Language: es-419` for Spanish error details and validation fields. Resource property names, currency codes and error codes remain stable.

## Verify

```powershell
.\scripts\Verify-Local.ps1
```

This restores dependencies, builds, runs tests, checks the PostgreSQL model against migrations and generates the idempotent SQL script. It does not publish or deploy. Test logs are written under ignored `artifacts/test-results`.

See [API contracts](docs/api-contract.md), [external service and attribution](docs/external-service.md), [test design](tests/Creditor.IntegrationTests/README.md) and [local verification record](docs/local-verification.md).

## Increment boundaries

This backend is prepared locally. The existing Vue application still uses its TB1 adapter until the separate HTTP integration feature is implemented. No remote repository, push, release tag or deployment has been created. Loans/installments, subscriptions, password recovery/email verification and edit/delete workflows are not implemented in this increment.

Document checks verify size, extension, MIME and file signatures; they do not perform antivirus scanning. File storage and database writes clean up failed operations but are not a distributed transaction. Production operations require a persistent private storage volume and coordinated backups.

## Contribution workflow

See [CONTRIBUTING.md](CONTRIBUTING.md). Features start from `develop` and are integrated locally after verification. `main` is reserved for reviewed releases.
