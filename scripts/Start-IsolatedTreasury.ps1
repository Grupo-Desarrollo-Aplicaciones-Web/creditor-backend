$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$configuration = Join-Path $backendRoot 'src/Creditor.Api/appsettings.Local.json'
if (-not (Test-Path -LiteralPath $configuration)) {
    & (Join-Path $PSScriptRoot 'Initialize-Local.ps1')
    if (-not (Test-Path -LiteralPath $configuration)) { throw 'Local configuration initialization failed.' }
}
$directory = Join-Path $backendRoot 'artifacts/local'
New-Item -ItemType Directory -Path $directory -Force | Out-Null
$settings = @{
    'Database__Provider' = 'Sqlite'
    'Database__MigrateOnStartup' = 'true'
    'ConnectionStrings__Creditor' = ('Data Source=' + (Join-Path $directory 'treasury-v1.db') + ';Default Timeout=30;Foreign Keys=True')
    'Storage__RootPath' = (Join-Path $backendRoot 'artifacts/treasury-v1-uploads')
}
$previous = @{}
foreach ($name in $settings.Keys) {
    $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
    [Environment]::SetEnvironmentVariable($name, $settings[$name], 'Process')
}
Push-Location $backendRoot
try {
    Write-Output 'Using isolated treasury-v1.db; existing development databases and credentials are preserved.'
    Write-Output 'Register a new test business in Scalar at http://localhost:5188/scalar/v1. This does not connect to a bank.'
    dotnet run --project src/Creditor.Api --launch-profile http
    if ($LASTEXITCODE -ne 0) { throw 'The isolated development API exited with an error.' }
} finally {
    Pop-Location
    foreach ($name in $settings.Keys) { [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process') }
}
