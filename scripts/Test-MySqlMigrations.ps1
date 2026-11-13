$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ([string]::IsNullOrWhiteSpace($env:CREDITOR_MIGRATION_MYSQL)) {
    throw 'Set CREDITOR_MIGRATION_MYSQL to a loopback MySQL admin connection without Database.'
}
$backendRoot = Split-Path -Parent $PSScriptRoot
Push-Location $backendRoot
try {
    dotnet test tests/Creditor.IntegrationTests --filter 'Category=MySqlMigrations' --logger 'trx;LogFileName=backend-mysql-migrations.trx' --results-directory artifacts/test-results
    [xml]$results = Get-Content -LiteralPath artifacts/test-results/backend-mysql-migrations.trx
    $counters = $results.TestRun.ResultSummary.Counters
    if ([int]$counters.total -eq 0 -or [int]$counters.executed -ne [int]$counters.total -or [int]$counters.failed -ne 0) {
        throw 'Every MySQL migration case must execute successfully; skipped tests are not verification.'
    }
} finally { Pop-Location }
