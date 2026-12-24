$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = (Get-ChildItem -LiteralPath (Join-Path $root 'dist') -Filter '*.exe' | Select-Object -First 1).FullName
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class HotKeyProbe {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static int PostHotKey(int targetPid) {
        List<IntPtr> handles = new List<IntPtr>();
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid == (uint)targetPid) handles.Add(h);
            return true;
        }, IntPtr.Zero);
        int sent = 0;
        foreach (IntPtr h in handles) { if (PostMessage(h, 0x0312, (IntPtr)0x5042, IntPtr.Zero)) sent++; }
        return sent;
    }
}
"@
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $exe
$psi.Arguments = '--auto --json --threshold 100 --interval 1 --cooldown 1'
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$guard = [System.Diagnostics.Process]::Start($psi)
$outTask = $guard.StandardOutput.ReadToEndAsync()
$errTask = $guard.StandardError.ReadToEndAsync()
Start-Sleep -Milliseconds 1800
$sent = [HotKeyProbe]::PostHotKey($guard.Id)
Start-Sleep -Milliseconds 2200
$wasKilled = $false
if (-not $guard.HasExited) { try { $guard.Kill(); $wasKilled = $true } catch { } }
$guard.WaitForExit()
$out = $outTask.Result
$err = $errTask.Result
$events = @()
foreach ($line in ($out -split "`r?`n")) {
    if ($line.Trim().Length -eq 0) { continue }
    try { $events += ($line | ConvertFrom-Json) } catch { }
}
$started = $events | Where-Object { $_.event -eq 'boost_started' } | Select-Object -First 1
$finished = $events | Where-Object { $_.event -eq 'boost_finished' } | Select-Object -First 1
$startEvent = $events | Where-Object { $_.event -eq 'guard_started' } | Select-Object -First 1
$ok = ($sent -gt 0) -and ($started -ne $null) -and ($started.source -eq 'hotkey') -and ($finished -ne $null) -and ($finished.ok -eq $true)
Write-Host ("PASS? " + $ok + " sent=" + $sent + " events=" + $events.Count + " hotkey_registered=" + ($startEvent.hotkey_registered))
Write-Host ("EVENTS " + (($events | ForEach-Object { $_.event + ':' + $_.source + ':' + $_.ok }) -join ' '))
if ($err.Trim().Length -gt 0) { Write-Host ("STDERR " + $err.Trim()) }
exit ([int](-not $ok))
