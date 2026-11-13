$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
Push-Location $backendRoot
try {
    dotnet restore Creditor.sln
    if ($LASTEXITCODE -ne 0) { throw 'Dependency restore failed.' }
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw 'Local tool restore failed.' }
    dotnet build Creditor.sln --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    dotnet test tests/Creditor.DomainTests --no-build --logger 'trx;LogFileName=backend-domain.trx' --results-directory artifacts/test-results
    if ($LASTEXITCODE -ne 0) { throw 'Domain unit tests failed.' }
    dotnet test tests/Creditor.IntegrationTests --no-build --filter 'Category!=PostgresMigrations&Category!=MySqlMigrations' --logger 'trx;LogFileName=backend-integration.trx' --results-directory artifacts/test-results
    if ($LASTEXITCODE -ne 0) { throw 'Integration tests failed.' }
    $env:Database__Provider = 'MySql'
    dotnet ef migrations has-pending-model-changes --project src/Creditor.Migrations.MySql --startup-project src/Creditor.Api --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Model and migrations are inconsistent.' }
    dotnet ef migrations script --idempotent --project src/Creditor.Migrations.MySql --startup-project src/Creditor.Api --no-build --output artifacts/mysql/schema.sql
    if ($LASTEXITCODE -ne 0) { throw 'MySQL script generation failed.' }
} finally { Pop-Location }
