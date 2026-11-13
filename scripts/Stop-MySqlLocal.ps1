#Requires -Version 7.4
param([string]$MySqlBin = '')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$backendRoot = Split-Path -Parent $PSScriptRoot
$localRoot = Join-Path $backendRoot 'artifacts/mysql-local'
$clientFile = Join-Path $localRoot 'client.cnf'
if (-not (Test-Path -LiteralPath $clientFile)) { throw 'No managed local MySQL configuration exists.' }
if (-not $MySqlBin) {
    $client = Get-Command mysqladmin.exe -ErrorAction SilentlyContinue
    if ($client) { $MySqlBin = Split-Path -Parent $client.Source }
    else { $MySqlBin = Join-Path $env:ProgramFiles 'MySQL/MySQL Server 8.4/bin' }
}
$reported = & (Join-Path $MySqlBin 'mysql.exe') "--defaults-file=$clientFile" --connect-timeout=3 --batch --skip-column-names '--execute=SELECT @@datadir;'
if ($LASTEXITCODE -ne 0) { throw 'Could not authenticate the managed MySQL instance.' }
$expected = [IO.Path]::GetFullPath((Join-Path $localRoot 'data')).TrimEnd('\', '/')
$actual = [IO.Path]::GetFullPath(($reported -join '').Trim()).TrimEnd('\', '/')
if (-not $actual.Equals($expected, [StringComparison]::OrdinalIgnoreCase)) { throw 'Refusing to stop a different MySQL data directory.' }
& (Join-Path $MySqlBin 'mysqladmin.exe') "--defaults-file=$clientFile" --connect-timeout=3 shutdown
if ($LASTEXITCODE -ne 0) { throw 'Could not stop the managed local MySQL instance.' }
Write-Output 'Managed MySQL stopped; its data remains in artifacts/mysql-local.'
