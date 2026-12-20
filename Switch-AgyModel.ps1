param(
    [Parameter(Mandatory = $true)]
    [string]$ModelName,

    [string]$Level = "",

    [string]$WindowHandle = "",

    [string]$LogFile = ""
)

$ErrorActionPreference = "Stop"

function Write-SwitchLog {
    param([string]$Message)
    Write-Output $Message
    if ($LogFile) {
        try {
            $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
            [System.IO.File]::WriteAllText($LogFile, $Message, $utf8NoBom)
        } catch {
            # Ignore secondary log write failures
        }
    }
}

try {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class AgyMouse {
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X; public int Y; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT lpPoint);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);
    public const uint LEFTDOWN = 0x0002;
    public const uint LEFTUP   = 0x0004;
}
"@

    [void][AgyMouse]::SetProcessDPIAware()

    function Get-AgyWindowElement {
        param([string]$HwndText)
        if ($HwndText -match '^\d+$') {
            $hwnd = [IntPtr]::new([long]$HwndText)
            if ($hwnd -ne [IntPtr]::Zero) {
                return [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
            }
        }
        $procs = Get-Process -Name "Antigravity" -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 }
        if (-not $procs) {
            throw "No running Antigravity window found."
        }
        return [System.Windows.Automation.AutomationElement]::FromHandle($procs[0].MainWindowHandle)
    }

    function Get-SelectorButton {
        param([System.Windows.Automation.AutomationElement]$Win)
        $btns = $Win.FindAll(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::Button
            ))
        )
        foreach ($b in $btns) {
            if ($b.Current.Name -and $b.Current.Name.StartsWith("Select model, current:")) {
                return $b
            }
        }
        return $null
    }

    function Get-StableRect {
        param([System.Windows.Automation.AutomationElement]$Element)
        $prev = $null
        for ($i = 0; $i -lt 8; $i++) {
            $r = $Element.Current.BoundingRectangle
            if (-not $r.IsEmpty -and -not [double]::IsInfinity($r.X) -and $r.Width -gt 0 -and $r.Height -gt 0) {
                if ($prev -and
                    [Math]::Abs($r.X - $prev.X) -lt 1 -and
                    [Math]::Abs($r.Y - $prev.Y) -lt 1 -and
                    [Math]::Abs($r.Width - $prev.Width) -lt 1 -and
                    [Math]::Abs($r.Height - $prev.Height) -lt 1) {
                    return $r
                }
                $prev = $r
            }
            Start-Sleep -Milliseconds 60
        }
        return $prev
    }

    function Move-OrClick {
        param(
            [System.Windows.Automation.AutomationElement]$Element,
            [switch]$HoverOnly
        )
        $r = Get-StableRect -Element $Element
        if (-not $r -or $r.IsEmpty -or [double]::IsInfinity($r.X) -or $r.Width -le 0 -or $r.Height -le 0) {
            return $false
        }
        $cx = [int]($r.X + ($r.Width / 2))
        $cy = [int]($r.Y + ($r.Height / 2))
        $oldPos = New-Object AgyMouse+POINT
        [void][AgyMouse]::GetCursorPos([ref]$oldPos)
        [void][AgyMouse]::SetCursorPos($cx, $cy)
        Start-Sleep -Milliseconds 180
        if (-not $HoverOnly) {
            [AgyMouse]::mouse_event([AgyMouse]::LEFTDOWN, 0, 0, 0, [UIntPtr]::Zero)
            Start-Sleep -Milliseconds 50
            [AgyMouse]::mouse_event([AgyMouse]::LEFTUP, 0, 0, 0, [UIntPtr]::Zero)
            Start-Sleep -Milliseconds 120
            [void][AgyMouse]::SetCursorPos($oldPos.X, $oldPos.Y)
        }
        return $true
    }

    function Get-OpenModelMenus {
        param([System.Windows.Automation.AutomationElement]$Win)
        return $Win.FindAll(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::Menu
            ))
        )
    }

    function Find-MenuItemByText {
        param(
            [System.Windows.Automation.AutomationElement]$MenuRoot,
            [string]$PatternText
        )
        $items = $MenuRoot.FindAll(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::MenuItem
            ))
        )
        foreach ($item in $items) {
            $n = $item.Current.Name
            if ($n -and $n -like "*$PatternText*") {
                return $item
            }
        }
        return $null
    }

    function Find-RadioByText {
        param(
            [System.Windows.Automation.AutomationElement]$Win,
            [string]$LevelText
        )
        $radios = $Win.FindAll(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::RadioButton
            ))
        )
        foreach ($r in $radios) {
            $n = $r.Current.Name
            if ($n -and ($n -eq $LevelText -or $n -like "*$LevelText*")) {
                $rect = $r.Current.BoundingRectangle
                if (-not $rect.IsEmpty -and -not [double]::IsInfinity($rect.X) -and $rect.Width -gt 0) {
                    return $r
                }
            }
        }
        return $null
    }

    function Wait-ForModelActive {
        param(
            [System.Windows.Automation.AutomationElement]$Win,
            [string]$TargetPattern,
            [int]$Attempts = 8
        )
        for ($i = 0; $i -lt $Attempts; $i++) {
            Start-Sleep -Milliseconds 100
            $btn = Get-SelectorButton -Win $Win
            if ($btn -and $btn.Current.Name -like "*$TargetPattern*") {
                return $true
            }
        }
        return $false
    }

    $win = Get-AgyWindowElement -HwndText $WindowHandle
    $selectorBtn = Get-SelectorButton -Win $win
    $combinedTarget = if ($Level) { "$ModelName $Level" } else { $ModelName }

    if ($selectorBtn -and $selectorBtn.Current.Name -like "*$combinedTarget*") {
        Write-SwitchLog "ALREADY:$combinedTarget"
        exit 0
    }

    # Open model menu by clicking the selector button if not already open
    $menus = Get-OpenModelMenus -Win $win
    if ($menus.Count -eq 0 -and $selectorBtn) {
        [void](Move-OrClick -Element $selectorBtn)
        for ($i = 0; $i -lt 8; $i++) {
            Start-Sleep -Milliseconds 80
            $menus = Get-OpenModelMenus -Win $win
            if ($menus.Count -gt 0) { break }
        }
    }
    if ($menus.Count -eq 0) {
        throw "Model menu did not open."
    }
    $mainMenu = $menus[0]

    # 1) Try direct MenuItem match first (with polling confirmation)
    $directItem = Find-MenuItemByText -MenuRoot $mainMenu -PatternText $combinedTarget
    if ($directItem) {
        $directName = $directItem.Current.Name
        $dr = $directItem.Current.BoundingRectangle
        if ((Move-OrClick -Element $directItem) -and (Wait-ForModelActive -Win $win -TargetPattern $combinedTarget)) {
            Write-SwitchLog "OK_DIRECT:$directName"
            exit 0
        }
        # One retry if menu stayed open without switching
        $menus = Get-OpenModelMenus -Win $win
        if ($menus.Count -gt 0) {
            $retryItem = Find-MenuItemByText -MenuRoot $menus[0] -PatternText $combinedTarget
            if ($retryItem -and (Move-OrClick -Element $retryItem) -and (Wait-ForModelActive -Win $win -TargetPattern $combinedTarget)) {
                Write-SwitchLog "OK_DIRECT_RETRY:$directName"
                exit 0
            }
        }
        $menusAfter = Get-OpenModelMenus -Win $win
        if ($menusAfter.Count -eq 0) {
            $afterNow = Get-SelectorButton -Win $win
            $afterTxt = if ($afterNow) { $afterNow.Current.Name } else { "NULL" }
            throw "Direct click on '$directName' (@$([int]$dr.X),$([int]$dr.Y) $([int]$dr.Width)x$([int]$dr.Height)) closed menu without switching. Now='$afterTxt'"
        }
    }

    # 2) Submenu match: hover over base model MenuItem, then click RadioButton for Level
    $menus = Get-OpenModelMenus -Win $win
    if ($menus.Count -eq 0 -and $selectorBtn) {
        [void](Move-OrClick -Element $selectorBtn)
        Start-Sleep -Milliseconds 220
        $menus = Get-OpenModelMenus -Win $win
    }
    if ($menus.Count -gt 0 -and $Level) {
        $baseItem = Find-MenuItemByText -MenuRoot $menus[0] -PatternText $ModelName
        if ($baseItem) {
            $baseName = $baseItem.Current.Name
            [void](Move-OrClick -Element $baseItem -HoverOnly)
            for ($i = 0; $i -lt 8; $i++) {
                Start-Sleep -Milliseconds 80
                $radio = Find-RadioByText -Win $win -LevelText $Level
                if ($radio) {
                    $radioName = $radio.Current.Name
                    if ((Move-OrClick -Element $radio) -and (Wait-ForModelActive -Win $win -TargetPattern $combinedTarget)) {
                        Write-SwitchLog "OK_SUB:$baseName -> $radioName"
                        exit 0
                    }
                    Write-SwitchLog "OK_SUB_UNCONFIRMED:$baseName -> $radioName"
                    exit 0
                }
            }
            throw "Level '$Level' not found in submenu for '$ModelName' (base='$baseName')."
        }
    }

    throw "Model '$combinedTarget' not found in model menu."
} catch {
    Write-SwitchLog "ERR:$($_.Exception.Message)"
    exit 1
}
