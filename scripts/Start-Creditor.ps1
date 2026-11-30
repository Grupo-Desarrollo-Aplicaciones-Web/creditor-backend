#Requires -Version 7.4
param(
    [ValidateSet('MySql', 'Sqlite', 'Postgres')][string]$Database = 'MySql',
    [switch]$InstallDependencies,
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$backend = Split-Path -Parent $PSScriptRoot
$frontend = Join-Path (Split-Path -Parent $backend) 'creditor-web-app'
$vite = Join-Path $frontend 'node_modules/vite/bin/vite.js'
$apiUrl = 'http://127.0.0.1:5188'
$webUrl = 'http://127.0.0.1:5174'

if (-not (Test-Path -LiteralPath (Join-Path $frontend 'package-lock.json'))) {
    throw 'Place creditor-web-app beside creditor-backend in the same directory.'
}
$localConfig = Join-Path $backend 'src/Creditor.Api/appsettings.Local.json'
if ($Database -ne 'Sqlite' -and [string]::IsNullOrWhiteSpace($env:ConnectionStrings__Creditor)) {
    $localSettings = if (Test-Path -LiteralPath $localConfig) { Get-Content -LiteralPath $localConfig -Raw | ConvertFrom-Json } else { $null }
    if ($localSettings.Database.Provider -ne $Database -or [string]::IsNullOrWhiteSpace($localSettings.ConnectionStrings.Creditor)) {
        throw "Configure $Database in the ignored appsettings.Local.json or set ConnectionStrings__Creditor. Existing data/configuration was preserved."
    }
}
$busy = Get-NetTCPConnection -State Listen -LocalPort 5174,5188 -ErrorAction SilentlyContinue
if ($busy) {
    throw ('Stop the existing process listening on port(s) {0} before starting CREDITOR.' -f (($busy.LocalPort | Sort-Object -Unique) -join ', '))
}
if ($InstallDependencies -or -not (Test-Path -LiteralPath $vite)) {
    Push-Location $frontend
    try { npm ci }
    finally { Pop-Location }
}

$logs = Join-Path $backend 'artifacts/workspace-logs'
[void][IO.Directory]::CreateDirectory($logs)
$api = $null
$web = $null

function Wait-Http([string]$Url, [Diagnostics.Process]$Process, [string]$Label, [int]$Seconds) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt $Seconds) {
        if ($Process.HasExited) { throw "$Label exited. See $logs." }
        try {
            $response = Invoke-WebRequest -Uri $Url -TimeoutSec 2 -SkipHttpErrorCheck
            if ($response.StatusCode -eq 200) { return }
        } catch [System.Net.Http.HttpRequestException] {
            # The service is still starting.
        } catch [System.Threading.Tasks.TaskCanceledException] {
            # Retry a startup request that exceeded its short timeout.
        }
        Start-Sleep -Milliseconds 500
    }
    throw "$Label did not become ready at $Url. See $logs."
}

try {
    $apiProcess = @{
        WorkingDirectory = $backend
        WindowStyle = 'Hidden'
        PassThru = $true
        RedirectStandardOutput = (Join-Path $logs 'api.log')
        RedirectStandardError = (Join-Path $logs 'api.error.log')
    }
    if ($Database -eq 'Sqlite') {
        $api = Start-Process @apiProcess -FilePath (Get-Command pwsh.exe).Source `
            -ArgumentList ('-NoProfile -File "{0}"' -f (Join-Path $PSScriptRoot 'Start-IsolatedTreasury.ps1'))
    } else {
        $localConfig = Join-Path $backend 'src/Creditor.Api/appsettings.Local.json'
        if (-not (Test-Path -LiteralPath $localConfig)) { & (Join-Path $PSScriptRoot 'Initialize-Local.ps1') -Provider $Database }
        $api = Start-Process @apiProcess -FilePath (Get-Command dotnet.exe).Source `
            -ArgumentList 'run --project src/Creditor.Api --launch-profile http' `
            -Environment @{ Database__Provider = $Database; Database__MigrateOnStartup = 'true' }
    }
    Wait-Http "$apiUrl/health/ready" $api 'ASP.NET Core' 90

    $web = Start-Process -FilePath (Get-Command node.exe).Source -WorkingDirectory $frontend `
        -ArgumentList 'node_modules/vite/bin/vite.js --host 127.0.0.1 --port 5174 --strictPort' `
        -Environment @{ VITE_API_BASE_URL = "$apiUrl/api/v1" } `
        -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $logs 'web.log') `
        -RedirectStandardError (Join-Path $logs 'web.error.log')
    Wait-Http $webUrl $web 'Vue' 30
    Write-Output "CREDITOR: $webUrl"
    Write-Output "Scalar: $apiUrl/scalar/v1"
    Write-Output "Logs: $logs"
    if ($Check) { return }

    Write-Output 'Press Ctrl+C to stop both services.'
    while (-not $api.HasExited -and -not $web.HasExited) { Start-Sleep -Seconds 1 }
    throw "A CREDITOR service exited. See $logs."
} finally {
    foreach ($process in @($web, $api)) {
        if ($null -eq $process) { continue }
        try {
            if (-not $process.HasExited) {
                $process.Kill($true)
                [void]$process.WaitForExit(5000)
            }
        } catch [InvalidOperationException] {
            if (-not $process.HasExited) { throw }
        } finally {
            $process.Dispose()
        }
    }
}
