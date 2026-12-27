param([string]$ReleaseId = ('planner-' + (Get-Date -Format 'yyyyMMdd-HHmmss')))
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Build releases with PowerShell 7 so the reviewed schema fingerprint is reproducible.' }
if ($ReleaseId -notmatch '^planner-[A-Za-z0-9-]{1,64}$') { throw 'Use a release name beginning planner- and containing only letters, numbers and hyphens.' }
$plannerRoot = Split-Path $PSScriptRoot -Parent
$outputRoot = Join-Path $PSScriptRoot 'artifacts'
$release = Join-Path $outputRoot $ReleaseId
if (Test-Path -LiteralPath $release) { throw 'This release directory already exists. Choose a new release name.' }
$publishRoot = Join-Path $plannerRoot "tmp/$ReleaseId-publish-input"
if (Test-Path -LiteralPath $publishRoot) { throw 'This publish input directory already exists. Choose a new release name.' }
New-Item -ItemType Directory -Path $release -Force | Out-Null
New-Item -ItemType Directory -Path $publishRoot -Force | Out-Null
$projects = [ordered]@{ web='Planner App/Planner App.csproj'; api='Planner.Api/Planner.Api.csproj'; accounts='Planner.Accounts/Planner.Accounts.csproj'; maintenance='Planner.Deployment/Planner.Deployment.csproj'; 'retained-restore'='tools/Planner.RehearsalRestore/Planner.RehearsalRestore.csproj'; 'retained-integrity'='tools/Planner.RehearsalIntegrity/Planner.RehearsalIntegrity.csproj' }
foreach ($name in $projects.Keys) {
    $published = Join-Path $publishRoot $name
    $destination = Join-Path $release $name
    & dotnet publish (Join-Path $plannerRoot $projects[$name]) --configuration Release --no-self-contained -p:UseAppHost=false -m:1 /nr:false --output $published --nologo
    if ($LASTEXITCODE -ne 0) { throw "Publishing $name failed. This incomplete release must not be installed." }
    New-Item -ItemType Directory -Path $destination | Out-Null
    foreach ($file in Get-ChildItem -LiteralPath $published -Recurse -File -Force) {
        if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'The published input contains a link.' }
        if ($file.Name -like 'appsettings*.json') { continue }
        if ($file.Name -match '(?i)\.(bak|bacpac|pfx|p12|pem|key|user|private\.json)$') { throw 'A private file was found in publish output.' }
        $relative = [IO.Path]::GetRelativePath($published, $file.FullName)
        $target = [IO.Path]::GetFullPath((Join-Path $destination $relative))
        if (-not $target.StartsWith($destination + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'A published file escapes its destination.' }
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
    if ($name -in @('web','api')) {
        [IO.File]::WriteAllText((Join-Path $release "$name/appsettings.json"), '{"Logging":{"LogLevel":{"Default":"Information","Microsoft.AspNetCore":"Warning"}},"AllowedHosts":"localhost"}', [Text.UTF8Encoding]::new($false))
    }
}
$operations = Join-Path $release 'ops'
New-Item -ItemType Directory -Path $operations | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'maintenance.caddy') -Destination $operations
& (Join-Path $PSScriptRoot '../PlannerDb/Scripts/BuildPlanManagementUpgrade.ps1') -OutputPath (Join-Path $operations 'plan-management.sql')
if ((Get-FileHash -LiteralPath (Join-Path $operations 'plan-management.sql')).Hash -ne '70a386fe6c777731611b862fa8b7bbea9a1102ea7d32f597feb00e4b67e2a2f6') {
    throw 'Review the updated plan migration before packaging.'
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'planner_server.py') -Destination $operations
foreach ($helper in @('retained_preupgrade.py','retained_archive.py','retained_backup_finish.py','retained_backup_verify.py')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $helper) -Destination $operations
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'rehearsal/run_copy_rehearsal.py') -Destination $operations
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'systemd') -Destination $operations -Recurse
Copy-Item -LiteralPath (Join-Path $plannerRoot 'PlannerDb/Migrations') -Destination $operations -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination (Join-Path $release 'DEPLOYMENT.md')
Copy-Item -LiteralPath (Join-Path $plannerRoot 'docs/Day-plan-2026-10-11.md') -Destination (Join-Path $release 'RELEASE-NOTES.md')
Copy-Item -LiteralPath (Join-Path $plannerRoot 'docs/UI-refinements-2026-10-11.md') -Destination $release
# Historical review images are optional and intentionally omitted from portfolio exports.
foreach($image in @('habit-grid-phone.png','day-plan-phone.jpg','day-plan-desktop.jpg')){
    $sourceImage=Join-Path $plannerRoot ('docs/'+$image)
    if(Test-Path -LiteralPath $sourceImage -PathType Leaf){Copy-Item -LiteralPath $sourceImage -Destination $release}
}
# Use the same reviewed, normalized schema fingerprint as the demo release.
$schemaHash = (& (Join-Path $PSScriptRoot 'Get-DemoSchemaFingerprint.ps1') -ProjectRoot $plannerRoot).Trim()
$files = [ordered]@{}
Get-ChildItem -LiteralPath $release -Recurse -File | Sort-Object FullName | ForEach-Object {
    $files[$_.FullName.Substring($release.Length + 1).Replace('\','/')] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$manifest = @{ release=$ReleaseId; schema=$schemaHash; target='ubuntu-24.04-x64'; runtime='aspnetcore-10.0'; files=$files } | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $release 'release.json'), $manifest, [Text.UTF8Encoding]::new($false))
$archive = Join-Path $outputRoot "$ReleaseId.tar.gz"
& tar -czf $archive -C $outputRoot $ReleaseId
if ($LASTEXITCODE -ne 0) { throw 'Archive creation failed.' }
Write-Host "Release: $archive"
Write-Host ('SHA256: ' + (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant())
Write-Host 'This contains program files only. Export your database separately, with Export-Database.ps1.'
