# MySQL migration regression checks

Active database: MySQL 8.4. Provider: Pomelo.EntityFrameworkCore.MySql 8.0.3 / EF Core 8. Migration assembly: `Creditor.Migrations.MySql`. Historical PostgreSQL migrations remain separate.

## Reproduce locally

Use a disposable loopback MySQL server and an administrative test account. Set `CREDITOR_MIGRATION_MYSQL` to its connection without a Database value and run:

```powershell
./scripts/Test-MySqlMigrations.ps1
```

The fixture creates a new `creditor_test_<guid>` database for each test and drops only that generated name. It refuses non-loopback servers and a preselected database. No application database or real records are used.

Set `CREDITOR_TEST_MYSQL` to the same admin connection to run the general HTTP integration suite on MySQL. Explicit SQLite file-compatibility/restart tests keep their original file provider; equivalent MySQL restarts are covered in the migration suite.

## Scenarios

- Fresh schema and repeated migrations with no additional changes.
- Generated idempotent SQL applied twice with a seeded purchase/payment intact.
- Restart preserving identity, successive abonos, loan installments and treasury balance.
- Amount, currency and date constraints reject invalid SQL without changing original records.
- Exact one-cent and 9,999,999.99 endpoint round trips.
- Competing payments leave one successful abono and a valid remaining balance.
- One receipt and vouchers for multiple payments coexist.
- Duplicate and simultaneous attachment uploads produce a single document and HTTP 409.
- Composite foreign keys reject a supplier from another business.

Fixtures explicitly identify demo data. No migration seeds shared passwords or login accounts. MySQL migration tests do not prove automatic conversion of an existing PostgreSQL/SQLite database. Such a data transfer needs a separate reviewed mapping, backup and reconciliation.

## Operational difference

MySQL DDL can commit independently of an EF transaction. A failed first migration can leave a partial schema without its history entry; back up and inspect before repair. The verified reapplication is a completed migration chain and a completed idempotent script. It is not a claim of atomic rollback for arbitrary interrupted DDL.

The generated schema is written to ignored `artifacts/mysql/schema.sql`. Test results are local TRX artifacts; GitHub Actions configuration is prepared but no remote run is implied.

## Reference comparison

The incremental `PreserveNormalizedReferenceAccents` migration explicitly sets `utf8mb4_bin` on Purchase/CashMovement normalized references. Domain normalization still rejects case/whitespace duplicates, while `CAFE` and `CAFÉ` remain distinct as with the earlier PostgreSQL model. Tests cover upgrading the initial MySQL schema with existing payments and treasury records, and both kinds of reference through the API. Downgrading to an accent-insensitive collation can fail when both spellings already exist; no automatic data rewrite is performed.
