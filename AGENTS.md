# AGENTS.md (agy-model-switch)

Project code: `AMS`

User alias: "die Buttons" = the overlay quick-switch/action buttons (`AgyModelBadge.exe`, not part of Antigravity itself). Current set: `Flash: [Low] [Med] [Orchestrator] [Sonnet] [Archive]`; Sonnet = model `Claude Sonnet 5.5` + level `Medium` (update `badge-config.json` + `QuickSwitch.cs` defaults when the version changes). Pin/Unpin is no longer used.

## Overview
- Standalone AutoHotkey v2 + Windows PowerShell 5.1 UI Automation helper for switching Google Antigravity models (including thinking levels) via single hotkeys.
- Files:
  - `agyModelSwitch.ahk` — AHK v2 entry point & `#include`able hotkey module (`F2`/`F3`/`F4` scoped to `ahk_exe Antigravity.exe`), also auto-launches `AgyModelBadge.exe` if built.
  - `Switch-AgyModel.ps1` — DPI-aware UIA automation script (direct `MenuItem` click + submenu `RadioButton` hover/click, `-LogFile` UTF-8 no-BOM).
  - `badge/` (`QuickSwitch.cs`, `DirectUiaSwitcher.cs`, `ModelSwitcher.cs`, `BadgeConfig.cs`, `UsageTracker.cs`, `AgyUiaTracker.cs`, `BadgeForm.cs`, `Program.cs`) — C# 5 WinForms live model overlay badge (`AgyModelBadge.exe`); quick-switch uses in-process `DirectUiaSwitcher` (`ExpandCollapsePattern.Expand()` + fast `mouse_event` click, ~0.8–1.0s total vs ~3.5s via `powershell.exe` + `Add-Type`), `type: "action"` supports `"unpin"` / `"pin"` (`Alt+Shift+P`) and `"archive"` (`Ctrl+Alt+A`) via `keybd_event`.
  - `badge-config.json` — Live-reloaded JSON config (position, colors, font size, opacity, poll interval, quick-switch & `type: "action"` buttons such as `unpin` / `archive`).
  - `build-badge.ps1` — Builds `%LOCALAPPDATA%\agy-model-switch\AgyModelBadge.exe` via `.NET 4.0` `csc.exe`.
  - `tests\Test-BadgeLogic.ps1` — Unit tests for model name parsing, style matching, and bounds calculation.

## Verified Environment Quirks
- `Switch-AgyModel.ps1` MUST run with `powershell.exe` (Windows PowerShell 5.1), not `pwsh`, because it relies on .NET Framework `UIAutomationClient`/`UIAutomationTypes`.
- `SetProcessDPIAware()` is required so UIA `BoundingRectangle` matches `SetCursorPos` on scaled Windows displays.
- Antigravity's `base-ui` menu needs `Get-StableRect` + `180 ms` hover before `mouse_event` clicks are reliably accepted.
- Do NOT pipe `*>&1 | Out-File` from AHK around `Switch-AgyModel.ps1`; pass `-LogFile` directly so `try/catch` writes error messages reliably before `exit 1`.
- Syntax validation: `AutoHotkey64.exe /Validate /ErrorStdOut=UTF-8 agyModelSwitch.ahk`.
- **`AgyModelBadge.exe`:** Built with `build-badge.ps1` using `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` (C# 5 syntax only) into `%LOCALAPPDATA%\agy-model-switch\AgyModelBadge.exe` (never commit binaries to the repo). Supports `--config <path>` and `--stop` (via named `EventWaitHandle`).
- **AFTER ANY edit to `badge/*.cs` or `badge-config.json`:**
  1. Run `tests\Test-BadgeLogic.ps1` via `powershell -NoProfile -File tests\Test-BadgeLogic.ps1`.
  2. Stop any running `AgyModelBadge.exe` (`& "$env:LOCALAPPDATA\agy-model-switch\AgyModelBadge.exe" --stop` + `Stop-Process` fallback if still alive).
  3. Rebuild via `pwsh -NoProfile -File build-badge.ps1` (required whenever `.cs` changes; ensures `%LOCALAPPDATA%\agy-model-switch\AgyModelBadge.exe` matches `HEAD`).
  4. Restart via `start-visible.ps1` (`IsDaemon: true`) with `--config` and the config path as **separate arguments** (NEVER combined in one quoted string `"--config L:\..."`, which breaks `GetArgValue` and falls back to a non-existent config in `%LOCALAPPDATA%`):
     `pwsh -NoProfile -File "L:\Dropbox\Prog\antigravity\antigravity-GUI-viewer\scripts\start-visible.ps1" -NoConsole -Wait "$env:LOCALAPPDATA\agy-model-switch\AgyModelBadge.exe" --config "L:\Dropbox\Prog\antigravity\agy-model-switch\badge-config.json"`
  5. Verify via `Get-CimInstance Win32_Process -Filter "Name='AgyModelBadge.exe'"` that the new process has a recent `CreationDate` and `--config "L:\Dropbox\Prog\antigravity\agy-model-switch\badge-config.json"` (or `--config L:\...`) as separate tokens.
- **WHEN restarting `AgyModelBadge.exe` from Antigravity (`run_command`):** NEVER use plain `Start-Process` — `exebox` launches it on a hidden `WinSta0\exebox-*` desktop and its Job Object kills it as soon as `run_command` exits. ALWAYS launch via `start-visible.ps1` with `IsDaemon: true` and separate `--config` + path arguments as shown above (or ask the user to reload `agyModelSwitch.ahk` for a fully detached startup).
- **UIA running-turn suffix:** While a turn is running, the model button's `Current.Name` appends `". Applies to /btw and messages sent after this turn"`; `BadgeLogic.ParseModelName` strips from `". "` onward.
- **Usage prefix (`UsageTracker.cs`):** Auto-probes sibling `../antigravity-quota-hook/.state/quota-state.json` (or `~/.gemini/config/plugins/antigravity-quota-hook/.state/quota-state.json`) by file write timestamp, and falls back to background `agy usage --json` polling when missing/stale (`usagePollMinutes`). Selects Gemini vs. Claude/GPT group to match the active model.
- **Badge reliability (`Program.cs`, `AgyUiaTracker.cs`, `BadgeForm.cs`):** Uses a continuous two-speed watchdog timer (`PollIntervalMs` when Antigravity is foreground, `1000 ms` idle), `1500 ms` transient UIA-miss grace period on the same window, offscreen/bounds filtering for duplicate buttons, Z-order self-healing (`GetWindow`/`GW_HWNDPREV` + `HWND_TOPMOST`), and state-transition logging to `%LOCALAPPDATA%\agy-model-switch\badge.log`.
- **Per-pixel layered overlay & selective hit-testing (`BadgeForm.cs`, `QuickSwitch.cs`):** Uses `UpdateLayeredWindow` (`WS_EX_LAYERED | WS_EX_NOACTIVATE`) with GDI+ `Graphics.DrawString` (`AntiAliasGridFit`, never `TextRenderer.DrawText` which zeroes alpha on `32bppPArgb` bitmaps). `WM_NCHITTEST` returns `HTCLIENT` only over quick-switch buttons and `HTTRANSPARENT` elsewhere; `WM_MOUSEACTIVATE` returns `MA_NOACTIVATE` so clicking buttons never steals focus from `Antigravity.exe`.
