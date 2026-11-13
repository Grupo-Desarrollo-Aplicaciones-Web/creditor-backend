#Requires -Version 7.4
param(
    [ValidateRange(1024,65535)][int]$Port = 3307,
    [string]$MySqlBin = '',
    [switch]$ConfigureApplication,
    [switch]$PassThru
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$backendRoot = Split-Path -Parent $PSScriptRoot
$localRoot = Join-Path $backendRoot 'artifacts/mysql-local'
$statePath = Join-Path $localRoot 'state.json'
$clientFile = Join-Path $localRoot 'client.cnf'
$dataPath = Join-Path $localRoot 'data'
$configPath = Join-Path $backendRoot 'src/Creditor.Api/appsettings.Local.json'

if (-not $MySqlBin) {
    $server = Get-Command mysqld.exe -ErrorAction SilentlyContinue
    if ($server) { $MySqlBin = Split-Path -Parent $server.Source }
    else { $MySqlBin = Join-Path $env:ProgramFiles 'MySQL/MySQL Server 8.4/bin' }
}
$serverExe = Join-Path $MySqlBin 'mysqld.exe'
$clientExe = Join-Path $MySqlBin 'mysql.exe'
if (-not (Test-Path -LiteralPath $serverExe) -or -not (Test-Path -LiteralPath $clientExe)) {
    throw 'Install MySQL 8.4 or pass -MySqlBin pointing to its bin directory. No Windows service is modified.'
}
$version = & $serverExe --version
if ($version -notmatch '\bVer 8\.4\.') { throw 'This managed local environment requires MySQL 8.4.' }

function Save-State {
    $temporaryState = $statePath + '.new'
    [IO.File]::WriteAllText($temporaryState, ($state | ConvertTo-Json))
    Move-Item -LiteralPath $temporaryState -Destination $statePath -Force
}

function Confirm-ManagedServer([switch]$Bootstrap, [switch]$AllowAccessDenied) {
    $PSNativeCommandUseErrorActionPreference = $false
    $arguments = if ($Bootstrap) {
        @('--no-defaults', '--protocol=tcp', '--host=127.0.0.1', "--port=$Port", '--user=root')
    } else { @("--defaults-file=$clientFile") }
    $result = & $clientExe @arguments --connect-timeout=3 --batch --skip-column-names '--execute=SELECT @@datadir;' 2>&1
    if ($LASTEXITCODE -ne 0) {
        if ($AllowAccessDenied -and (($result -join ' ') -match 'ERROR 1045')) { return $false }
        throw 'Could not authenticate the managed MySQL server. No other instance was modified.'
    }
    $actualPath = [IO.Path]::GetFullPath(($result -join '').Trim()).TrimEnd('\', '/')
    $expectedPath = [IO.Path]::GetFullPath($dataPath).TrimEnd('\', '/')
    if (-not $actualPath.Equals($expectedPath, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The listener belongs to a different data directory. No other instance was modified.'
    }
    return $true
}

function Invoke-LocalSql([string]$Sql, [switch]$Bootstrap) {
    if ($Bootstrap) {
        $Sql | & $clientExe --no-defaults --protocol=tcp --host=127.0.0.1 "--port=$Port" --user=root --connect-timeout=3 --batch --skip-column-names
    } else {
        $Sql | & $clientExe "--defaults-file=$clientFile" --connect-timeout=3 --batch --skip-column-names
    }
    if ($LASTEXITCODE -ne 0) { throw 'Local MySQL command failed. Review artifacts/mysql-local/server.log.' }
}

$newInstallation = -not (Test-Path -LiteralPath $statePath)
if ($newInstallation) {
    if (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue) {
        throw "Port $Port is occupied. This script will not stop another MySQL server."
    }
    if (Test-Path -LiteralPath $dataPath) {
        throw 'A data directory already exists without its state file. It was preserved; restore state.json before retrying.'
    }
    [void][IO.Directory]::CreateDirectory($localRoot)
    & $serverExe --no-defaults --initialize-insecure "--basedir=$(Split-Path -Parent $MySqlBin)" "--datadir=$dataPath" "--log-error=$localRoot/initialize.log"
    if ($LASTEXITCODE -ne 0) { throw 'MySQL initialization failed; inspect artifacts/mysql-local/initialize.log.' }
    $state = @{
        Port = $Port
        RootPassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
        AppPassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
        Database = 'creditor_local'
        Bootstrapped = $false
    }
    Save-State
} else {
    $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json -AsHashtable
    if ([int]$state.Port -ne $Port) { throw "Existing data uses port $($state.Port). Pass -Port $($state.Port)." }
}

$process = $null
try {
    if (-not (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue)) {
        $process = Start-Process -FilePath $serverExe -ArgumentList @(
            '--no-defaults', "--port=$Port", '--bind-address=127.0.0.1', '--mysqlx=0',
            ('--datadir="' + $dataPath + '"'), ('--log-error="' + $localRoot + '/server.log"')
        ) -WindowStyle Hidden -PassThru
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($true) {
            if ($process.HasExited) { throw 'MySQL exited; inspect artifacts/mysql-local/server.log.' }
            $listeners = Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue
            if ($listeners) {
                if (@($listeners | Where-Object OwningProcess -ne $process.Id).Count) { throw 'The port was claimed by another process.' }
                break
            }
            if ($timer.Elapsed.TotalSeconds -ge 30) { throw 'MySQL did not open its loopback port within 30 seconds.' }
            Start-Sleep -Milliseconds 250
        }
    }
    [IO.File]::WriteAllText($clientFile, "[client]`nuser=root`npassword=$($state.RootPassword)`nhost=127.0.0.1`nport=$Port`nprotocol=tcp`n")
    if (-not $state.Bootstrapped) {
        # Recover if a previous run set the password but stopped before saving its state.
        if (-not (Confirm-ManagedServer -AllowAccessDenied)) {
            [void](Confirm-ManagedServer -Bootstrap)
            $bootstrap = "ALTER USER 'root'@'localhost' IDENTIFIED BY '$($state.RootPassword)';"
            Invoke-LocalSql $bootstrap -Bootstrap | Out-Null
        }
        $state.Bootstrapped = $true
        Save-State
    }
    # The generated credentials can only authenticate this local instance. A different server is never reconfigured.
    [void](Confirm-ManagedServer)
    $provision = "CREATE DATABASE IF NOT EXISTS creditor_local CHARACTER SET utf8mb4 COLLATE utf8mb4_bin; CREATE USER IF NOT EXISTS 'creditor_app'@'127.0.0.1' IDENTIFIED BY '$($state.AppPassword)'; GRANT ALL PRIVILEGES ON creditor_local.* TO 'creditor_app'@'127.0.0.1';"
    Invoke-LocalSql $provision | Out-Null

    if ($ConfigureApplication) {
        $settings = @{}
        if (Test-Path -LiteralPath $configPath) {
            $settings = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json -AsHashtable
            if ($settings.Database.Provider -ne 'MySql') {
                $backup = Join-Path $localRoot ('appsettings.previous.' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffffff') + '.json')
                Copy-Item -LiteralPath $configPath -Destination $backup
            }
        }
        if (-not $settings.Database) { $settings.Database = @{} }
        $settings.Database.Provider = 'MySql'
        $settings.Database.MigrateOnStartup = $true
        if (-not $settings.ConnectionStrings) { $settings.ConnectionStrings = @{} }
        $settings.ConnectionStrings.Creditor = "Server=127.0.0.1;Port=$Port;Database=creditor_local;User ID=creditor_app;Password=$($state.AppPassword);SslMode=None;AllowPublicKeyRetrieval=True"
        if (-not $settings.Jwt) { $settings.Jwt = @{} }
        if (-not $settings.Jwt.SigningKey) { $settings.Jwt.SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(64)) }
        if (-not $settings.Storage) { $settings.Storage = @{ RootPath = (Join-Path $backendRoot 'artifacts/uploads') } }
        [IO.File]::WriteAllText($configPath, ($settings | ConvertTo-Json -Depth 8))
        Write-Host 'MySQL application configuration saved locally. Previous configuration and database files were preserved.'
    }
    Write-Host "Local MySQL: 127.0.0.1:$Port / creditor_local. Data and generated credentials stay under ignored artifacts/mysql-local."
    if ($PassThru) { return $process }
} catch {
    if ($process -and -not $process.HasExited) {
        try {
            if (Confirm-ManagedServer) { & (Join-Path $MySqlBin 'mysqladmin.exe') "--defaults-file=$clientFile" --connect-timeout=3 shutdown }
        } catch { Write-Warning 'Graceful shutdown was unavailable for the instance started by this script.' }
        if (-not $process.HasExited) { $process.Kill(); [void]$process.WaitForExit(5000) }
    }
    throw
}
