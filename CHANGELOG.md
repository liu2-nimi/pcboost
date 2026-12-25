# Changelog

## v1.1.0 — 2026-12-25

- Reissued with versioned package names (`PCBoost-Installer-1.1.0.zip`, `PCBoost-Portable-1.1.0.zip`) and a new release tag so browsers do not reuse an old cached 1.0.0 download. Code payload is unchanged from the 20:54 build (`CDBCC46CBE0F51193A93D4238EEB2F1B70033FE8972A41EBB9E8A41B7D68F320`).
- Current downloads: https://github.com/liu2-nimi/pcboost/releases/tag/v1.1.0

## v1.0.0 — 2026-12-25 (superseded)

### 2026-12-25 20:54 build (also included in v1.1.0, 113,664 bytes)

- Added **Settings**: a top-bar button opens “清理设置” with a “do not close” process exclusion list and an auto-guard period in minutes. Settings are stored in `%APPDATA%\PCBoost\settings.ini`; exclusions apply to Boost, Deep Clean, Continuous Optimize, and Plus, without overriding the built-in protected list.
- Added `--every N` (1–1440 minutes) and `--auto` periodic guard; when omitted, the interval from Settings is used (`0` disables it). NDJSON trigger source is `every`.
- Administrator Mode Plus now also requests a **system file-cache cleanup** via `SetSystemFileCacheSize(-1, -1, 0)` after the four memory-list commands; Plus shows results out of **5** items.
- Documented the Plus continuous-cleaning mode benefit for DSS (70%–90% memory reduction as provided by the user).
- Added **README.en.md** (English), this changelog, and a GitHub Actions Windows CI workflow.
- Tests: 109 unit/integration checks pass; `test-auto.ps1` (21 checks) and `test-hotkey.ps1` pass.
- EXE SHA-256: `CDBCC46CBE0F51193A93D4238EEB2F1B70033FE8972A41EBB9E8A41B7D68F320`.

### 2026-12-25 20:11 — performance fixes

- Cached the custom-drawn static backdrop in a 32bpp bitmap; child controls now blit the cached background instead of re-rendering gradients/glows on every paint.
- Moved the animated progress fill into a small dedicated `ProgressStrip`; continuous-mode frames no longer invalidate and repaint the whole window. UI CPU during Continuous Optimize dropped from a saturated core to low single-digit percentages in local measurement; idle CPU is near zero.
- An earlier animation change that left the window blank was reverted before release.

### 2026-12-25 20:00 — admin mode reliability

- Admin Mode switching now requests UAC on a background thread (UI shows “正在请求管理员授权…”, no frozen UI on cancel).
- The old window is hidden during the switch and restored if UAC is cancelled or the launch fails; it closes only after the new instance is started, so no extra main window remains.
- Leaving Administrator Mode now uses the shell's normal token with `CreateProcessWithTokenW` instead of `explorer.exe <exe>`, which could leave an extra Explorer window.
- The GUI is built as a windowed (`winexe`) application, removing the black console window when launched normally; CLI output still works when stdout/stderr are redirected.

### 2026-12-25 19:54 — Deep Clean broadened

- Deep Clean now lists **all non-system applications**, including foreground/windowed applications such as Douyin (no longer limited to windowless or CPU-idle processes). It still requires an explicit confirmation (default **No**), re-verifies every process before ending it, and can be restricted with Settings exclusions.
- Deep Clean no longer interrupts Continuous Optimize: a running round finishes first, the confirmation dialog is shown, and the 1-second loop resumes automatically after cancel/complete.

### 2026-12-25 — initial v1.0.0 release

- One-click Boost: working-set trim, `%TEMP%` cleanup older than 24 hours, DNS flush.
- Continuous Optimize toggle (1-second safe cleanup loop; never closes processes).
- Idle-process cleanup with an explicit confirmation list; Deep Clean with confirmation.
- Administrator Mode / Plus: UAC opt-in, memory-list commands, Plus Deep Clean across interactive accounts.
- CLI safe mode / JSON; tray auto-guard with memory threshold, cooldown, global hotkey `Ctrl+Alt+B`, NDJSON events; 1-second continuous mode CPU optimization.
- GUI: dark landscape-phone-style 560×260 window, custom-drawn controls, accessibility (Invoke/Toggle) support.
- Portable EXE, ZIP installer/uninstaller, SHA-256 checksums, README and comparison document.
