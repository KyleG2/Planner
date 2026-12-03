# Builds a new local demo database, or explicitly updates its schema with -UpdateExisting.
# Never restores private data, replaces a database, edits normal configuration or publishes a site.
[CmdletBinding()]
param(
    [ValidatePattern('^(?:\(localdb\)\\[A-Za-z0-9_]+|localhost(?:\\[A-Za-z0-9_]+)?|\.\\[A-Za-z0-9_]+|\.)$')]
    [string]$Server='(localdb)\MSSQLLocalDB',
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,53}_Demo(?:Test)?$')]
    [string]$Database='Planner_Demo',
    [switch]$UpdateExisting,
    [string]$MSBuild='C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe',
    [string]$SqlPackage='C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\Microsoft\SQLDB\DAC\SqlPackage.exe'
)
$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
foreach($tool in @($MSBuild,$SqlPackage)) { if(-not(Test-Path -LiteralPath $tool -PathType Leaf)){throw "Tool not found: $tool"} }
$sqlcmd=(Get-Command sqlcmd -ErrorAction Stop).Source
& $MSBuild (Join-Path $projectRoot 'PlannerDb\PlannerDb.sqlproj') /m:1 /nologo /verbosity:minimal
if($LASTEXITCODE -ne 0){throw 'Database build failed; no database was created.'}
& dotnet build (Join-Path $projectRoot 'Planner.Accounts\Planner.Accounts.csproj') -m:1 --verbosity quiet
if($LASTEXITCODE -ne 0){throw 'Account tool build failed; no database was created.'}
# Name is constrained to identifiers above. The existence check and CREATE are in the same batch;
# a concurrent creator makes CREATE fail, never publish over their database.
if($UpdateExisting){
    & $sqlcmd -S $Server -d $Database -E -C -b -l 5 -Q "IF OBJECT_ID(N'PlanningInternal.DemoSessions',N'U') IS NULL THROW 51800,'Only an existing demo schema may be updated.',1;"
    if($LASTEXITCODE -ne 0){throw 'The target is not an existing demo database. No publish was attempted.'}
}else{
    & $sqlcmd -S $Server -E -C -b -l 5 -Q "IF DB_ID(N'$Database') IS NOT NULL THROW 51800,'The demo database already exists. Use -UpdateExisting to update its schema.',1; CREATE DATABASE [$Database];"
    if($LASTEXITCODE -ne 0){throw 'A new demo database could not be created. The normal planner was not changed.'}
}
$demoConnection="Server=$Server;Database=$Database;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
& $SqlPackage /Action:Publish "/SourceFile:$(Join-Path $projectRoot 'PlannerDb\bin\Debug\PlannerDb.dacpac')" "/TargetConnectionString:$demoConnection" /p:BlockOnPossibleDataLoss=True /p:DropObjectsNotInSource=False
if($LASTEXITCODE -ne 0){throw 'Demo schema publish failed. The new database is retained for inspection; do not use it yet.'}
$previousAdminConnection=$env:PLANNER_ADMIN_CONNECTION
try {
    $env:PLANNER_ADMIN_CONNECTION=$demoConnection
    & dotnet (Join-Path $projectRoot 'Planner.Accounts\bin\Debug\net10.0\Planner.Accounts.dll') init
    if($LASTEXITCODE -ne 0){throw 'Identity schema setup failed. Do not use this demo database yet.'}
} finally { $env:PLANNER_ADMIN_CONNECTION=$previousAdminConnection }
Write-Host "Demo schema ready in $Database. Read docs/Demo-samples-and-lifecycle-2026-12-02.md for review and launch instructions."
