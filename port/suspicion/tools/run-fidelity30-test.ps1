<#
.SYNOPSIS
  Runs SuspicionLauncher.exe --play with the chosen preset, foregrounds the game window, drives input,
  samples the engine log and frame-time file, and writes copies + a summary to the output folder.
#>
param(
    [string]$Store = (Join-Path $env:LOCALAPPDATA 'SuspicionVI'),
    [string]$Preset = 'fidelity30',
    [int]$Seconds = 150,
    [string]$OutDir = '',
    [string]$Launcher = '',
    [string]$GameDir = 'C:\Games\GTA6',
    [switch]$NoSeed
)
$ErrorActionPreference = 'Stop'
$suspicionRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $suspicionRoot 'logs' }
if (-not $Launcher) { $Launcher = Join-Path $suspicionRoot 'SuspicionLauncher.exe' }
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NI6 {
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public MOUSEINPUT mi; }
    [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    public static bool ForceForeground(IntPtr h) {
        ShowWindow(h, 9);
        keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero);
        uint fgPid; uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out fgPid);
        uint me = GetCurrentThreadId();
        AttachThreadInput(me, fgThread, true);
        BringWindowToTop(h);
        SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0003);
        SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x0003);
        bool ok = SetForegroundWindow(h);
        AttachThreadInput(me, fgThread, false);
        return ok;
    }
}
"@
function Send-Move([int]$dx, [int]$dy) {
    $i = New-Object NI6+INPUT; $i.type = 0; $i.mi.dx = $dx; $i.mi.dy = $dy; $i.mi.dwFlags = 0x0001
    [void][NI6]::SendInput(1, @($i), [System.Runtime.InteropServices.Marshal]::SizeOf($i))
}
function Tap-Key([byte]$vk) { [NI6]::keybd_event($vk, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 70; [NI6]::keybd_event($vk, 0, 2, [UIntPtr]::Zero) }
function Read-Shared([string]$path) {
    $fs = [System.IO.File]::Open($path, 'Open', 'Read', 'ReadWrite'); $sr = New-Object System.IO.StreamReader($fs)
    try { return $sr.ReadToEnd() } finally { $sr.Close(); $fs.Close() }
}
function Get-FrameBlocks([string]$path) {
    if (!(Test-Path $path)) { return @() }
    $text = Read-Shared $path
    $blocks = New-Object System.Collections.Generic.List[object]
    $cur = $null
    foreach ($line in ($text -split "`n")) {
        $l = $line.Trim()
        if ($l.Length -eq 0) { continue }
        if ($l.StartsWith('#')) {
            if ($cur -and $cur.Times.Count -gt 0) { $blocks.Add($cur) }
            $m = [regex]::Match($l, '^#\s+([0-9.]+)\s+startup=([01])\s+made_in_play=(\d+)\s+unix_ms=(\d+)')
            if ($m.Success) { $cur = [pscustomobject]@{ At = [double]$m.Groups[1].Value; Startup = $m.Groups[2].Value; InPlay = [int]$m.Groups[3].Value; Times = (New-Object System.Collections.Generic.List[double]) } } else { $cur = $null }
            continue
        }
        if ($cur) { $us = 0.0; if ([double]::TryParse($l, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$us) -and $us -gt 0) { $cur.Times.Add($us) } }
    }
    if ($cur -and $cur.Times.Count -gt 0) { $blocks.Add($cur) }
    return $blocks
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
$start = Get-Date
$playOut = Join-Path $env:TEMP "suspicion-play-$($Preset).out"
$playErr = Join-Path $env:TEMP "suspicion-play-$($Preset).err"
Remove-Item $playOut, $playErr -ErrorAction SilentlyContinue
$launcherArgs = @('--play', '--store', $Store, '--preset', $Preset, '--game-dir', $GameDir)
if ($NoSeed) { $launcherArgs += '--no-seed-cache' }
$p = Start-Process -FilePath $Launcher -ArgumentList $launcherArgs -PassThru -RedirectStandardOutput $playOut -RedirectStandardError $playErr -WindowStyle Hidden
Write-Output "launcher pid=$($p.Id) preset=$Preset store=$Store"

$game = $null
for ($n = 0; $n -lt 720; $n++) {
    Start-Sleep -Milliseconds 500
    $game = Get-Process -Name 'SuspicionVI' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($game) { $game.Refresh(); if ($game.MainWindowHandle -ne [IntPtr]::Zero) { break } }
    if ($p.HasExited -and -not $game) { break }
}
if (-not $game) {
    Write-Output 'FAIL: engine process never appeared'
    if (Test-Path $playOut) { Get-Content $playOut }
    if (Test-Path $playErr) { Get-Content $playErr }
    exit 2
}
$hwnd = [IntPtr]::Zero
for ($n = 0; $n -lt 240; $n++) { $game.Refresh(); if ($game.MainWindowHandle -ne [IntPtr]::Zero) { $hwnd = $game.MainWindowHandle; break }; Start-Sleep -Milliseconds 500 }
Write-Output "engine pid=$($game.Id) hwnd=$hwnd title='$($game.MainWindowTitle)' boot=$([int]((Get-Date)-$start).TotalSeconds)s"
Start-Sleep -Seconds 3
[void][NI6]::ForceForeground($hwnd)

$logDir = Join-Path $Store 'logs'
function Get-RunLog { Get-ChildItem $logDir -Filter '*-fidelity30.log' -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $start } | Sort-Object LastWriteTime -Descending | Select-Object -First 1 }
Start-Sleep -Seconds 8
$rt = Get-RunLog
$t0 = Get-Date; $lastKey = Get-Date; $lastReport = Get-Date; $maxEff = 0; $statuses = @{}; $maxDraws = 0; $tick = 0
$samples = New-Object System.Collections.Generic.List[object]
while (((Get-Date) - $t0).TotalSeconds -lt $Seconds) {
    $alive = Get-Process -Id $game.Id -ErrorAction SilentlyContinue
    if (-not $alive) { Write-Output ("engine process exited at t={0}s" -f [int]((Get-Date)-$t0).TotalSeconds); break }
    if ([NI6]::GetForegroundWindow() -ne $hwnd) { [void][NI6]::ForceForeground($hwnd) }
    Send-Move 6 1; Start-Sleep -Milliseconds 55; Send-Move -6 -1; Start-Sleep -Milliseconds 55
    if (((Get-Date) - $lastKey).TotalSeconds -ge 5) { Tap-Key 0x0D; Start-Sleep -Milliseconds 180; Tap-Key 0x20; $lastKey = Get-Date }
    if (((Get-Date) - $lastReport).TotalSeconds -ge 15) {
        $lastReport = Get-Date; $tick++
        $rt = Get-RunLog
        $txt = ''; try { $txt = Read-Shared $rt.FullName } catch { }
        $status = ''; $sm = [regex]::Matches($txt, 'fg_state .*?status=(\w+)'); if ($sm.Count) { $status = $sm[$sm.Count-1].Groups[1].Value; $statuses[$status] = 1 + [int]($statuses[$status]) }
        $eff = 1; $em = [regex]::Matches($txt, 'fg_state .*?eff_mult=(\d+)'); if ($em.Count) { $eff = [int]$em[$em.Count-1].Groups[1].Value }
        if ($eff -gt $maxEff) { $maxEff = $eff }
        $draws = @(); foreach ($m in [regex]::Matches($txt, '(\d+) draws/frame')) { $draws += [int]$m.Groups[1].Value }
        $dmax = if ($draws.Count) { ($draws | Measure-Object -Maximum).Maximum } else { 0 }
        if ($dmax -gt $maxDraws) { $maxDraws = $dmax }
        $presented = ''; $pr = [regex]::Matches($txt, 'presented_fps=([0-9.]+)'); if ($pr.Count) { $presented = $pr[$pr.Count-1].Groups[1].Value }
        $gpuMs = ''; $gm = [regex]::Matches($txt, 'card_busy_ms=([0-9.]+)'); if ($gm.Count) { $gpuMs = $gm[$gm.Count-1].Groups[1].Value }
        $blocks = @(Get-FrameBlocks "$($rt.FullName).frames.txt")
        $play = @($blocks | Where-Object { $_.Startup -eq '0' -and $_.InPlay -gt 0 })
        $realFps = ''; $lastBlockFps = ''
        if ($play.Count -gt 0) {
            $allTimes = New-Object System.Collections.Generic.List[double]
            foreach ($b in $play) { foreach ($t in $b.Times) { $allTimes.Add($t) } }
            if ($allTimes.Count -gt 0) { $realFps = ('{0:0.0}' -f (1000000.0 / ($allTimes | Measure-Object -Average).Average)) }
            $lb = $play[$play.Count - 1]
            if ($lb.Times.Count -gt 0) { $lastBlockFps = ('{0:0.0}' -f (1000000.0 / ($lb.Times | Measure-Object -Average).Average)) }
        }
        $sample = [pscustomobject]@{ T = [int]((Get-Date)-$t0).TotalSeconds; PresentedFps = $presented; GpuMs = $gpuMs; RealAvgFps = $realFps; LastBlockFps = $lastBlockFps; FgStatus = $status; EffMult = $eff; DrawsMax = $dmax; PlayBlocks = $play.Count }
        $samples.Add($sample)
        Write-Output ("t={0,3}s tick={1} draws_max={2} presented_fps={3} gpu_ms={4} fg_status={5} eff_last={6} real_avg_fps={7} last_block_fps={8} play_blocks={9}" -f $sample.T, $tick, $dmax, $presented, $gpuMs, $status, $eff, $realFps, $lastBlockFps, $play.Count)
    }
}

$alive = Get-Process -Id $game.Id -ErrorAction SilentlyContinue
$rt = Get-RunLog
if ($rt) {
    try { Copy-Item $rt.FullName (Join-Path $OutDir "$Preset-runtime.log") -Force } catch { }
    try { Copy-Item "$($rt.FullName).frames.txt" (Join-Path $OutDir "$Preset-frames.txt") -Force } catch { }
    try { Copy-Item "$($rt.FullName).stdout.log" (Join-Path $OutDir "$Preset-stdout.log") -Force } catch { }
    $raw = Read-Shared $rt.FullName
    $lines = $raw -split "`n"
    Write-Output "runtime log: $($rt.Name) bytes=$($rt.Length) lines=$($lines.Count)"
    Write-Output '--- settings header ---'
    $lines | Where-Object { $_ -match '^\s*settings\s' } | Select-Object -First 1 | ForEach-Object { if ($_.Length -gt 600) { $_.Substring(0,600) + ' ...' } else { $_ } }
    Write-Output '--- fg_state lines (last 6) ---'
    $lines | Where-Object { $_ -match 'fg_state ' } | Select-Object -Last 6 | ForEach-Object { if ($_.Length -gt 250) { $_.Substring(0,250) } else { $_ } }
    Write-Output '--- frame rates (last 8) ---'
    $lines | Where-Object { $_ -match ' frame rates: presented_fps=' } | Select-Object -Last 8 | ForEach-Object { $_.Substring([Math]::Max(0, $_.Length - 120)) }
    Write-Output '--- fps rows (last 10) ---'
    $lines | Where-Object { $_ -match '\d+\.\d+ fps, [0-9.]+ ms/frame' } | Select-Object -Last 10 | ForEach-Object { $_.Substring([Math]::Max(0, $_.Length - 220)) }
    Write-Output '--- errors/warnings mentioning d3d12/dlss/fatal (last 10) ---'
    $lines | Where-Object { $_ -match 'ERROR|WARN.*(dlss|d3d12|nvngx)|fatal' } | Select-Object -Last 10 | ForEach-Object { if ($_.Length -gt 220) { $_.Substring(0,220) } else { $_ } }
    $blocks = @(Get-FrameBlocks "$($rt.FullName).frames.txt")
    $play = @($blocks | Where-Object { $_.Startup -eq '0' -and $_.InPlay -gt 0 })
    if ($play.Count -gt 0) {
        $all = New-Object System.Collections.Generic.List[double]
        foreach ($b in $play) { foreach ($t in $b.Times) { $all.Add($t) } }
        $avgUs = ($all | Measure-Object -Average).Average
        $sorted = $all | Sort-Object
        $p99 = $sorted[[int]([Math]::Floor($sorted.Count * 0.99))]
        Write-Output ("--- frames summary: play_blocks={0} frames={1} avg_real_fps={2:0.00} avg_frame_ms={3:0.00} p99_frame_ms={4:0.00} (p99 fps {5:0.0}) ---" -f $play.Count, $all.Count, (1000000.0 / $avgUs), ($avgUs / 1000.0), ($p99 / 1000.0), (1000000.0 / $p99))
        $tail = $play | Select-Object -Last 6
        foreach ($b in $tail) { $m = ($b.Times | Measure-Object -Average).Average; Write-Output ("  block at {0}s: frames={1} avg_fps={2:0.0} avg_ms={3:0.0}" -f $b.At, $b.Times.Count, (1000000.0 / $m), ($m / 1000.0)) }
    } else { Write-Output '--- frames summary: no in-play blocks recorded ---' }
} else { Write-Output 'no runtime log found' }

if (Get-Process -Id $game.Id -ErrorAction SilentlyContinue) {
    $game.Refresh(); [void]$game.CloseMainWindow()
    if (-not $game.WaitForExit(12000)) { Write-Output 'graceful close timed out; stopping engine tree'; Stop-Process -Id $game.Id -Force } else { Write-Output 'engine exited after CloseMainWindow' }
}
if ($p -and -not $p.HasExited) { [void]$p.WaitForExit(20000) }
Get-Process -Name 'SuspicionVI' -ErrorAction SilentlyContinue | Stop-Process -Force
Write-Output '--- launcher output ---'
if (Test-Path $playOut) { Get-Content $playOut | Select-Object -Last 20 }
if (Test-Path $playErr) { $e = Get-Content $playErr; if ($e) { '--- launcher stderr ---'; $e | Select-Object -Last 10 } }
$samples | ConvertTo-Json -Depth 3 | Set-Content (Join-Path $OutDir "$Preset-samples.json") -Encoding UTF8
Write-Output 'done'
