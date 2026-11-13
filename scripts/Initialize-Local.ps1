param([ValidateSet('MySql', 'Sqlite', 'Postgres')][string]$Provider = 'MySql')
$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$configurationPath = Join-Path $backendRoot 'src/Creditor.Api/appsettings.Local.json'
if (Test-Path -LiteralPath $configurationPath) {
    Write-Output 'Local configuration already exists; it was preserved.'
    exit 0
}
$keyBytes = New-Object byte[] 64
$random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $random.GetBytes($keyBytes) } finally { $random.Dispose() }
$signingKey = [Convert]::ToBase64String($keyBytes)
if ($Provider -eq 'Sqlite') {
    $dataDirectory = Join-Path $backendRoot 'artifacts/local'
    New-Item -ItemType Directory -Path $dataDirectory -Force | Out-Null
    $connection = 'Data Source=' + (Join-Path $dataDirectory 'creditor.db') + ';Default Timeout=30;Foreign Keys=True'
} elseif ($Provider -eq 'MySql') {
    $connection = 'Server=127.0.0.1;Port=3306;Database=creditor;User ID=creditor'
    Write-Output 'Provide the MySQL password through ConnectionStrings__Creditor or an ignored local configuration.'
} else {
    $connection = 'Host=localhost;Port=5432;Database=creditor;Username=creditor'
    Write-Output 'Provide the PostgreSQL password through ConnectionStrings__Creditor or an ignored local configuration.'
}
$configuration = @{
    Database = @{ Provider = $Provider; MigrateOnStartup = $true }
    ConnectionStrings = @{ Creditor = $connection }
    Jwt = @{ SigningKey = $signingKey }
    Storage = @{ RootPath = (Join-Path $backendRoot 'artifacts/uploads') }
}
$json = $configuration | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($configurationPath, $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Output "Created ignored local configuration for $Provider. Signing material was not printed."
Write-Output 'Run: dotnet run --project src/Creditor.Api --launch-profile http'
