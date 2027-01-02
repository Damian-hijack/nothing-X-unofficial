param(
  [switch]$SkipTests,
  [string]$Version = "1.3.8"
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Dist = Join-Path $Root "dist\windows"
New-Item -ItemType Directory -Force -Path $Dist | Out-Null

if (-not $SkipTests) {
  Write-Host "Running NothingX.Core unit tests..." -ForegroundColor Cyan
  dotnet test (Join-Path $Root "src\NothingX.Tests\NothingX.Tests.csproj") -c Release
}

$AppProj = Join-Path $Root "src\NothingX.App\NothingX.App.csproj"
$SetupProj = Join-Path $Root "src\NothingX.Setup\NothingX.Setup.csproj"
$IconFile = Join-Path $Root "src\NothingX.App\Assets\app.ico"
$NsiScript = Join-Path $Root "packaging\installer\NothingX.nsi"
$VersionQuad = "$Version.0"
$ArtifactFiles = @()

Write-Host "Publishing self-contained Windows x64 Portable EXE..." -ForegroundColor Cyan
$OutSelf = Join-Path $Dist "portable"
if (Test-Path $OutSelf) { Remove-Item -Recurse -Force $OutSelf }

dotnet publish $AppProj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:Version=$Version `
  -o $OutSelf

$PortableExe = Join-Path $Dist "NothingX-Portable-win-x64.exe"
$PortableZip = Join-Path $Dist "NothingX-Portable-win-x64.zip"
Copy-Item (Join-Path $OutSelf "NothingX.exe") $PortableExe -Force
Set-Content -Path (Join-Path $OutSelf "portable.mode") -Value "portable"
Compress-Archive -Path (Join-Path $OutSelf "NothingX.exe"), (Join-Path $OutSelf "portable.mode") -DestinationPath $PortableZip -Force
$ArtifactFiles += $PortableExe, $PortableZip

Write-Host "Publishing framework-dependent Lite Windows x64 EXE..." -ForegroundColor Cyan
$OutLite = Join-Path $Dist "portable-fd"
if (Test-Path $OutLite) { Remove-Item -Recurse -Force $OutLite }

dotnet publish $AppProj `
  -c Release `
  -r win-x64 `
  --no-self-contained `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:Version=$Version `
  -o $OutLite

$LiteZip = Join-Path $Dist "NothingX-Portable-win-x64-lite.zip"
Set-Content -Path (Join-Path $OutLite "portable.mode") -Value "portable"
Compress-Archive -Path (Join-Path $OutLite "NothingX.exe"), (Join-Path $OutLite "portable.mode") -DestinationPath $LiteZip -Force
$ArtifactFiles += $LiteZip

$Makensis = Get-Command makensis -ErrorAction SilentlyContinue
if ($Makensis) {
  Write-Host "Staging shared self-contained Full Setup payload (Concept 02 WPF UI)..." -ForegroundColor Cyan
  $StageFull = Join-Path $Dist "setup-stage-full"
  $StageUiFull = Join-Path $Dist "setup-ui-full"
  if (Test-Path $StageFull) { Remove-Item -Recurse -Force $StageFull }
  if (Test-Path $StageUiFull) { Remove-Item -Recurse -Force $StageUiFull }

  dotnet publish $AppProj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:Version=$Version `
    -o $StageFull

  dotnet publish $SetupProj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:Version=$Version `
    -o $StageUiFull

  # Merge NothingX.Setup host & deps into the shared .NET 10 runtime folder (zero duplicate runtime bloat).
  Copy-Item (Join-Path $StageUiFull "*") $StageFull -Recurse -Force
  Get-ChildItem $StageFull -Include *.pdb,*.xml -Recurse | Remove-Item -Force

  Write-Host "Packaging NothingX-Setup-win-x64.exe (self-contained)..." -ForegroundColor Cyan
  $SetupExe = Join-Path $Dist "NothingX-Setup-win-x64.exe"
  & $Makensis.Source `
    "-DAPP_VERSION=$Version" `
    "-DAPP_VERSION_QUAD=$VersionQuad" `
    "-DPAYLOAD_DIR=$StageFull" `
    "-DICON_FILE=$IconFile" `
    "-DOUT_FILE=$SetupExe" `
    "-DVARIANT_DESC=Standalone Installer" `
    "-DSETUP_MODE=full" `
    "-DCHECK_DOTNET=0" `
    $NsiScript
  $ArtifactFiles += $SetupExe

  Write-Host "Staging Lite Setup payload (Concept 02 WPF UI, .NET 10 Runtime)..." -ForegroundColor Cyan
  $StageLite = Join-Path $Dist "setup-stage-lite"
  if (Test-Path $StageLite) { Remove-Item -Recurse -Force $StageLite }

  dotnet publish $SetupProj `
    -c Release `
    -r win-x64 `
    --no-self-contained `
    -p:PublishSingleFile=false `
    -p:Version=$Version `
    -o $StageLite

  Copy-Item (Join-Path $OutLite "NothingX.exe") (Join-Path $StageLite "NothingX.exe") -Force
  Get-ChildItem $StageLite -Include *.pdb,*.xml -Recurse | Remove-Item -Force

  Write-Host "Packaging NothingX-Setup-win-x64-lite.exe..." -ForegroundColor Cyan
  $SetupLiteExe = Join-Path $Dist "NothingX-Setup-win-x64-lite.exe"
  & $Makensis.Source `
    "-DAPP_VERSION=$Version" `
    "-DAPP_VERSION_QUAD=$VersionQuad" `
    "-DPAYLOAD_DIR=$StageLite" `
    "-DICON_FILE=$IconFile" `
    "-DOUT_FILE=$SetupLiteExe" `
    "-DVARIANT_DESC=Lite Installer (.NET 10 Runtime)" `
    "-DSETUP_MODE=lite" `
    "-DCHECK_DOTNET=1" `
    $NsiScript
  $ArtifactFiles += $SetupLiteExe
} else {
  Write-Warning "makensis not found — skipping installer EXEs. Install NSIS to build NothingX-Setup-win-x64.exe."
}

Get-FileHash $ArtifactFiles -Algorithm SHA256 |
  ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path -Leaf $_.Path)" } |
  Set-Content (Join-Path $Dist "SHA256SUMS.txt")

Write-Host "Done! Artifacts written to $Dist" -ForegroundColor Green
