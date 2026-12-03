param([string]$Server='(localdb)\MSSQLLocalDB', [ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,63}$')][string]$Database='PlannerDb')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
& dotnet build (Join-Path $root 'Planner.Deployment/Planner.Deployment.csproj') --nologo
if ($LASTEXITCODE -ne 0) { throw 'Could not build the backup utility.' }
$output = Join-Path $PSScriptRoot 'artifacts'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$path = Join-Path $output ($Database + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8) + '.bak')
$oldConnection=$env:PLANNER_ADMIN_CONNECTION; $oldDatabase=$env:PLANNER_DATABASE
try {
    $env:PLANNER_ADMIN_CONNECTION="Server=$Server;Database=master;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
    $env:PLANNER_DATABASE=$Database
    $tool=Join-Path $root 'Planner.Deployment/bin/Debug/net10.0/Planner.Deployment.dll'
    & dotnet $tool check
    if ($LASTEXITCODE -ne 0) { throw 'Database is not ready for deployment. Complete the account upgrade first.' }
    & dotnet $tool backup $path
    if ($LASTEXITCODE -ne 0) { throw 'Backup/verification failed.' }
    $inventory = & dotnet $tool inventory
    if ($LASTEXITCODE -ne 0) { throw 'Could not record database row counts.' }
    [IO.File]::WriteAllText(($path+'.inventory.json'), ($inventory -join "`n"), [Text.UTF8Encoding]::new($false))
    Write-Host "Verified database backup: $path"
    Write-Host ('SHA256: ' + (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant())
    Write-Host 'This backup contains private data. Transfer it over SSH/Tailscale, keep a safe copy, and remove the staging copy after checking the move.'
} finally { $env:PLANNER_ADMIN_CONNECTION=$oldConnection; $env:PLANNER_DATABASE=$oldDatabase }
