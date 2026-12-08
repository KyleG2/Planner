$ErrorActionPreference = 'Stop'
$server = '(localdb)\PlannerRehearsalFixture_20261208'
$sourceDb = 'Planner_Rehearsal_20261208_170000_AppTest'
$targetDb = 'Planner_Rehearsal_20261208_190000_AppTest'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$directory = Join-Path $root 'tmp/production-permission-fixture-20261208-v1'
if (Test-Path -LiteralPath $directory) { throw 'The fictional fixture directory already exists.' }
New-Item -ItemType Directory -Path $directory | Out-Null
$backup = (Join-Path $directory 'fictional-app-copy.bak').Replace("'", "''")
$verifySource = @"
SET NOCOUNT ON;
USE [$sourceDb];
IF (SELECT COUNT(*) FROM [Identity].[AspNetUsers])<>2 OR EXISTS
   (SELECT 1 FROM [Identity].[AspNetUsers] WHERE Id NOT IN
       ('11111111-1111-4111-8111-111111111111','22222222-2222-4222-8222-222222222222'))
    THROW 51000,'Fictional source accounts do not match.',1;
IF (SELECT user_access_desc FROM sys.databases WHERE database_id=DB_ID())<>N'RESTRICTED_USER'
    THROW 51000,'Fictional source is not restricted.',1;
BACKUP DATABASE [$sourceDb] TO DISK=N'$backup' WITH COPY_ONLY,CHECKSUM,NOINIT,STOP_ON_ERROR;
RESTORE VERIFYONLY FROM DISK=N'$backup' WITH CHECKSUM;
"@
& sqlcmd -S $server -E -b -Q $verifySource | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Fictional source backup failed.' }
$header = & sqlcmd -S $server -E -b -h -1 -W -s '|' -Q "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK=N'$backup';"
if ($LASTEXITCODE -ne 0) { throw 'Fictional backup file list failed.' }
$entries = @($header | ForEach-Object { $fields=$_ -split '\|'; if ($fields.Count -gt 2 -and $fields[2].Trim() -in @('D','L')) { ,@($fields[0].Trim(),$fields[2].Trim()) } })
if ($entries.Count -ne 2 -or @($entries | Where-Object { $_[1] -eq 'D' }).Count -ne 1 -or @($entries | Where-Object { $_[1] -eq 'L' }).Count -ne 1) { throw 'Unexpected fictional backup file list.' }
$moves = foreach ($entry in $entries) {
    $logical=$entry[0].Replace("'", "''")
    $physical=(Join-Path $directory ($targetDb + '.' + $(if ($entry[1] -eq 'D') { 'mdf' } else { 'ldf' }))).Replace("'", "''")
    "MOVE N'$logical' TO N'$physical'"
}
$restore="IF DB_ID(N'$targetDb') IS NOT NULL THROW 51000,'Fictional target already exists.',1; RESTORE DATABASE [$targetDb] FROM DISK=N'$backup' WITH CHECKSUM,RECOVERY,RESTRICTED_USER," + ($moves -join ',') + ';'
& sqlcmd -S $server -E -b -Q $restore | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Fictional permission fixture restore failed.' }
Write-Output 'A separate restricted fictional app fixture and checksum-verified backup were retained.'
