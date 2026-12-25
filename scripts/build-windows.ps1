param(
  [switch]$SkipTests,
  [string]$Version = "1.2.0"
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
  Write-Host "Building NSIS Standalone Installer (self-contained)..." -ForegroundColor Cyan
  $SetupExe = Join-Path $Dist "NothingX-Setup-win-x64.exe"
  $SelfKb = [int][Math]::Ceiling((Get-Item (Join-Path $OutSelf "NothingX.exe")).Length / 1024)
  & $Makensis.Source `
    "-DAPP_VERSION=$Version" `
    "-DAPP_VERSION_QUAD=$VersionQuad" `
    "-DSOURCE_EXE=$(Join-Path $OutSelf 'NothingX.exe')" `
    "-DICON_FILE=$IconFile" `
    "-DOUT_FILE=$SetupExe" `
    "-DVARIANT_DESC=Standalone Installer" `
    "-DESTIMATED_SIZE_KB=$SelfKb" `
    "-DCHECK_DOTNET=0" `
    $NsiScript
  $ArtifactFiles += $SetupExe

  Write-Host "Building NSIS Lite Installer (requires .NET 10 Desktop Runtime)..." -ForegroundColor Cyan
  $SetupLiteExe = Join-Path $Dist "NothingX-Setup-win-x64-lite.exe"
  $LiteKb = [int][Math]::Ceiling((Get-Item (Join-Path $OutLite "NothingX.exe")).Length / 1024)
  & $Makensis.Source `
    "-DAPP_VERSION=$Version" `
    "-DAPP_VERSION_QUAD=$VersionQuad" `
    "-DSOURCE_EXE=$(Join-Path $OutLite 'NothingX.exe')" `
    "-DICON_FILE=$IconFile" `
    "-DOUT_FILE=$SetupLiteExe" `
    "-DVARIANT_DESC=Lite Installer (.NET 10 Runtime)" `
    "-DESTIMATED_SIZE_KB=$LiteKb" `
    "-DCHECK_DOTNET=1" `
    $NsiScript
  $ArtifactFiles += $SetupLiteExe
} else {
  Write-Warning "makensis not found — skipping NSIS installer EXEs. Install NSIS to build NothingX-Setup-win-x64.exe."
}

Get-FileHash $ArtifactFiles -Algorithm SHA256 |
  ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path -Leaf $_.Path)" } |
  Set-Content (Join-Path $Dist "SHA256SUMS.txt")

Write-Host "Done! Artifacts written to $Dist" -ForegroundColor Green
