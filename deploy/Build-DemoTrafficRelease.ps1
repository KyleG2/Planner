param([string]$ReleaseId = 'planner-demo-traffic-20261208-review1')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Use PowerShell 7 for the reviewed schema fingerprint.' }
if ($ReleaseId -notmatch '^planner-demo-[A-Za-z0-9-]{1,64}$') { throw 'Invalid release ID.' }
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$source = Join-Path $PSScriptRoot 'artifacts/planner-demo-feedback-20261207-review4'
$sourceManifest = Join-Path $source 'release.json'
$expectedManifest = 'b3acd117dbbb3d30aa36cfaf379816f56acf6333ed20d57e2459ddef52c65946'
$expectedSchema = 'c25f054f5571261bc6753a01e37e3398115170c30f3ee60dc60f399c3391d5c1'
if ((Get-FileHash -LiteralPath $sourceManifest -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expectedManifest) { throw 'The accepted source manifest changed.' }
$old = Get-Content -LiteralPath $sourceManifest -Raw | ConvertFrom-Json -AsHashtable
if ($old.schema -ne $expectedSchema -or (& (Join-Path $PSScriptRoot 'Get-DemoSchemaFingerprint.ps1') -ProjectRoot $root).Trim() -ne $expectedSchema) { throw 'The reviewed schema fingerprint changed.' }
$actual = @{}
foreach ($item in Get-ChildItem -LiteralPath $source -Recurse -Force) {
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'The accepted source contains a link.' }
    if (!$item.PSIsContainer -and $item.FullName -ne $sourceManifest) {
        $relative = [IO.Path]::GetRelativePath($source, $item.FullName).Replace('\','/')
        $actual[$relative] = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}
if ($actual.Count -ne $old.files.Count) { throw 'The accepted source file count changed.' }
foreach ($key in $old.files.Keys) { if (!$actual.ContainsKey($key) -or $actual[$key] -ne $old.files[$key]) { throw 'The accepted source files changed.' } }
$release = Join-Path $PSScriptRoot "artifacts/$ReleaseId"
$staging = Join-Path $root "tmp/$ReleaseId-publish-input"
$archive = Join-Path $PSScriptRoot "artifacts/$ReleaseId.tar.gz"
foreach ($path in @($release,$staging,$archive)) { if (Test-Path -LiteralPath $path) { throw 'A release output already exists.' } }
New-Item -ItemType Directory -Path $release,$staging | Out-Null
& dotnet publish (Join-Path $root 'Planner App/Planner App.csproj') --configuration Release --no-self-contained --no-restore -p:UseAppHost=false -p:UseSharedCompilation=false -m:1 /nr:false --output $staging --nologo
if ($LASTEXITCODE -ne 0) { throw 'Website publishing failed; retain the incomplete output.' }
foreach ($item in Get-ChildItem -LiteralPath $source -Force | Where-Object { $_.Name -notin @('web','release.json') }) {
    Copy-Item -LiteralPath $item.FullName -Destination $release -Recurse
}
$web = Join-Path $release 'web'; New-Item -ItemType Directory -Path $web | Out-Null
foreach ($file in Get-ChildItem -LiteralPath $staging -Recurse -File -Force) {
    if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'The published website contains a link.' }
    if ($file.Name -like 'appsettings*.json') { continue }
    if ($file.Name -match '(?i)\.(bak|bacpac|pfx|p12|pem|key|user|private\.json)$') { throw 'A private file was found in the website output.' }
    $relative = [IO.Path]::GetRelativePath($staging, $file.FullName)
    $target = [IO.Path]::GetFullPath((Join-Path $web $relative))
    if (!$target.StartsWith($web+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'A published path escapes the release.' }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    Copy-Item -LiteralPath $file.FullName -Destination $target
}
[IO.File]::WriteAllText((Join-Path $web 'appsettings.json'),'{"Logging":{"LogLevel":{"Default":"Information","Microsoft.AspNetCore":"Warning"}},"AllowedHosts":"localhost"}',[Text.UTF8Encoding]::new($false))
$files = [ordered]@{}
foreach ($file in Get-ChildItem -LiteralPath $release -Recurse -File | Sort-Object FullName) {
    $files[[IO.Path]::GetRelativePath($release,$file.FullName).Replace('\','/')] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$manifest = @{release=$ReleaseId;runtime=$old.runtime;target=$old.target;schema=$expectedSchema;dacpac=$old.dacpac;baseRelease=$old.release;files=$files} | ConvertTo-Json -Depth 6
[IO.File]::WriteAllText((Join-Path $release 'release.json'),$manifest,[Text.UTF8Encoding]::new($false))
& tar -czf $archive -C (Split-Path -Parent $release) $ReleaseId
if ($LASTEXITCODE -ne 0) { throw 'Archive creation failed; retain the incomplete outputs.' }
Write-Host "Release: $archive"
Write-Host ('SHA256: ' + (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant())
Write-Host ('Schema: ' + $expectedSchema)
