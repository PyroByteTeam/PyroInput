# Builds PyroInput release files into artifacts\ (Windows, PowerShell 7+).
#
#   PyroInput-Setup-<version>-<rid>.exe        installer / repair / uninstaller (the app is embedded)
#   PyroInput-<version>-<rid>-portable.zip     unzip and run
#
# Usage:
#   ./build.ps1                                # win-x64, setup + portable zip
#   ./build.ps1 -Runtime win-x64, win-arm64    # several runtimes
#   ./build.ps1 -NoPortable                    # setup only
#   ./build.ps1 -Clean                         # wipe artifacts\ first
#
# The version comes from <Version> in src/PyroInput/PyroInput.csproj and is stamped into the setup too.
param(
    [ValidateSet("win-x64", "win-arm64", "win-x86")]
    [string[]]$Runtime = @("win-x64"),
    [switch]$NoPortable,
    [switch]$Clean
)
$ErrorActionPreference = "Stop"
if (-not $IsWindows -and $PSVersionTable.PSEdition -eq "Core") { throw "PyroInput is a WPF app and can only be built on Windows." }

$root = $PSScriptRoot
$artifacts = Join-Path $root "artifacts"
$appProject = Join-Path $root "src/PyroInput/PyroInput.csproj"
$setupDir = Join-Path $root "src/PyroInput.Setup"
$setupProject = Join-Path $setupDir "PyroInput.Setup.csproj"
$payload = Join-Path $setupDir "payload.zip"

[xml]$proj = Get-Content $appProject
$version = ($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { throw "No <Version> in $appProject" }

if ($Clean -and (Test-Path $artifacts)) { Remove-Item $artifacts -Recurse -Force }
New-Item -ItemType Directory -Force $artifacts | Out-Null

# The ViGEmBus driver setup, pinned by hash and shipped next to PyroInput.exe so setup and the app can install it.
# Keep in sync with src/Shared/ViGEmDriver.cs.
$driverVersion = "1.22.0"
$driverUrl = "https://github.com/nefarius/ViGEmBus/releases/download/v$driverVersion/ViGEmBus_${driverVersion}_x64_x86_arm64.exe"
$driverSha256 = "89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a"
$driverCache = Join-Path $artifacts "cache/ViGEmBus_$driverVersion.exe"

function Test-Driver { (Test-Path $driverCache) -and (Get-FileHash $driverCache -Algorithm SHA256).Hash -eq $driverSha256 }
if (-not (Test-Driver)) {
    Write-Host "Downloading ViGEmBus $driverVersion" -ForegroundColor Cyan
    New-Item -ItemType Directory -Force (Split-Path $driverCache) | Out-Null
    Invoke-WebRequest $driverUrl -OutFile $driverCache
    if (-not (Test-Driver)) { Remove-Item $driverCache -Force; throw "ViGEmBus setup hash mismatch" }
}

$singleFile = @("-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
                "-p:EnableCompressionInSingleFile=true", "-p:DebugType=none", "-p:SatelliteResourceLanguages=en")
$built = @()

foreach ($rid in $Runtime) {
    Write-Host "`n=== PyroInput $version ($rid) ===" -ForegroundColor Cyan

    # 1. The app itself, self-contained so users don't need the .NET runtime.
    $app = Join-Path $artifacts "app-$rid"
    if (Test-Path $app) { Remove-Item $app -Recurse -Force }
    dotnet publish $appProject -c Release -r $rid --self-contained true @singleFile -o $app
    if ($LASTEXITCODE -ne 0) { throw "App publish failed ($rid)" }
    Get-ChildItem $app -Include *.pdb, *.xml -Recurse | Remove-Item -Force
    Set-Content -Path (Join-Path $app "version.txt") -Value $version -NoNewline
    Copy-Item $driverCache (Join-Path $app "ViGEmBus_Setup.exe")

    if (-not $NoPortable) {
        $zip = Join-Path $artifacts "PyroInput-$version-$rid-portable.zip"
        if (Test-Path $zip) { Remove-Item $zip -Force }
        Compress-Archive -Path (Join-Path $app "*") -DestinationPath $zip -CompressionLevel Optimal
        $built += $zip
    }

    # 2. The setup, with the app embedded as payload.zip.
    if (Test-Path $payload) { Remove-Item $payload -Force }
    Compress-Archive -Path (Join-Path $app "*") -DestinationPath $payload -CompressionLevel Optimal
    $out = Join-Path $artifacts "setup-$rid"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    try {
        dotnet publish $setupProject -c Release -r $rid --self-contained true @singleFile -p:Version=$version -o $out
        if ($LASTEXITCODE -ne 0) { throw "Setup publish failed ($rid)" }
    }
    finally {
        Remove-Item $payload -Force -ErrorAction SilentlyContinue   # never leave the payload in the source tree
    }

    $setup = Join-Path $artifacts "PyroInput-Setup-$version-$rid.exe"
    Move-Item (Join-Path $out "PyroInput.Setup.exe") $setup -Force
    Remove-Item $out, $app -Recurse -Force
    $built += $setup
}

Write-Host "`nDone:" -ForegroundColor Green
foreach ($f in $built) { Write-Host ("  {0}  ({1} MB)" -f (Split-Path $f -Leaf), [math]::Round((Get-Item $f).Length / 1MB, 1)) }
