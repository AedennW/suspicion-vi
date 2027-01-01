<#
.SYNOPSIS
  Rebuilds the two Suspicion VI executables from this folder's sources.
.DESCRIPTION
  Engine  : port\suspicion\engine-src (fork of Suspect engine 3.1.0, GPL-3.0-or-later) -> SuspicionVI.exe
  Launcher: port\suspicion\launcher-src\SuspicionLauncher (own C# WinForms app)   -> SuspicionLauncher.exe
  Outputs land beside this script's parent folder (port\suspicion). Runtime DLL folders (dlss, dlssnr, streamline)
  are staged from %LOCALAPPDATA%\Suspect\versions\v3.1.0-local-61431c76 when present, and are not part of the
  public source tree (NVIDIA redistributables).
#>
param(
    [switch]$SkipEngine,
    [switch]$SkipLauncher,
    [string]$Cargo = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'engine-src'
$target = Join-Path $root 'build\target'

if (-not $SkipEngine) {
    if (-not $Cargo) {
        $cargoCmd = Get-Command cargo -ErrorAction SilentlyContinue
        if ($cargoCmd) {
            $Cargo = $cargoCmd.Source
        }
        else {
            $defaultCargo = Join-Path $env:USERPROFILE '.cargo\bin\cargo.exe'
            if (Test-Path -LiteralPath $defaultCargo -PathType Leaf) { $Cargo = $defaultCargo }
            else { throw 'cargo not found. Install the Rust toolchain (rustup) or pass -Cargo <path>.' }
        }
    }
    $cargoHome = if ($env:CARGO_HOME) { $env:CARGO_HOME } else { Join-Path $env:USERPROFILE '.cargo' }
    $rustHome = if ($env:RUSTUP_HOME) { $env:RUSTUP_HOME } else { Join-Path $env:USERPROFILE '.rustup' }
    $flags = @('-C', 'target-cpu=x86-64-v3', '-C', 'link-arg=/PDBALTPATH:SuspicionVI.pdb',
        "--remap-path-prefix=$src=/source/suspicion-engine",
        "--remap-path-prefix=$cargoHome=/cargo", "--remap-path-prefix=$rustHome=/rustup")
    $env:CARGO_TARGET_DIR = $target
    $env:CARGO_ENCODED_RUSTFLAGS = $flags -join [char]0x1f
    $env:RUSTFLAGS = $null
    $env:SUSPICION_SOURCE_COMMIT = 'suspicion-engine-25ca103d'
    Push-Location $src
    try {
        & $Cargo build --profile release --locked --target x86_64-pc-windows-msvc -p suspect
        if ($LASTEXITCODE -ne 0) { throw "cargo build failed ($LASTEXITCODE)" }
    } finally { Pop-Location }
    $built = Join-Path $target 'x86_64-pc-windows-msvc\release\SuspicionVI.exe'
    Copy-Item $built (Join-Path $root 'SuspicionVI.exe') -Force
    Write-Output "engine: $built -> $(Join-Path $root 'SuspicionVI.exe')"
}

# Kerosene layer detection reads the main-module file name; the launcher holds it as suspect-classic.exe.
# A hardlink keeps that path resolvable for current_exe() without duplicating the binary. Kept outside
# the engine branch so `-SkipEngine` also ensures the alias exists beside an already-built engine.
$engineExe = Join-Path $root 'SuspicionVI.exe'
if (Test-Path -LiteralPath $engineExe -PathType Leaf) {
    $alias = Join-Path $root 'suspect-classic.exe'
    if (Test-Path -LiteralPath $alias) { Remove-Item -LiteralPath $alias -Force }
    New-Item -ItemType HardLink -Path $alias -Target $engineExe | Out-Null
    Write-Output "engine alias: $alias -> $engineExe"
}

if (-not $SkipLauncher) {
    $proj = Join-Path $root 'launcher-src\SuspicionLauncher\SuspicionLauncher.csproj'
    $pub = Join-Path $root 'build\publish'
    dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none -p:DebugSymbols=false -o $pub -nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
    Copy-Item (Join-Path $pub 'SuspicionLauncher.exe') (Join-Path $root 'SuspicionLauncher.exe') -Force
    Write-Output "launcher: $(Join-Path $root 'SuspicionLauncher.exe')"

    # Native host (own launcher-side wrapper for Suspect Native): seeds the store cache from the warm home
    # cache, tees logs, and turns Native's fps lines into the frames file the session panel reads.
    $hostProj = Join-Path $root 'launcher-src\SuspicionNative\SuspicionNative.csproj'
    $hostPub = Join-Path $root 'build\publish-native'
    dotnet publish $hostProj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none -p:DebugSymbols=false -o $hostPub -nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish native host failed ($LASTEXITCODE)" }
    Copy-Item (Join-Path $hostPub 'SuspicionNative.exe') (Join-Path $root 'SuspicionNative.exe') -Force
    Write-Output "native host: $(Join-Path $root 'SuspicionNative.exe')"
}

$versionDir = Join-Path $env:LOCALAPPDATA 'Suspect\versions\v3.1.0-local-61431c76'
foreach ($d in 'dlss', 'dlssnr', 'streamline') {
    if (-not (Test-Path (Join-Path $root $d)) -and (Test-Path (Join-Path $versionDir $d))) {
        robocopy (Join-Path $versionDir $d) (Join-Path $root $d) /E /NFL /NDL /NJH /NJS /NP | Out-Null
        Write-Output "runtime: copied $d"
    }
}
Write-Output 'done'
