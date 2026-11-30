# Backend verification

Run from the repository root:

```powershell
dotnet test tests/Creditor.IntegrationTests/Creditor.IntegrationTests.csproj --logger "trx;LogFileName=backend-integration.trx" --results-directory artifacts/test-results
```

Pure domain tests now live in `tests/Creditor.DomainTests` and reference only the Domain project (no API or EF). Run them with `dotnet test tests/Creditor.DomainTests --logger "trx;LogFileName=backend-domain.trx" --results-directory artifacts/test-results`. `scripts/Verify-Local.ps1` builds the solution and runs both projects with distinct log names, then verifies migrations and generates PostgreSQL SQL.

The HTTP scenarios run the actual ASP.NET Core pipeline with Identity, bearer-token validation, authorization, EF Core and a distinct temporary SQLite file per test application. They do not use EF's in-memory provider. The persistence scenario disposes one host and opens a second host against the same file. The concurrency scenario submits competing payments and checks the committed balance and history.

Coverage includes registration and login, password lockout, registration rollback, JWT signature and expiry, role restrictions, server-assigned business ownership, isolation between businesses, purchase validation, payment constraints, duplicate references, filtering, pagination, CSV escaping, health checks, OpenAPI authorization, CORS and localized Problem Details including field messages.

`DomainInvariantTests` invokes the domain without HTTP or EF: transaction bounds, immutable Money, reference normalization, date bounds, aggregate-owned payments, mutation-free rejection and exact settlement. `ObligationSummaryTests` verifies separate currency totals across list pages, filters, cross-business exclusion and the report's limits through HTTP. OpenAPI checks cover the same monetary limits and failure responses exposed to future clients.

Treasury coverage includes holder/economic-owner separation, cash conservation, unassigned cash already spent, partial and appended allocation, amounts/dates/currency, request replay and conflicting reuse, independent projects/budgets, actor attribution, account-scoped filters, roles and cross-tenant references, persisted replay after host restart, competing spending/classification, and deterministic stale-save rollback of cash/allocations/command receipts. Composite foreign keys are tested independently of application lookups. An old SQLite schema is refused while a sentinel record remains intact.

Private-document scenarios cover PDF/PNG/JPEG upload and download, business and role permissions, MIME/signature/extension disagreement, the two-MiB limit, duplicate uploads, payment-to-purchase ownership, attachment response headers and metadata that does not expose disk paths. Each application receives a separate temporary storage directory; cleanup validates its parent and generated name before removal.

Exchange-rate tests use controlled HTTP responses and a controlled clock. They do not rely on live BCRP availability or today's market observations.

SQLite verifies relational behavior locally. PostgreSQL migrations and database-specific behavior must also be checked against PostgreSQL before deploying the AV2 service. Test results are written to the ignored `artifacts/test-results/` directory; the temporary databases are removed when their hosts are disposed.
