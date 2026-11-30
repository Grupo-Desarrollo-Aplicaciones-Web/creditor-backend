# PostgreSQL migration regression suite

Run this suite against a disposable local PostgreSQL 16 instance. The connection must target the `postgres` maintenance database on loopback and the test role must be able to create databases. Each case creates and drops its own randomly named `creditor_migration_*` database. Test data is generated inside those databases and is independent of the browser demo or any other business database.

```powershell
$env:CREDITOR_MIGRATION_POSTGRES = 'Host=127.0.0.1;Port=5432;Database=postgres;Username=<test-user>;Password=<test-password>'
./scripts/Test-PostgresMigrations.ps1
Remove-Item Env:CREDITOR_MIGRATION_POSTGRES
```

The runner fails if the database connection is absent or if the suite skips tests. Normal local verification runs the unit and API suites without requiring PostgreSQL. The dedicated CI step provisions PostgreSQL and runs the migration suite on pushes and pull requests for develop and main.

| Scenario | What it checks |
| --- | --- |
| Empty database and migration reapply | All schema versions are recorded exactly once, with no demo tenant or account installed by the migrations. |
| Upgrade from each of the three historical versions | Fictional businesses, suppliers, partial payments in PEN and USD, purchase versions and available voucher metadata survive. |
| Four legacy constraint violations | Out-of-range purchase/payment amounts and two invalid date bounds abort the migration. Existing records and migration history remain intact, and a reviewed repair allows retry. |
| Idempotent SQL | The generated deployment SQL runs twice and retains rows inserted between runs. |
| Treasury rollback and reapply | Older payable data survives the Treasury migration's Down/Up cycle. A Treasury rollback removes Treasury tables, so this test is confined to a disposable database with no Treasury rows. |
| Application restart | Startup applies migrations and roles. After adding a synthetic owner, purchase, partial payment and cash opening, a new API instance authenticates the same owner and reads exact balances. |

The suite also replays the deployment script on the seeded Paper House obligation (PEN 800, paid 300, balance 500), checks concurrent payments on PostgreSQL, and verifies the Andes/Marina cash example. The USD 1,000 receipt and USD 250 expense leave USD 750 cash, USD 350 for Andes and USD 400 for Marina. Replaying the expense after migration reapplication leaves those values unchanged.

Results are saved to `artifacts/test-results/backend-postgres-migrations.trx`. On 2026-11-09 all 14 cases passed against an isolated native PostgreSQL 16.4 cluster.
