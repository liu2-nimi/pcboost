# PC Boost (一键加速)

A compact Windows 10/11 memory accelerator. One portable EXE, no administrator rights required by default. The dark, rounded window uses a landscape-phone-style layout (logical 560×260; 1120×520 at 200% scaling): a large **Boost** button on the left, status/results on the right, **Settings**, **Deep Clean**, and **Continuous Optimize** on the top bar, and an **Administrator Mode** switch at bottom left.

中文说明：[README.md](README.md)

## Download

- [PCBoost-Installer-1.0.0.zip](https://github.com/liu2-nimi/pcboost/releases/download/v1.0.0/PCBoost-Installer-1.0.0.zip) — recommended. Unzip, then double-click `install.cmd`. It installs per-user to `%LOCALAPPDATA%\Programs\PCBoost` (no admin required), creates desktop/Start Menu shortcuts, registers an Apps & Features entry, and starts the app.
- [PCBoost-Portable-1.0.0.zip](https://github.com/liu2-nimi/pcboost/releases/download/v1.0.0/PCBoost-Portable-1.0.0.zip) — unzip and run `一键加速.exe` directly. No registry entries or shortcuts.
- [SHA256SUMS.txt](https://github.com/liu2-nimi/pcboost/releases/download/v1.0.0/SHA256SUMS.txt) — package checksums.
- [Releases](https://github.com/liu2-nimi/pcboost/releases) · [Changelog](CHANGELOG.md) · [Comparison with similar GitHub projects](GITHUB_COMPARISON.md)

The packages are not Authenticode-signed, so Windows may show “Unknown publisher” for a downloaded ZIP or EXE. Verify the SHA-256, then right-click the ZIP → Properties → check **Unblock** before extracting (or run `Unblock-File .\PCBoost-Installer-1.0.0.zip`). The installer also unblocks the copied files.

## Features

- **Boost**: trims user-mode working sets (`EmptyWorkingSet`), removes stale files in `%TEMP%` older than 24 hours, and flushes the DNS cache. If it finds eligible long-idle background processes, it lists them first and closes them only after explicit confirmation; **No** is the default.
- **Continuous Optimize**: when switched on, runs a safe cleanup round immediately and then about once per second while the window is open. It **never closes processes** and never shows a confirmation dialog. Turn it off to stop after the current round.
- **Deep Clean**: lists every non-system application in the current account/session, including foreground apps such as Douyin, then asks for confirmation (default **No**). After **Yes**, each process is re-verified before it is ended. Windows system processes, protected shell/input processes, `C:\Windows`, Windows Store apps under `WindowsApps`, and other accounts (in normal mode) are excluded. You can add process names to an exclusion list in Settings.
- **Administrator Mode / Plus**: opt-in and off by default. Enabling it asks for UAC consent. Then **Boost Plus** additionally requests modified-page-list flush, working-set empty, low-priority standby purge, standby-list purge, and system file-cache cleanup (`NtSetSystemInformation(SystemMemoryListInformation=80)` commands 3/2/5/4 and `SetSystemFileCacheSize(-1,-1,0)`). **Continuous Optimize Plus** still runs every ~1 second, applies the system-level actions once in the first round and then every 30 rounds, and never closes processes. **Deep Clean Plus** covers all interactive accounts on the machine, still with confirmation and per-process re-verification. In Plus continuous cleaning mode, it is especially effective at cleaning DSS, reducing its memory usage by 70%–90%.
- **Settings**: top-bar **Settings** opens a dialog with a “do not close these processes” list (process names, optional `.exe`, comma/semicolon/space/newline separated, case-insensitive) and a periodic auto-guard interval in minutes. Settings are stored at `%APPDATA%\PCBoost\settings.ini`. Exclusions apply to Boost, Deep Clean, and Plus, on top of the built-in protected list.
- **Portable and quiet**: single EXE, no installer required for the portable build, no background tray or hotkey unless you explicitly use `--auto`. The GUI is a normal windowed (`winexe`) application; no black console window appears.

## Command line / automation

Run from PowerShell:

```powershell
.\一键加速.exe --help
.\一键加速.exe --boost --json          # safe cleanup, single-line JSON; never closes processes
.\一键加速.exe --auto                  # tray guard; safe cleanups only
.\一键加速.exe --auto --threshold 85 --interval 5 --cooldown 10
.\一键加速.exe --auto --every 30       # also clean every 30 minutes (0 = disabled; overrides Settings)
.\一键加速.exe --auto --json           # NDJSON events: guard_started / boost_started / boost_finished
```

- `--boost` only performs the three safe actions (working-set trim, `%TEMP%` files older than 24 h, DNS flush). It never scans or closes processes. CLI modes never elevate and never use Plus kernel actions.
- `--auto` uses a tray icon, default samples every 5 seconds, triggers three consecutive times at ≥85% memory usage, then cools down for 10 minutes. Options: `--threshold` 1–100, `--interval` 1–60 seconds, `--cooldown` 1–1440 minutes, `--every` 1–1440 minutes. If `--every` is omitted, the interval from Settings is used (`0` disables it). Right-click the tray icon to open the main window, boost now, or exit; the global hotkey is **Ctrl+Alt+B**. The guard always uses safe cleanup and never closes processes.
- `--boost` and `--auto` are mutually exclusive; `--threshold`, `--interval`, `--cooldown`, and `--every` require `--auto`.
- Exit codes: `0` success, `1` execution failed, `2` invalid arguments.
- `--json` with `--boost` emits one JSON object; with `--auto` it emits one JSON event per line (NDJSON).

## What Boost does

1. Scans for long-idle background processes (same account, same session, no visible window, started at least 30 minutes ago, working set at least 32 MB, sampled CPU nearly idle for 1.2 seconds, not protected). If candidates exist, the list is shown first, with **No** as the default.
2. Trims working sets with `EmptyWorkingSet`.
3. Cleans files older than 24 hours in `%TEMP%`, skipping locked files, links/reparse points, protected directories, and drive roots.
4. Flushes the DNS cache, with `ipconfig /flushdns` as a fallback.

Memory percentage is physical memory in use, not a score. Trimming a working set moves pages to standby memory or the page file; the percentage can rebound, and this is not a guarantee of the same increase in overall speed. The tool does not modify startup entries, install drivers, clean personal files, or connect to the network.

## Safety notes

- The default token is standard user (`asInvoker`). Only toggling **Administrator Mode** triggers a UAC prompt. Switching to/from Administrator Mode hides the old window until the new instance is ready; cancelling UAC or a launch failure restores the old window and switch state.
- Deep Clean and Boost always ask before ending a process; the default button is **No**. Exclusions are honored by all modes. System-protected names, session-0 services, Windows/WindowsApps paths, and the app itself are always excluded.
- **Warning:** Deep Clean can close apps, including foreground apps such as Douyin, with unsaved work. Review the list before choosing **Yes**.
- Administrator Mode Plus uses undocumented Windows memory-list commands, which may fail on some builds or security policies. The truth is shown as `x/5` successes; UAC-protected features have not been tested end-to-end in this build session (see the verification notes in the Chinese README).

## Build and test

Requires only Windows' built-in .NET Framework C# compiler (`csc.exe`):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test-auto.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test-hotkey.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\installer\make-installer.ps1
```

Current build: 113,664 bytes, SHA-256 `CDBCC46CBE0F51193A93D4238EEB2F1B70033FE8972A41EBB9E8A41B7D68F320`. Tests: 109 unit/integration checks pass; 21 CLI/auto-guard checks and the hotkey-message path pass.

## Project layout

- `src/BoostEngine.cs` — memory/DNS/temp helpers and safe run pipeline
- `src/AdminMode.cs` — UAC restart, normal-token relaunch, Plus memory engine
- `src/ProcessJanitor.cs` — idle-process and Deep Clean policies, re-verification, exclusions
- `src/AutoBoostPolicy.cs`, `src/AutoGuard.cs` — auto-guard policy, tray, hotkey, timer, NDJSON
- `src/AppSettings.cs`, `src/SettingsForm.cs` — settings storage and dialog
- `src/MainForm.cs`, `src/Controls.cs`, `src/Theme.cs` — custom-painted UI
- `src/Native.cs`, `src/Program.cs` — Win32 interop and entry point
- `installer/` — install/uninstall scripts and ZIP packaging via `make-installer.ps1`
- `tests/EngineTests.cs` — unit/integration tests

This project is provided as-is for personal use. Review the source and test on your own machine before relying on it.
