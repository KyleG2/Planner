param(
    [Parameter(Mandatory=$true)][string]$Username,
    [string]$Server='(localdb)\MSSQLLocalDB',
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Database='PlannerDb'
)
$ErrorActionPreference='Stop'
$plannerDirectory=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$databaseDirectory=Split-Path $PSScriptRoot -Parent
$project=Join-Path $plannerDirectory 'Planner.Accounts/Planner.Accounts.csproj'
& dotnet build $project
if($LASTEXITCODE-ne 0){throw 'Account tool build failed. No database changes were made.'}
$backupDirectory=Join-Path $databaseDirectory 'bin'
New-Item -ItemType Directory -Path $backupDirectory -Force | Out-Null
$backupPath=Join-Path $backupDirectory ($Database+'-before-accounts-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[guid]::NewGuid().ToString('N')+'.bak')
$sqlPath=$backupPath.Replace("'","''")
& sqlcmd -S $Server -d master -E -b -Q "BACKUP DATABASE [$Database] TO DISK=N'$sqlPath' WITH COPY_ONLY, CHECKSUM; RESTORE VERIFYONLY FROM DISK=N'$sqlPath' WITH CHECKSUM;"
if($LASTEXITCODE-ne 0){throw 'Backup verification failed. No account migration was applied.'}
Write-Host "Verified backup: $backupPath"
& (Join-Path $PSScriptRoot 'UpgradeAccounts.ps1') -Server $Server -Database $Database
$previousConnection=$env:PLANNER_ADMIN_CONNECTION
try {
    $env:PLANNER_ADMIN_CONNECTION="Server=$Server;Database=$Database;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
    $tool=Join-Path $plannerDirectory 'Planner.Accounts/bin/Debug/net10.0/Planner.Accounts.dll'
    & dotnet $tool init
    if($LASTEXITCODE-ne 0){throw 'Identity initialization failed.'}
    & dotnet $tool create $Username --claim-existing
    if($LASTEXITCODE-ne 0){throw 'Account creation did not complete. Retry the account create command; do not rerun setup with a different username if the initial account already exists.'}
    Write-Host 'Your account owns the existing planner data. Start the API and website, then sign in.'
} finally { $env:PLANNER_ADMIN_CONNECTION=$previousConnection }
