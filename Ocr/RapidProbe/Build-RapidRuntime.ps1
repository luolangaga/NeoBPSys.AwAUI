# Windows x64 .NET 10 Native AOT; build only this module. Original/reference files are never modified.
[CmdletBinding()]
param([switch]$SkipRestore)
$ErrorActionPreference = 'Stop'
$probe = $PSScriptRoot
$ocr = Split-Path -Parent $probe
$stage = Join-Path $ocr 'obj\rapid-payload-native'
$runtime = Join-Path $ocr 'Runtime\rapid'
$project = Join-Path $probe 'NeoBPSys.Ocr.RapidProbe.csproj'
$manifest = Get-Content -Raw -LiteralPath (Join-Path $probe 'runtime-manifest.json') | ConvertFrom-Json
if (-not $SkipRestore) {
  & dotnet restore $project -r win-x64 --locked-mode
  if ($LASTEXITCODE -ne 0) { throw 'RapidOCR locked package restore failed.' }
}
& dotnet publish $project -c Release -r win-x64 -p:PublishAot=true --no-restore -o $stage
if ($LASTEXITCODE -ne 0) { throw 'RapidOCR native publishing failed.' }
# Validate all staged artifacts before touching the current module output.
foreach ($asset in $manifest.winX64Payload) {
  $src = Join-Path $stage $asset.path
  if (!(Test-Path -LiteralPath $src -PathType Leaf)) { throw "RapidOCR missing payload: $($asset.path)" }
  if ((Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash -ne $asset.sha256) { throw "RapidOCR payload SHA256 mismatch: $($asset.path)" }
}
$exe = Join-Path $stage 'NeoBPSys.Ocr.RapidProbe.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Missing linked Native AOT executable.' }
foreach ($asset in $manifest.winX64Payload) {
  $dst = Join-Path $runtime $asset.path
  New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
  Copy-Item -LiteralPath (Join-Path $stage $asset.path) -Destination $dst -Force
}
# License files in Runtime/rapid are source-controlled; never replace them with unknown release files.
Copy-Item -LiteralPath $exe -Destination (Join-Path $runtime 'NeoBPSys.Ocr.RapidProbe.exe') -Force
Get-FileHash -LiteralPath (Join-Path $runtime 'NeoBPSys.Ocr.RapidProbe.exe') -Algorithm SHA256
Write-Output 'RapidOCR native CPU payload validated and staged. No PDBs, import libraries or GPU dependencies copied.'