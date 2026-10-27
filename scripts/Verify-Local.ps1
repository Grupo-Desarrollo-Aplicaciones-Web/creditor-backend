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
    dotnet test Creditor.sln --no-build --logger 'trx;LogFileName=backend-integration.trx' --results-directory artifacts/test-results
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    dotnet ef migrations has-pending-model-changes --project src/Creditor.Api --startup-project src/Creditor.Api --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Model and migrations are inconsistent.' }
    dotnet ef migrations script --idempotent --project src/Creditor.Api --startup-project src/Creditor.Api --no-build --output artifacts/creditor-postgresql.sql
    if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL script generation failed.' }
} finally { Pop-Location }
