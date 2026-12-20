#Requires AutoHotkey v2.0

; === Antigravity quick model switcher (AHK v2) ===
; Standalone or `#include`able from your main AHK v2 script.
; Update `AgyModelSlots` below whenever new models or thinking levels roll out.
global AgyModelSwitchScript := A_ScriptDir "\Switch-AgyModel.ps1"
global AgyModelBadgeEnabled := true
global AgyModelBadgeExe := EnvGet("LOCALAPPDATA") "\agy-model-switch\AgyModelBadge.exe"
global AgyModelBadgeConfig := A_ScriptDir "\badge-config.json"
global AgyModelSlots := Map(
    "1", { label: "Gemini Helium Low",          model: "Gemini Helium", level: "Low" },
    "2", { label: "Gemini Helium Medium",       model: "Gemini Helium", level: "Medium" },
    "3", { label: "Orchestrator (Neon Medium)", model: "Orchestrator",  level: "Gemini Neon Medium" }
)

EnsureAgyModelBadge() {
    global AgyModelBadgeEnabled, AgyModelBadgeExe, AgyModelBadgeConfig
    if !AgyModelBadgeEnabled
        return
    if !FileExist(AgyModelBadgeExe)
        return
    if ProcessExist("AgyModelBadge.exe")
        return
    try {
        cmd := Format('"{1}" --config "{2}"', AgyModelBadgeExe, AgyModelBadgeConfig)
        Run(cmd, , "Hide")
    } catch {
        ; Ignore badge auto-start errors
    }
}

EnsureAgyModelBadge()

SwitchAgyModel(slotKey) {
    global AgyModelSlots, AgyModelSwitchScript
    if !AgyModelSlots.Has(slotKey)
        return
    slot := AgyModelSlots[slotKey]
    hwnd := WinActive("A")
    ToolTip("Switching to " slot.label "...")

    logFile := A_Temp "\agy-model-switch.log"
    try FileDelete(logFile)
    cmd := Format(
        'powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "{1}" -ModelName "{2}" -Level "{3}" -WindowHandle "{4}" -LogFile "{5}"',
        AgyModelSwitchScript, slot.model, slot.level, hwnd, logFile
    )
    try {
        exitCode := RunWait(cmd, , "Hide")
        out := FileExist(logFile) ? Trim(FileRead(logFile, "UTF-8")) : ""
        if (exitCode = 0) {
            ToolTip(slot.label " ✓")
        } else {
            ToolTip("Model switch failed:`n" (out != "" ? out : "Exit " exitCode))
        }
    } catch as e {
        ToolTip("Model switch error:`n" e.Message)
    }
    SetTimer(() => ToolTip(), -2200)
}

#HotIf WinActive("ahk_exe Antigravity.exe")
F2::SwitchAgyModel("1")
F3::SwitchAgyModel("2")
F4::SwitchAgyModel("3")
#HotIf
