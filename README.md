# agy-model-switch

One-key model switching (including thinking effort level) for the **Google Antigravity** desktop app on Windows using **AutoHotkey v2** and **Windows UI Automation**.

![Live model overlay badge showing weekly quota next to Antigravity's model selector](docs/screenshot-badge.png)

## Motivation

In daily work with Antigravity, I mostly switch back and forth between just 2–3 favorite models and thinking levels (for example a fast, cheaper model and a stronger reasoning or orchestrator model). Currently, Antigravity has no built-in way to bind direct keyboard shortcuts to favorite model + thinking level combinations, or to hide unused models — every switch means opening the menu, scanning the list, and hovering into a submenu.

This tiny script puts your favorites on single keys (only active while Antigravity is focused) and matches models by name via UI Automation so menu order changes don't break your shortcuts.

## Tested Environment

- **Tested on:** Windows 10
- **AutoHotkey:** v2.0 (`AutoHotkey64.exe` / `AutoHotkey64_UIA.exe`)
- **PowerShell:** Windows PowerShell 5.1 (`powershell.exe`, required for .NET `UIAutomationClient`)
- **Target app:** Google Antigravity desktop app (`Antigravity.exe`)

## In Testing

- Live color-coded model overlay badge (`AgyModelBadge.exe` + `badge-config.json`), auto-launched via `agyModelSwitch.ahk`.
- Weekly remaining quota prefix (e.g. `84% · Flash Low`) prepended before the model name in the badge, with automatic 1-decimal precision below `3%`.
- Improved badge reliability (two-speed watchdog polling, Z-order self-healing, and transient UIA grace period).
- Clickable quick-switch buttons (`Flash: [Low] [Med] [Orchestrator]`) rendered directly to the right of the live model badge.

## Default Hotkeys

Active only inside `Antigravity.exe`:

| Hotkey | Target |
| --- | --- |
| `F2` | Gemini Helium `Low` |
| `F3` | Gemini Helium `Medium` |
| `F4` | Orchestrator (`Gemini Neon Medium`) |

## Quick Start

1. Keep `agyModelSwitch.ahk` and `Switch-AgyModel.ps1` in the same folder.
2. Run `agyModelSwitch.ahk` directly with **AutoHotkey v2**, **or** include it from your main AHK v2 script:
   ```autohotkey
   #include path\to\agyModelSwitch.ahk
   ```
3. Focus Antigravity and press `F2`, `F3`, or `F4`.

A brief tooltip confirms the switch (or displays the exact error message if a model name wasn't found).

## Customizing Your Favorite Models

When new models roll out, edit `AgyModelSlots` at the top of `agyModelSwitch.ahk`:

```autohotkey
global AgyModelSlots := Map(
    "1", { label: "Gemini Helium Low",          model: "Gemini Helium", level: "Low" },
    "2", { label: "Gemini Helium Medium",       model: "Gemini Helium", level: "Medium" },
    "3", { label: "Orchestrator (Neon Medium)", model: "Orchestrator",  level: "Gemini Neon Medium" }
)
```

You can also change the hotkeys (`F2`, `F3`, `F4`) at the bottom of `agyModelSwitch.ahk`.

- **`model`**: Substring matching the row name in the Antigravity model menu.
- **`level`**: Either the rest of a direct menu item label (e.g. `Gemini Neon Medium` for `Orchestrator Gemini Neon Medium`) or the thinking-effort radio button in the submenu (`Low`, `Medium`, `High`, `Extra High`).

## How It Works

1. `Switch-AgyModel.ps1` reads the current `Select model, current:` button in the Antigravity window and exits immediately if you're already on the target model.
2. If the model menu isn't already open, it clicks the selector button using DPI-aware coordinates.
3. It checks for a direct `MenuItem` match first, waits for the layout to stabilize, hovers briefly (`180 ms`), and clicks.
4. If the model uses a thinking-effort submenu, it hovers over the model row and clicks the matching `RadioButton` (`Low`, `Medium`, etc.).
5. The mouse cursor is restored right after the click.

## Live Model Overlay Badge (Optional)

In addition to hotkeys, you can display a click-through, color-coded pill right next to Antigravity's model selector so the active model is immediately visible before you send a message (and updates automatically when switching conversations or using the dropdown).

1. Build the badge binary once:
   ```powershell
   pwsh -NoProfile -File build-badge.ps1
   ```
   This compiles `%LOCALAPPDATA%\agy-model-switch\AgyModelBadge.exe`.
2. Reload your AHK script — `agyModelSwitch.ahk` automatically starts the badge if the `.exe` exists (disable via `AgyModelBadgeEnabled := false`).
3. Customize position, colors, font size, opacity, or usage display anytime in `badge-config.json` (reloads automatically without restarting):
   - `position`: `"right"` (falls back to `"above"` on narrow windows), `"above"`, `"overlay"`, or `"titlebar"`.
   - `showUsage`: `true`/`false` to prepend the active model group's weekly remaining quota before the model name (reads `antigravity-quota-hook` state if present, otherwise polls `agy usage --json` in the background every `usagePollMinutes`).
   - `usageDecimalThreshold`: shows 1 decimal place below this percentage (default `3.0`, e.g. `2.9%`, `<0.1%`).
   - `usageSeparator`: separator between usage and model name (default `" · "`).
   - `usageStatePath`: optional custom path to `quota-state.json` (auto-detected by default).
   - `showQuickSwitch`: `true`/`false` to show clickable quick-switch buttons (`Flash: [Low] [Med] [Orchestrator]`) to the right of the badge without stealing focus.
   - `quickSwitchItems`: list of `{ "type": "label"|"button", "text": "...", "model": "...", "level": "...", "match": "...", "accentColor": "#...", "gapBefore": <px> }` entries.
   - `rules`: list of `{ "match": "...", "label": "...", "bgColor": "#...", "fgColor": "#...", "borderColor": "#...", "prefix": "..." }` entries (`label` overrides the full displayed text when set).

## Troubleshooting

- If switching fails, the tooltip shows the error and the last result is written to `%TEMP%\agy-model-switch.log`.
- If a model isn't found after an Antigravity update, check the exact visible name in the model menu and update `model` / `level` in `agyModelSwitch.ahk`.
- On Windows, if Antigravity runs with higher integrity than your AHK process, launch your AHK script with `AutoHotkey64_UIA.exe`.

## License

MIT

## More Antigravity Tools
- Browse all tools in the searchable web catalog: [silidev.github.io](https://silidev.github.io/#antigravity)
- Curated GitHub index: [agyTools](https://github.com/silidev/agyTools)
