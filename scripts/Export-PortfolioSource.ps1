# Creates a new review copy, including current uncommitted source. No Git metadata, index,
# history or remote is modified. The result still requires human/secret review before publishing.
[CmdletBinding()]
param([string]$Destination)
$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
if(-not $Destination){$Destination=Join-Path $projectRoot ('output/portfolio-source-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))}
$target=[IO.Path]::GetFullPath($Destination)
if(-not $target.StartsWith($projectRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Choose a new destination inside the Planner workspace.'}
if(Test-Path -LiteralPath $target){throw 'Destination already exists. Nothing is overwritten.'}
Push-Location $projectRoot
try {
    $candidates=@(& git -c core.quotepath=false ls-files --cached --others --exclude-standard)
    if($LASTEXITCODE -ne 0){throw 'Cannot enumerate the source repository.'}
    $files=@($candidates | Sort-Object -Unique | Where-Object {$_ -notmatch '(?i)(^|/)(bin|obj|\.git|\.vs|artifacts|tmp|output)/|\.(user|suo|pubxml|bak|bacpac|mdf|ldf|pfx|p12|pem|key|age|publish\.xml|private\.json|Local\.json|exe|dll|pdb|zip|tar\.gz|nupkg|dacpac)$|(^|/)(\.env(?:\..*)?|secrets\.json)$|^docs/.*\.(png|jpg|jpeg|webp|pdf|docx)$'})
    New-Item -ItemType Directory -Path $target | Out-Null
    foreach($relative in $files){
        $source=[IO.Path]::GetFullPath((Join-Path $projectRoot $relative))
        if(-not $source.StartsWith($projectRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'A source path leaves the project.'}
        if(-not(Test-Path -LiteralPath $source -PathType Leaf)){continue}
        if((Get-Item -LiteralPath $source).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Review symlink/reparse-point source separately.'}
        $destinationFile=Join-Path $target $relative
        New-Item -ItemType Directory -Path (Split-Path -Parent $destinationFile) -Force | Out-Null
        Copy-Item -LiteralPath $source -Destination $destinationFile
    }
    Write-Host "Prepared Planner-only source review copy: $target"
    Write-Host 'No Git history, IDE settings, database backups, credentials or documentation screenshots were intentionally copied.'
    Write-Host 'Review the complete file list and scan for secrets before initializing/publishing a dedicated repository.'
} finally {Pop-Location}
