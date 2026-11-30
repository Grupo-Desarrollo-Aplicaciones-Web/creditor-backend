$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($env:CREDITOR_MIGRATION_POSTGRES)) {
    throw 'Set CREDITOR_MIGRATION_POSTGRES to a loopback PostgreSQL connection for the postgres maintenance database.'
}

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    dotnet test tests/Creditor.IntegrationTests --filter 'Category=PostgresMigrations' --logger 'trx;LogFileName=backend-postgres-migrations.trx' --results-directory artifacts/test-results
    if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL migration checks failed.' }

    [xml]$results = Get-Content -LiteralPath artifacts/test-results/backend-postgres-migrations.trx
    $counters = $results.TestRun.ResultSummary.Counters
    if ([int]$counters.passed -lt 1 -or [int]$counters.notExecuted -ne 0) {
        throw 'The PostgreSQL migration suite did not execute every case.'
    }
} finally { Pop-Location }
