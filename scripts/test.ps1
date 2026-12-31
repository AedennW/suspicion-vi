#requires -Version 5.1
<#
.SYNOPSIS
    Runs the CompatLab VI test suite (custom console runner) and the CLI selftest.
.DESCRIPTION
    Compat.Tests is a console test runner, not an xUnit/NUnit project, so `dotnet test` does not
    apply. This script runs:
      1. `dotnet run --project tests\Compat.Tests\Compat.Tests.csproj -c <Configuration>`
      2. `Compat.Cli selftest` built from src\Compat.Cli when present (optional, -SkipSelfTest skips)
    Exit code is 0 only when the test suite prints "Failed: 0" and exits 0.
.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipSelfTest
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Push-Location -LiteralPath $root
try {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw 'dotnet SDK not found on PATH.'
    }

    Write-Host '==> dotnet run --project tests\Compat.Tests\Compat.Tests.csproj'
    $testOutput = & dotnet run --project 'tests\Compat.Tests\Compat.Tests.csproj' -c $Configuration 2>&1 | Out-String
    $testCode = $LASTEXITCODE
    Write-Host $testOutput

    $summary = ($testOutput -split "`r?`n" | Where-Object { $_ -match '^Total:\s+\d+' } | Select-Object -Last 1)
    if ($testCode -ne 0 -or -not $summary -or $summary -notmatch 'Failed:\s+0\b') {
        Write-Host "Tests FAILED (exit $testCode)."
        exit 1
    }
    Write-Host "Tests OK: $($summary.Trim())"

    if (-not $SkipSelfTest) {
        $cli = Join-Path $root "src\Compat.Cli\bin\$Configuration\net10.0-windows\CompatLab.Cli.exe"
        if (Test-Path -LiteralPath $cli -PathType Leaf) {
            Write-Host "==> $cli selftest"
            $selfOut = & $cli selftest 2>&1 | Out-String
            Write-Host $selfOut
            if ($LASTEXITCODE -ne 0) {
                Write-Host "CLI selftest FAILED (exit $LASTEXITCODE)."
                exit 1
            }
        }
        else {
            Write-Host "CLI binary not found at $cli (build with scripts\build.ps1 -Configuration $Configuration first); selftest skipped."
        }
    }

    exit 0
}
finally {
    Pop-Location
}
