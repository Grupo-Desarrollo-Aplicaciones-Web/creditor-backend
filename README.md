# CREDITOR Backend

C# / ASP.NET Core 8 modular monolith for business-scoped supplier obligations, abonos, agreed loan schedules and manual treasury records. The Vue frontend lives in the sibling `creditor-web-app` repository.

## Local development

Requirements: .NET 8 SDK, MySQL 8.4, PowerShell 7.4 and Node.js for Vue.

1. Start a local MySQL server. Docker is optional: copy `.env.example` to ignored `.env`, choose unique passwords and run `docker compose up -d mysql`.
2. Run `./scripts/Initialize-Local.ps1 -Provider MySql` if no local configuration exists. It generates signing material without printing it and preserves existing configuration.
3. Set the MySQL connection in ignored `src/Creditor.Api/appsettings.Local.json` or `ConnectionStrings__Creditor`. Select `Database:Provider = MySql`. A connection has the form `Server=127.0.0.1;Port=3306;Database=creditor;User ID=creditor;Password=...`.
4. Run `./scripts/Start-Creditor.ps1` from this repository. The API uses port 5188 and Vue port 5174. Ctrl+C stops the processes launched by the script. Use `-Check` for a startup/readiness check followed by shutdown.

Open `http://127.0.0.1:5188/scalar/v1` to inspect contracts. Register a business through the frontend or `POST /api/v1/auth/register`; the server has no built-in password. Passwords require 12 characters, upper/lowercase, a digit and a symbol. Public registration creates a new business Owner; only that Owner can add FinanceAdmin or Viewer members.

The launcher accepts `-Database Postgres` for historical-provider verification and `-Database Sqlite` for the isolated legacy demo. It does not convert existing PostgreSQL/SQLite data into MySQL, delete older databases, overwrite local credentials or deploy anything. MySQL starts as its own database.

## Implemented capabilities

| Capability | Implemented behavior |
| --- | --- |
| Identity | Registration, login, current user, hashed passwords, lockout and expiring JWT. |
| Membership | Owner creates FinanceAdmin and Viewer accounts in their own business. |
| Suppliers | Create/list/search/read; contact email, tax ID and phone. |
| Purchases | Create/list/read; text, supplier, currency, status and due-date filters. |
| Abonos | Successive positive payments, history, remaining balance and optimistic concurrency. |
| Summary and CSV | Same obligation filters, separate PEN/USD totals and CSV export up to 10,000 matching purchases. |
| Documents | One purchase receipt and one voucher per payment; private PDF/PNG/JPEG up to 2 MiB. |
| Loans | Persist principal, optional descriptive annual rate and 1–60 explicitly agreed monthly installment amounts; list, detail and next scheduled due date. |
| Treasury | Parties, projects, accounts, manual inflows/outflows and economic-owner allocations; idempotent commands and no overdrafts. |
| Reference rates | BCRP/SBS exchange-rate adapter with date/source, cache and error handling. |
| API quality | Scalar with OpenAPI, English/Spanish Problem Details, exact-origin CORS and readiness checks. |

Owner/FinanceAdmin can write; Viewer can read and download existing documents. Every business is derived from the validated JWT, with composite foreign keys preventing cross-business links. Payments and loan registration do not execute real bank transfers. Purchase abonos do not automatically create treasury outflows.

Loans preserve the lender's agreed amounts; the rate is descriptive and is not used to calculate amortization. Installment dates are monthly from the first due date (31 January → 28/29 February → 31 March). There is no installment-payment tracking, late-fee calculation or automatic loan disbursement.

## Architecture

```text
src/
  Creditor.Domain/            Entities, aggregates and value objects
  Creditor.Application/       Use cases and persistence ports
  Creditor.Infrastructure/    EF Core adapters, Identity, private files and BCRP
  Creditor.Migrations.MySql/  MySQL migration chain and snapshot
  Creditor.Api/               Controllers, composition and historical PG migrations
tests/
  Creditor.DomainTests/
  Creditor.IntegrationTests/
```

Domain has no infrastructure dependencies; Application references Domain; Infrastructure implements Application ports. API composes those layers and references the MySQL migration assembly. Purchase owns Payment; CashAccount owns movements/allocations/command receipts; Loan owns LoanInstallment. Money uses decimal values or integer cents, never floating point. Calendar dates use America/Lima and timestamps UTC.

## Persistence and migrations

MySQL 8.4 is the active provider, using Pomelo 8.0.3 with EF Core 8. Its migration chain is independent of the preserved PostgreSQL migrations. MySQL uses backtick-delimited constraints, UTC timestamp conversion and a generated nullable receipt key instead of unsupported partial indexes. A receipt and multiple payment vouchers can coexist.

```powershell
dotnet tool restore
$env:Database__Provider = 'MySql'
dotnet ef migrations has-pending-model-changes --project src/Creditor.Migrations.MySql --startup-project src/Creditor.Api
dotnet ef migrations script --idempotent --project src/Creditor.Migrations.MySql --startup-project src/Creditor.Api --output artifacts/mysql/schema.sql
```

Apply migrations to an empty MySQL database using the API with `Database:MigrateOnStartup=true` or `--migrate-only`. MySQL DDL is not transactionally rolled back as a whole: inspect and repair an interrupted initial schema before retrying; never delete a populated database to silence a migration error. PostgreSQL migrations and their regression suite remain available for compatibility. SQLite is limited to development/tests and has an explicit compatible upgrade for loan tables.

## Configuration

| Setting | Meaning |
| --- | --- |
| `Database:Provider` | `MySql` (default), `Postgres`, or development/test `Sqlite`. |
| `ConnectionStrings:Creditor` | Private connection string for the selected provider. |
| `Database:MigrateOnStartup` | Apply migrations and initialize roles locally. |
| `Jwt:SigningKey` | Private key, generated by local initialization. |
| `Cors:AllowedOrigins` | Exact frontend origins; default localhost/127.0.0.1:5174. |
| `Storage:RootPath` | Private persistent directory outside wwwroot. |
| `BusinessTimeZone` | America/Lima by default. |

Environment variables with `__` override local JSON. Local settings, database files, secrets, uploads and verification artifacts are ignored by Git. Test fixtures create synthetic records; they are not accounts intended for production.

## Verification

```powershell
./scripts/Verify-Local.ps1
# Optional: run the general HTTP suite on real MySQL instead of SQLite.
# Set CREDITOR_TEST_MYSQL to a loopback admin connection WITHOUT Database.
# Set CREDITOR_MIGRATION_MYSQL to the same isolated admin connection.
./scripts/Test-MySqlMigrations.ps1
```

Tests generate and drop only their own `creditor_test_<guid>` databases. See [MySQL migration checks](docs/mysql-migration-tests.md), [historical PostgreSQL checks](docs/postgres-migration-tests.md), [API contracts](docs/api-contract.md), [architecture](docs/architecture.md) and [AV2 traceability](docs/av2-traceability.md).

Remaining product scope includes transfers, reconciliation, customer invoicing/collections, promises, loan installment payments, subscriptions, password recovery, edit/delete workflows and deployment. Some of these are available only in the independent Vue practice demo. BCRP and membership creation currently have API contracts without a dedicated connected frontend screen. Summary/status/treasury queries load business-scoped data in memory; large-volume performance is not certified.

## GitFlow

Use feature/fix branches from develop, Conventional Commits and reviewed non-fast-forward integration. Main is reserved for releases. These changes are prepared locally with the configured user; no push or release is part of this increment. See [CONTRIBUTING.md](CONTRIBUTING.md).
