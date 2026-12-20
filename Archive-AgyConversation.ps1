param(
    [long]$WindowHandle = 0,
    [string]$LogFile = ""
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class AgyArchiveWin32 {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    public const uint MOUSEEVENTF_LEFTUP = 0x0004;
}
"@

function Write-ArchiveLog {
    param([string]$Message)
    if (-not [string]::IsNullOrEmpty($LogFile)) {
        [System.IO.File]::WriteAllText($LogFile, $Message, (New-Object System.Text.UTF8Encoding($false)))
    }
}

function Click-ScreenPoint {
    param([double]$X, [double]$Y)
    $ix = [int][Math]::Round($X)
    $iy = [int][Math]::Round($Y)
    [AgyArchiveWin32]::SetCursorPos($ix, $iy) | Out-Null
    Start-Sleep -Milliseconds 180
    [AgyArchiveWin32]::mouse_event([AgyArchiveWin32]::MOUSEEVENTF_LEFTDOWN, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 40
    [AgyArchiveWin32]::mouse_event([AgyArchiveWin32]::MOUSEEVENTF_LEFTUP, 0, 0, 0, [UIntPtr]::Zero)
}

function Resolve-TargetHwnd {
    param([long]$Requested)
    if ($Requested -gt 0) {
        return [IntPtr]$Requested
    }
    $p = Get-Process -Name "Antigravity" -ErrorAction SilentlyContinue |
        Where-Object { $_.MainWindowHandle -ne 0 } |
        Select-Object -First 1
    if (-not $p) {
        throw "No visible Antigravity window found"
    }
    return $p.MainWindowHandle
}

function Find-MoreActionsButton {
    param([System.Windows.Automation.AutomationElement]$Win)
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button
    )
    $btns = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    foreach ($b in $btns) {
        try {
            if ($b.Current.Name -eq "More actions" -and -not $b.Current.IsOffscreen) {
                return $b
            }
        } catch {
            # Ignore transient UIA disappearance
        }
    }
    return $null
}

function Find-ArchiveMenuItem {
    param([System.Windows.Automation.AutomationElement]$Win, [int]$TimeoutMs = 1500)
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::MenuItem
    )
    $deadline = (Get-Date).AddMilliseconds($TimeoutMs)
    while ((Get-Date) -lt $deadline) {
        $items = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        foreach ($it in $items) {
            try {
                if ($it.Current.Name -eq "Archive" -and -not $it.Current.IsOffscreen) {
                    return $it
                }
            } catch {
                # Ignore transient UIA disappearance
            }
        }
        Start-Sleep -Milliseconds 60
    }
    return $null
}

try {
    [AgyArchiveWin32]::SetProcessDPIAware() | Out-Null
    $hwnd = Resolve-TargetHwnd -Requested $WindowHandle
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    if ($null -eq $win) {
        throw "AutomationElement.FromHandle returned null"
    }

    [AgyArchiveWin32]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 60

    $moreBtn = Find-MoreActionsButton -Win $win
    if ($null -eq $moreBtn) {
        throw "More actions button not found"
    }

    $ec = $null
    if ($moreBtn.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$ec)) {
        $ec.Expand()
    } else {
        $br = $moreBtn.Current.BoundingRectangle
        Click-ScreenPoint -X ($br.X + $br.Width / 2) -Y ($br.Y + $br.Height / 2)
    }

    $archiveItem = Find-ArchiveMenuItem -Win $win -TimeoutMs 1500
    if ($null -eq $archiveItem) {
        throw "Archive menu item not found"
    }

    $inv = $null
    if ($archiveItem.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$inv)) {
        $inv.Invoke()
    } else {
        $ir = $archiveItem.Current.BoundingRectangle
        Click-ScreenPoint -X ($ir.X + $ir.Width / 2) -Y ($ir.Y + $ir.Height / 2)
    }

    Write-ArchiveLog "OK: archived active conversation"
    exit 0
} catch {
    Write-ArchiveLog ("ERROR: " + $_.Exception.Message)
    exit 1
}
