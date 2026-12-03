# Opt-in persisted acceptance against a new synthetic database. Retains the database for review;
# never imports a personal backup, replaces an existing database or opens a public endpoint.
[CmdletBinding()]
param(
    [ValidatePattern('^(?:\(localdb\)\\[A-Za-z0-9_]+|localhost(?:\\[A-Za-z0-9_]+)?|\.\\[A-Za-z0-9_]+|\.)$')]
    [string]$Server='(localdb)\MSSQLLocalDB',
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,53}_DemoTest$')]
    [string]$Database=('Planner_Acceptance_'+(Get-Date -Format 'yyyyMMdd_HHmmss')+'_DemoTest'),
    [string]$MSBuild='C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe',
    [string]$SqlPackage='C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\Microsoft\SQLDB\DAC\SqlPackage.exe'
)
$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
Write-Host "Preparing fresh acceptance database: $Database on $Server"
& (Join-Path $PSScriptRoot 'Prepare-DemoReview.ps1') -Server $Server -Database $Database -MSBuild $MSBuild -SqlPackage $SqlPackage
& dotnet build (Join-Path $projectRoot 'Tests\DemoSessionsSql\DemoSessionsSql.csproj') -m:1 --verbosity quiet
if($LASTEXITCODE -ne 0){throw "Acceptance build failed. $Database is retained for inspection."}
$previousConnection=$env:PLANNER_DEMO_TEST_CONNECTION
try {
    $env:PLANNER_DEMO_TEST_CONNECTION="Server=$Server;Database=$Database;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
    & dotnet (Join-Path $projectRoot 'Tests\DemoSessionsSql\bin\Debug\net10.0\DemoSessionsSql.dll')
    if($LASTEXITCODE -ne 0){throw "Persisted acceptance failed. $Database is retained for inspection; do not publish yet."}
} finally { $env:PLANNER_DEMO_TEST_CONNECTION=$previousConnection }
Write-Host "Persisted acceptance passed. Synthetic fixtures remain in $Database for inspection. No public release was made."
