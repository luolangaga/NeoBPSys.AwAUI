# Freeze and publish a review candidate from exact local source. No source tree deletion or overwrite.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^r[0-9]+$')][string]$Tag)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Split-Path -Parent $PSScriptRoot)).Path
$artifact=Join-Path $root "artifacts/aot-review-20261225-$Tag"
if(Test-Path -LiteralPath $artifact){throw "Candidate already exists: $artifact. Choose a new tag."}
$snapshot=Join-Path $root ('design/build-checkpoints/'+$Tag+'-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $snapshot|Out-Null
Set-Location $root
# Copy source and known module-local payloads only. Never mix previous publication trees into the compiler inputs.
foreach($dir in @('Core','Frontend','Ocr','UI','Announcements','Plugins','Tests')){
 $source=Join-Path $root $dir; $dest=Join-Path $snapshot $dir
 if(Test-Path -LiteralPath $source){robocopy $source $dest /E /XD 'artifacts' 'bin' 'obj' 'node_modules' 'dist' 'ModuleUiProof' /XF '*.pdb' '*.tsbuildinfo' '*.log' /NFL /NDL /NJH /NJS /NP /R:0 /W:0;if($LASTEXITCODE -gt 7){throw "Snapshot copy failed: $dir ($LASTEXITCODE)"}}
}
foreach($file in @('NeoBPSys.AwAUI.csproj','Program.cs','LICENSE','THIRD-PARTY-NOTICES.md','README.md','.gitignore')){Copy-Item -LiteralPath (Join-Path $root $file) -Destination $snapshot}
# Original GPL reference is pinned and read-only throughout migration. Link avoids duplicate game resources.
New-Item -ItemType Junction -Path (Join-Path $snapshot 'reference') -Target (Join-Path $root 'reference')|Out-Null
New-Item -ItemType Directory -Force (Join-Path $snapshot 'vendor/local-feed')|Out-Null
$feed='Luolan.AwA.FluentUI.0.1.0-preview.4-local.20261225.nupkg';Copy-Item -LiteralPath (Join-Path $root "vendor/local-feed/$feed") -Destination (Join-Path $snapshot 'vendor/local-feed')
$actualFeedHash=(Get-FileHash (Join-Path $snapshot "vendor/local-feed/$feed")).Hash
if($actualFeedHash -ne 'EC390CBF3E0F70EE3473DD7D0B51BAEF24D0734A548BC3DB5C7584A2DB11EF17'){throw 'Local FluentUI source package hash changed.'}
# Copy the exact verified WebRenderer distribution into the snapshot, never a mutable junction.
$webSrc=Join-Path $root 'Plugins/WebRenderer/artifacts/publish';$webDest=Join-Path $snapshot 'Plugins/WebRenderer/artifacts/publish';New-Item -ItemType Directory -Force $webDest|Out-Null
robocopy $webSrc $webDest /E /NFL /NDL /NJH /NJS /NP /R:0 /W:0;if($LASTEXITCODE -gt 7){throw 'WebRenderer snapshot copy failed.'}
git rev-parse HEAD|Set-Content (Join-Path $snapshot 'source-head.txt');git status --porcelain|Set-Content (Join-Path $snapshot 'source-status.txt');git -C (Join-Path $root 'reference') rev-parse HEAD|Set-Content (Join-Path $snapshot 'reference-head.txt')
$manifest=@(); foreach($dir in @('Core','Frontend','Ocr','UI','Announcements','Plugins','Tests','vendor')){Get-ChildItem -LiteralPath (Join-Path $snapshot $dir) -Recurse -File|ForEach-Object{$manifest+=[pscustomobject]@{Relative=$_.FullName.Substring($snapshot.Length+1);Length=$_.Length;SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash}}};foreach($file in @('NeoBPSys.AwAUI.csproj','Program.cs','LICENSE','THIRD-PARTY-NOTICES.md')){$p=Join-Path $snapshot $file;$manifest+=[pscustomobject]@{Relative=$file;Length=(Get-Item $p).Length;SHA256=(Get-FileHash $p).Hash}}
$manifest|ConvertTo-Json|Set-Content -Encoding utf8 (Join-Path $snapshot 'source-sha256.json')
$snapshot|Set-Content (Join-Path $root "design/$Tag-source-checkpoint.txt")
Write-Host "SNAPSHOT=$snapshot"
Set-Location $snapshot
$log=Join-Path $root "design/aot-review-$Tag.log"
dotnet publish NeoBPSys.AwAUI.csproj -c Release -r win-x64 -p:PublishAot=true -p:TrimmerSingleWarn=false -o $artifact > $log 2>&1
$code=$LASTEXITCODE;Get-Content $log -Tail 18;if($code -ne 0){exit $code};$il=@(Select-String -Path $log -Pattern 'warning IL|error IL').Count;Write-Host "IL_WARNINGS=$il";if($il -ne 0){throw 'Review candidate has IL trim/AOT warnings.'}
$exe=Join-Path $artifact 'NeoBPSys.AwAUI.exe';Write-Host "SIZE=$((Get-Item $exe).Length)";Write-Host "SHA256=$((Get-FileHash $exe).Hash)"
Set-Location $root
