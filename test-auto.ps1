$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = (Get-ChildItem -LiteralPath (Join-Path $root 'dist') -Filter '*.exe' | Select-Object -First 1).FullName
if (-not $exe) { throw 'Built EXE not found.' }

$script:failed = 0
function Assert([bool]$condition, [string]$name) {
    if ($condition) { Write-Host ("PASS  " + $name) }
    else { Write-Host ("FAIL  " + $name); $script:failed++ }
}

function Invoke-Cli([string]$arguments) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.Arguments = $arguments
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $p = [System.Diagnostics.Process]::Start($psi)
    $out = $p.StandardOutput.ReadToEnd()
    $err = $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    return @{ code = $p.ExitCode; out = $out; err = $err }
}

$r = Invoke-Cli '--help'
Assert ($r.code -eq 0) 'help exits 0'
Assert ($r.out -match '--auto') 'help documents --auto'
Assert ($r.out -match 'Ctrl\+Alt\+B') 'help documents global hotkey'

$r = Invoke-Cli '--json'
Assert ($r.code -eq 2) '--json alone is rejected with 2'

$r = Invoke-Cli '--bogus'
Assert ($r.code -eq 2) 'unknown option is rejected with 2'

$r = Invoke-Cli '--boost --auto'
Assert ($r.code -eq 2) '--boost and --auto are mutually exclusive'

$r = Invoke-Cli '--threshold 85'
Assert ($r.code -eq 2) '--threshold requires --auto'

$r = Invoke-Cli '--auto --threshold 0'
Assert ($r.code -eq 2) 'threshold below 1 is rejected'

$r = Invoke-Cli '--auto --interval 61'
Assert ($r.code -eq 2) 'interval above 60 is rejected'

$r = Invoke-Cli '--boost --json'
Assert ($r.code -eq 0) '--boost --json exits 0'
$boost = $null
try { $boost = $r.out | ConvertFrom-Json } catch { }
Assert ($boost -ne $null -and $boost.ok -eq $true) '--boost --json returns parseable ok JSON'
Assert ($boost.mode -eq 'safe-cli' -and $boost.processes_closed -eq 0) 'CLI boost stays in safe mode'
Assert ($boost.dns_flushed -eq $true -and $boost.trim.processes_trimmed -ge 1) 'CLI boost performed work'
Write-Host ("METRIC cli_elapsed_ms=" + $boost.elapsed_ms + " trimmed_bytes=" + $boost.trim.bytes_trimmed + " trimmed_processes=" + $boost.trim.processes_trimmed)

# Integration: guard must emit NDJSON events and auto-trigger after three one-second samples.
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $exe
$psi.Arguments = '--auto --json --threshold 1 --interval 1 --cooldown 1'
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$guard = [System.Diagnostics.Process]::Start($psi)
$outTask = $guard.StandardOutput.ReadToEndAsync()
$errTask = $guard.StandardError.ReadToEndAsync()
Start-Sleep -Seconds 6
$wasKilled = $false
if (-not $guard.HasExited) {
    try { $guard.Kill(); $wasKilled = $true } catch { }
}
$guard.WaitForExit()
$guardOut = $outTask.Result
$guardErr = $errTask.Result

$events = @()
$badLines = 0
foreach ($line in ($guardOut -split "`r?`n")) {
    if ($line.Trim().Length -eq 0) { continue }
    try { $events += ($line | ConvertFrom-Json) } catch { $badLines++ }
}
Assert ($wasKilled -or $guard.HasExited) 'guard process ended cleanly in test'
Assert ($badLines -eq 0) 'every guard output line is valid JSON'
Assert ($events.Count -ge 3) 'guard emitted NDJSON lifecycle events'
$start = $events | Where-Object { $_.event -eq 'guard_started' } | Select-Object -First 1
$started = $events | Where-Object { $_.event -eq 'boost_started' } | Select-Object -First 1
$finished = $events | Where-Object { $_.event -eq 'boost_finished' } | Select-Object -First 1
Assert ($start -ne $null -and $start.hotkey_registered -eq $true) 'guard registered global hotkey Ctrl+Alt+B'
Assert ($start -ne $null -and $start.threshold -eq 1 -and $start.consecutive -eq 3 -and $start.interval_ms -eq 1000 -and $start.cooldown_s -eq 60) 'guard settings reflected in start event'
Assert ($started -ne $null -and $started.source -eq 'auto') 'memory threshold auto-triggered a guard boost'
Assert ($finished -ne $null -and $finished.ok -eq $true) 'guard boost finished ok'
Assert ($finished -ne $null -and $finished.dns_flushed -eq $true -and $finished.elapsed_ms -ge 0) 'guard boost completed all safe work'
if ($guardErr.Trim().Length -gt 0) { Write-Host ("STDERR: " + $guardErr.Trim()) }
if ($finished -ne $null) {
    Write-Host ("METRIC guard_events=" + $events.Count + " before_pct=" + $finished.before_percent + " after_pct=" + $finished.after_percent + " trimmed_bytes=" + $finished.bytes_trimmed + " elapsed_ms=" + $finished.elapsed_ms)
}

Write-Host ("RESULT auto_checks_failed=" + $script:failed)
exit $script:failed
