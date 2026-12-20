# AGENTS.md (agy-model-switch)

Project code: `AMS`

## Overview
- Standalone AutoHotkey v2 + Windows PowerShell 5.1 UI Automation helper for switching Google Antigravity models (including thinking levels) via single hotkeys.
- Files:
  - `agyModelSwitch.ahk` — AHK v2 entry point & `#include`able hotkey module (`F2`/`F3`/`F4` scoped to `ahk_exe Antigravity.exe`).
  - `Switch-AgyModel.ps1` — DPI-aware UIA automation script (direct `MenuItem` click + submenu `RadioButton` hover/click, `-LogFile` UTF-8 no-BOM).

## Verified Environment Quirks
- `Switch-AgyModel.ps1` MUST run with `powershell.exe` (Windows PowerShell 5.1), not `pwsh`, because it relies on .NET Framework `UIAutomationClient`/`UIAutomationTypes`.
- `SetProcessDPIAware()` is required so UIA `BoundingRectangle` matches `SetCursorPos` on scaled Windows displays.
- Antigravity's `base-ui` menu needs `Get-StableRect` + `180 ms` hover before `mouse_event` clicks are reliably accepted.
- Do NOT pipe `*>&1 | Out-File` from AHK around `Switch-AgyModel.ps1`; pass `-LogFile` directly so `try/catch` writes error messages reliably before `exit 1`.
- Syntax validation: `AutoHotkey64.exe /Validate /ErrorStdOut=UTF-8 agyModelSwitch.ahk`.
