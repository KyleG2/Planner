<#! Restores only an existing fictional app-test backup to a new restricted LocalDB fixture.
    This test never uses the production server or removes the database or files. #>
$ErrorActionPreference = 'Stop'
$server = '(localdb)\MSSQLLocalDB'
$database = 'Planner_Rehearsal_20261208_200001_CopyTest'
$root = Split-Path $PSScriptRoot -Parent
$backup = Join-Path $root 'tmp/production-permission-fixture-20261208-v1/fictional-app-copy.bak'
$target = Join-Path $root 'tmp/current-integrity-fixture-20261208-v1'
if (!(Test-Path -LiteralPath $backup -PathType Leaf)) { throw 'The fictional backup is missing.' }
if (Test-Path -LiteralPath $target) { throw 'The test directory already exists; retain and inspect it.' }
New-Item -ItemType Directory -Path $target | Out-Null
$backupSql = $backup.Replace("'", "''")
$header = & sqlcmd -S $server -E -b -h -1 -W -s '|' -Q "SET NOCOUNT ON; RESTORE VERIFYONLY FROM DISK=N'$backupSql' WITH CHECKSUM; RESTORE FILELISTONLY FROM DISK=N'$backupSql';"
if ($LASTEXITCODE -ne 0) { throw 'The fictional backup did not verify.' }
$entries = @($header | ForEach-Object { $fields = $_ -split '\|'; if ($fields.Count -gt 2 -and $fields[2].Trim() -in @('D','L')) { ,@($fields[0].Trim(),$fields[2].Trim()) } })
if ($entries.Count -ne 2) { throw 'Unexpected fictional database files.' }
$moves = foreach ($entry in $entries) {
    $logical = $entry[0].Replace("'", "''")
    $physical = (Join-Path $target ($database + $(if ($entry[1] -eq 'D') { '.mdf' } else { '.ldf' }))).Replace("'", "''")
    "MOVE N'$logical' TO N'$physical'"
}
$restore = "IF DB_ID(N'$database') IS NOT NULL THROW 51000,'Test database exists.',1; RESTORE DATABASE [$database] FROM DISK=N'$backupSql' WITH CHECKSUM,RECOVERY,RESTRICTED_USER," + ($moves -join ',') + ';'
& sqlcmd -S $server -E -b -Q $restore | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Fictional restore failed; retain its files.' }
$check = "IF (SELECT COUNT(*) FROM [Identity].[AspNetUsers])<>2 OR EXISTS (SELECT 1 FROM [Identity].[AspNetUsers] WHERE Id NOT IN ('11111111-1111-4111-8111-111111111111','22222222-2222-4222-8222-222222222222')) THROW 51000,'Unexpected fixture accounts.',1;"
& sqlcmd -S $server -E -b -d $database -Q $check | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The restored fixture was not the expected fictional database.' }
$env:PLANNER_ADMIN_CONNECTION='Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true'
$inventory = & dotnet (Join-Path $root 'tools/Planner.RehearsalIntegrity/bin/Debug/net10.0/Planner.RehearsalIntegrity.dll') $database --current-inventory
if ($LASTEXITCODE -ne 0) { throw 'Current-schema integrity check failed.' }
$result = $inventory | ConvertFrom-Json
if ($null -eq $result.'Identity.AspNetUsers' -or $null -eq $result.'Planning.Routines') { throw 'The current inventory is incomplete.' }
Write-Output 'The fictional upgraded restore passed CHECKDB, owner-policy checks and inventory. The fixture was retained.'
