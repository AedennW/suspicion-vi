#requires -Version 5.1
<#
.SYNOPSIS
    Builds the CompatLab VI solution (Core, Platform, CLI, Tests) with warnings as errors.
.DESCRIPTION
    Restores and builds each project with `dotnet build -c Release`. TreatWarningsAsErrors is
    already set in Directory.Build.props; this script does not lower it.
    -Configuration defaults to Release. Pass -Configuration Debug for a dev build.
    -NoRestore skips `dotnet restore` (useful for offline repeat builds).
.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$projects = @(
    'src\Compat.Platform\Compat.Platform.csproj',
    'src\Compat.Core\Compat.Core.csproj',
    'src\Compat.Cli\Compat.Cli.csproj',
    'tests\Compat.Tests\Compat.Tests.csproj'
)

Push-Location -LiteralPath $root
try {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw 'dotnet SDK not found on PATH.'
    }

    foreach ($project in $projects) {
        $path = Join-Path $root $project
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Project not found: $path"
        }
        $buildArgs = @('build', $path, '-c', $Configuration, '-nologo', '--verbosity', 'minimal')
        if ($NoRestore) { $buildArgs += '--no-restore' }

        Write-Host "==> dotnet $($buildArgs -join ' ')"
        & dotnet @buildArgs
        if ($LASTEXITCODE -ne 0) {
            throw "Build failed for $project (exit $LASTEXITCODE)."
        }
    }

    Write-Host "Build OK ($Configuration): $($projects.Count) projects."
}
finally {
    Pop-Location
}
