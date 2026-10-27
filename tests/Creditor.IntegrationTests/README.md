# Backend verification

Run from the repository root:

```powershell
dotnet test tests/Creditor.IntegrationTests/Creditor.IntegrationTests.csproj --logger "trx;LogFileName=backend-integration.trx" --results-directory artifacts/test-results
```

The HTTP scenarios run the actual ASP.NET Core pipeline with Identity, bearer-token validation, authorization, EF Core and a distinct temporary SQLite file per test application. They do not use EF's in-memory provider. The persistence scenario disposes one host and opens a second host against the same file. The concurrency scenario submits competing payments and checks the committed balance and history.

Coverage includes registration and login, password lockout, registration rollback, JWT signature and expiry, role restrictions, server-assigned business ownership, isolation between businesses, purchase validation, payment constraints, duplicate references, filtering, pagination, CSV escaping, health checks, OpenAPI authorization, CORS and localized Problem Details including field messages.

Private-document scenarios cover PDF/PNG/JPEG upload and download, business and role permissions, MIME/signature/extension disagreement, the two-MiB limit, duplicate uploads, payment-to-purchase ownership, attachment response headers and metadata that does not expose disk paths. Each application receives a separate temporary storage directory; cleanup validates its parent and generated name before removal.

Exchange-rate tests use controlled HTTP responses and a controlled clock. They do not rely on live BCRP availability or today's market observations.

SQLite verifies relational behavior locally. PostgreSQL migrations and database-specific behavior must also be checked against PostgreSQL before deploying the AV2 service. Test results are written to the ignored `artifacts/test-results/` directory; the temporary databases are removed when their hosts are disposed.
