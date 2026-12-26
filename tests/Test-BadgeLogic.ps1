$ErrorActionPreference = "Stop"

$testFile = $MyInvocation.MyCommand.Path
$testFileName = Split-Path -Leaf $testFile
$repoRoot = Split-Path -Parent (Split-Path -Parent $testFile)
$badgeConfigCs = Join-Path $repoRoot "badge\BadgeConfig.cs"
$quickSwitchCs = Join-Path $repoRoot "badge\QuickSwitch.cs"
$usageTrackerCs = Join-Path $repoRoot "badge\UsageTracker.cs"

Add-Type -Path @($quickSwitchCs, $badgeConfigCs, $usageTrackerCs) -ReferencedAssemblies @(
    "System.Drawing.dll",
    "System.Web.Extensions.dll"
)

$script:Passed = 0
$script:Failed = 0

function Assert-Equals {
    param(
        [string]$TestName,
        $Expected,
        $Actual
    )
    if ($Expected -eq $Actual) {
        $script:Passed++
    } else {
        $script:Failed++
        Write-Error "FAIL [$TestName] in $testFileName ($testFile): Expected <$Expected>, Actual <$Actual>"
    }
}

function Test-ParseModelName {
    Assert-Equals "ParseModelName_Standard" "Gemini Helium Low" ([AgyModelBadge.BadgeLogic]::ParseModelName("Select model, current: Gemini Helium Low"))
    Assert-Equals "ParseModelName_RunningSuffix" "Orchestrator Gemini Neon Medium" ([AgyModelBadge.BadgeLogic]::ParseModelName("Select model, current: Orchestrator Gemini Neon Medium. Applies to /btw and messages sent after this turn"))
    Assert-Equals "ParseModelName_Unrelated" "" ([AgyModelBadge.BadgeLogic]::ParseModelName("Add Context"))
    Assert-Equals "ParseModelName_Empty" "" ([AgyModelBadge.BadgeLogic]::ParseModelName(""))
}

function Test-ResolveStyle {
    $cfg = [AgyModelBadge.BadgeConfig]::CreateDefault()

    $sOrch = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Orchestrator Gemini Neon Medium")
    Assert-Equals "ResolveStyle_Orchestrator" ([System.Drawing.ColorTranslator]::FromHtml("#5B4B8A").ToArgb()) ($sOrch.BgColor.ToArgb())
    Assert-Equals "FormatDisplayText_Orchestrator" "Orchestrator" ([AgyModelBadge.BadgeLogic]::FormatDisplayText($sOrch, "Orchestrator Gemini Neon Medium"))

    $sHeliumLow = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Gemini Helium Low")
    Assert-Equals "ResolveStyle_HeliumLow" ([System.Drawing.ColorTranslator]::FromHtml("#475569").ToArgb()) ($sHeliumLow.BgColor.ToArgb())
    Assert-Equals "FormatDisplayText_HeliumLow" "Flash Low" ([AgyModelBadge.BadgeLogic]::FormatDisplayText($sHeliumLow, "Gemini Helium Low"))

    $sHeliumLowParens = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Gemini Helium (Low)")
    Assert-Equals "FormatDisplayText_HeliumLowParens" "Flash Low" ([AgyModelBadge.BadgeLogic]::FormatDisplayText($sHeliumLowParens, "Gemini Helium (Low)"))

    $sHeliumMed = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Gemini Helium Medium")
    Assert-Equals "ResolveStyle_HeliumMedium" ([System.Drawing.ColorTranslator]::FromHtml("#3B6EA5").ToArgb()) ($sHeliumMed.BgColor.ToArgb())
    Assert-Equals "FormatDisplayText_HeliumMedium" "Flash Medium" ([AgyModelBadge.BadgeLogic]::FormatDisplayText($sHeliumMed, "Gemini Helium Medium"))

    $sNeon = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "gemini neon high")
    Assert-Equals "ResolveStyle_NeonCaseInsensitive" ([System.Drawing.ColorTranslator]::FromHtml("#8C6239").ToArgb()) ($sNeon.BgColor.ToArgb())

    $sCarbon = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Gemini Carbon High")
    Assert-Equals "ResolveStyle_Carbon" ([System.Drawing.ColorTranslator]::FromHtml("#2E4A7D").ToArgb()) ($sCarbon.BgColor.ToArgb())

    $sFallback = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Claude Sonnet")
    Assert-Equals "ResolveStyle_Fallback" ([System.Drawing.ColorTranslator]::FromHtml("#334155").ToArgb()) ($sFallback.BgColor.ToArgb())
    Assert-Equals "FormatDisplayText_Fallback" "Claude Sonnet" ([AgyModelBadge.BadgeLogic]::FormatDisplayText($sFallback, "Claude Sonnet"))
}

function Test-ComputeBounds {
    $winRect = New-Object System.Drawing.Rectangle(0, 0, 1200, 800)
    $btnRect = New-Object System.Drawing.Rectangle(400, 700, 260, 40)
    $badgeSize = New-Object System.Drawing.Size(180, 28)

    $bRight = [AgyModelBadge.BadgeLogic]::ComputeBounds("right", $btnRect, $winRect, $badgeSize, 10, 0)
    Assert-Equals "ComputeBounds_Right_X" 670 $bRight.X
    Assert-Equals "ComputeBounds_Right_Y" 706 $bRight.Y

    $narrowWin = New-Object System.Drawing.Rectangle(0, 0, 750, 800)
    $bFallback = [AgyModelBadge.BadgeLogic]::ComputeBounds("right", $btnRect, $narrowWin, $badgeSize, 10, 0)
    Assert-Equals "ComputeBounds_RightNarrowFallback_X" 410 $bFallback.X
    Assert-Equals "ComputeBounds_RightNarrowFallback_Y" 666 $bFallback.Y

    $bAbove = [AgyModelBadge.BadgeLogic]::ComputeBounds("above", $btnRect, $winRect, $badgeSize, 0, 0)
    Assert-Equals "ComputeBounds_Above_X" 400 $bAbove.X
    Assert-Equals "ComputeBounds_Above_Y" 666 $bAbove.Y

    $bOverlay = [AgyModelBadge.BadgeLogic]::ComputeBounds("overlay", $btnRect, $winRect, $badgeSize, 0, 0)
    Assert-Equals "ComputeBounds_Overlay_X" 440 $bOverlay.X
    Assert-Equals "ComputeBounds_Overlay_Y" 706 $bOverlay.Y

    $bTitle = [AgyModelBadge.BadgeLogic]::ComputeBounds("titlebar", $btnRect, $winRect, $badgeSize, 0, 0)
    Assert-Equals "ComputeBounds_Titlebar_X" 510 $bTitle.X
    Assert-Equals "ComputeBounds_Titlebar_Y" 8 $bTitle.Y
}

function Test-FormatUsagePercent {
    Assert-Equals "FormatUsage_84" "84%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(0.8408, 3.0))
    Assert-Equals "FormatUsage_3Exact" "3%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(0.03, 3.0))
    Assert-Equals "FormatUsage_296RoundsTo3" "3%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(0.0296, 3.0))
    Assert-Equals "FormatUsage_294" "2.9%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(0.0294, 3.0))
    Assert-Equals "FormatUsage_15" "1.5%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(0.015, 3.0))
    Assert-Equals "FormatUsage_Tiny" "<0.1%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(0.0004, 3.0))
    Assert-Equals "FormatUsage_Zero" "0%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(0.0, 3.0))
    Assert-Equals "FormatUsage_Full" "100%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(1.0, 3.0))
    Assert-Equals "FormatUsage_Negative" "0%" ([AgyModelBadge.UsageLogic]::FormatUsagePercent(-0.1, 3.0))
}

function Test-CombineUsageAndModel {
    Assert-Equals "Combine_Both" "84% · Flash Low" ([AgyModelBadge.UsageLogic]::CombineUsageAndModel("84%", "Flash Low", " · "))
    Assert-Equals "Combine_NoUsage" "Flash Low" ([AgyModelBadge.UsageLogic]::CombineUsageAndModel("", "Flash Low", " · "))
    Assert-Equals "Combine_NoModel" "84%" ([AgyModelBadge.UsageLogic]::CombineUsageAndModel("84%", "", " · "))
}

function Test-ParseAndSelectQuotaState {
    $json = @'
{
  "groups": {
    "Gemini Models": {
      "groupName": "Gemini Models",
      "weekly": { "remainingFraction": 0.8408 },
      "measuredAt": "2026-12-20T12:18:19.531Z"
    },
    "Claude and GPT models": {
      "groupName": "Claude and GPT models",
      "weekly": { "remainingFraction": 0.52 },
      "measuredAt": "2026-12-20T12:18:19.531Z"
    }
  }
}
'@
    $groups = [AgyModelBadge.UsageLogic]::ParseQuotaStateJson($json)
    Assert-Equals "ParseQuotaState_Count" 2 $groups.Count

    $geminiFrac = [AgyModelBadge.UsageLogic]::SelectWeeklyFraction($groups, "Gemini Helium Low")
    Assert-Equals "SelectWeekly_Gemini" 0.8408 ([double]$geminiFrac)

    $orchFrac = [AgyModelBadge.UsageLogic]::SelectWeeklyFraction($groups, "Orchestrator Gemini Neon Medium")
    Assert-Equals "SelectWeekly_Orchestrator" 0.8408 ([double]$orchFrac)

    $claudeFrac = [AgyModelBadge.UsageLogic]::SelectWeeklyFraction($groups, "Claude Sonnet 5.5")
    Assert-Equals "SelectWeekly_Claude" 0.52 ([double]$claudeFrac)
}

function Test-ParseAgyUsageJson {
    $json = @'
{
  "command": {
    "name": "usage",
    "data": {
      "groups": [
        {
          "name": "Gemini Models",
          "buckets": [
            { "window": "weekly", "remaining_fraction": 0.77 },
            { "window": "5h", "remaining_fraction": 0.41 }
          ]
        },
        {
          "name": "Claude and GPT models",
          "buckets": [
            { "window": "weekly", "remaining_fraction": 0.95 },
            { "window": "5h", "remaining_fraction": 1 }
          ]
        }
      ]
    }
  }
}
'@
    $groups = [AgyModelBadge.UsageLogic]::ParseAgyUsageJson($json, [DateTime]::UtcNow)
    Assert-Equals "ParseAgyUsage_Count" 2 $groups.Count
    Assert-Equals "ParseAgyUsage_Gemini" 0.77 ([double][AgyModelBadge.UsageLogic]::SelectWeeklyFraction($groups, "Gemini Neon"))
    Assert-Equals "ParseAgyUsage_Claude" 0.95 ([double][AgyModelBadge.UsageLogic]::SelectWeeklyFraction($groups, "Claude Opus"))
}

function Test-IsRectInsideWindow {
    $win = New-Object System.Drawing.Rectangle(100, 100, 1000, 700)
    $inside = New-Object System.Drawing.Rectangle(300, 600, 200, 40)
    $zero = New-Object System.Drawing.Rectangle(300, 600, 0, 40)
    $offscreen = New-Object System.Drawing.Rectangle(2000, 600, 200, 40)
    $partial = New-Object System.Drawing.Rectangle(1050, 600, 200, 40)

    Assert-Equals "RectInside_Valid" $true ([AgyModelBadge.BadgeLogic]::IsRectInsideWindow($inside, $win))
    Assert-Equals "RectInside_ZeroWidth" $false ([AgyModelBadge.BadgeLogic]::IsRectInsideWindow($zero, $win))
    Assert-Equals "RectInside_Offscreen" $false ([AgyModelBadge.BadgeLogic]::IsRectInsideWindow($offscreen, $win))
    Assert-Equals "RectInside_Partial" $true ([AgyModelBadge.BadgeLogic]::IsRectInsideWindow($partial, $win))
}

function Test-ShouldHoldLastSnapshot {
    $now = [DateTime]::UtcNow
    Assert-Equals "Hold_WithinGrace" $true ([AgyModelBadge.BadgeLogic]::ShouldHoldLastSnapshot($true, $now.AddMilliseconds(-800), $now, 1500))
    Assert-Equals "Hold_ExpiredGrace" $false ([AgyModelBadge.BadgeLogic]::ShouldHoldLastSnapshot($true, $now.AddMilliseconds(-1800), $now, 1500))
    Assert-Equals "Hold_DifferentWindow" $false ([AgyModelBadge.BadgeLogic]::ShouldHoldLastSnapshot($false, $now.AddMilliseconds(-200), $now, 1500))
    Assert-Equals "Hold_MinValue" $false ([AgyModelBadge.BadgeLogic]::ShouldHoldLastSnapshot($true, [DateTime]::MinValue, $now, 1500))
}

function Test-QuickSwitchDefaultsAndActive {
    $cfg = [AgyModelBadge.BadgeConfig]::CreateDefault()
    Assert-Equals "QuickSwitch_DefaultEnabled" $true $cfg.ShowQuickSwitch
    Assert-Equals "QuickSwitch_DefaultCount" 6 $cfg.QuickSwitchItems.Count
    Assert-Equals "QuickSwitch_Item0Type" "label" $cfg.QuickSwitchItems[0].Type
    Assert-Equals "QuickSwitch_Item0Text" "Flash:" $cfg.QuickSwitchItems[0].Text
    Assert-Equals "QuickSwitch_Item1Text" "Low" $cfg.QuickSwitchItems[1].Text
    Assert-Equals "QuickSwitch_Item2Text" "Med" $cfg.QuickSwitchItems[2].Text
    Assert-Equals "QuickSwitch_Item3Text" "Orchestrator" $cfg.QuickSwitchItems[3].Text
    Assert-Equals "QuickSwitch_Item4Text" "Sonnet" $cfg.QuickSwitchItems[4].Text
    Assert-Equals "QuickSwitch_Item5Type" "action" $cfg.QuickSwitchItems[5].Type
    Assert-Equals "QuickSwitch_Item5Text" "Archive" $cfg.QuickSwitchItems[5].Text
    Assert-Equals "QuickSwitch_Item5Action" "archive" $cfg.QuickSwitchItems[5].Action
    Assert-Equals "QuickSwitch_Item5IsAction" $true ([AgyModelBadge.QuickSwitchLogic]::IsActionItem($cfg.QuickSwitchItems[5]))
    Assert-Equals "QuickSwitch_SonnetActive" $true ([AgyModelBadge.QuickSwitchLogic]::IsItemActive($cfg.QuickSwitchItems[4], "Claude Sonnet 5.5 Medium"))
    Assert-Equals "QuickSwitch_Item1NotAction" $false ([AgyModelBadge.QuickSwitchLogic]::IsActionItem($cfg.QuickSwitchItems[1]))

    Assert-Equals "QuickSwitch_LabelNotActive" $false ([AgyModelBadge.QuickSwitchLogic]::IsItemActive($cfg.QuickSwitchItems[0], "Gemini Helium Low"))
    Assert-Equals "QuickSwitch_LowActive" $true ([AgyModelBadge.QuickSwitchLogic]::IsItemActive($cfg.QuickSwitchItems[1], "Gemini Helium Low"))
    Assert-Equals "QuickSwitch_LowInactiveOnMed" $false ([AgyModelBadge.QuickSwitchLogic]::IsItemActive($cfg.QuickSwitchItems[1], "Gemini Helium Medium"))
    Assert-Equals "QuickSwitch_MedActive" $true ([AgyModelBadge.QuickSwitchLogic]::IsItemActive($cfg.QuickSwitchItems[2], "Gemini Helium Medium"))
    Assert-Equals "QuickSwitch_OrchActive" $true ([AgyModelBadge.QuickSwitchLogic]::IsItemActive($cfg.QuickSwitchItems[3], "Orchestrator Gemini Neon Medium"))
    Assert-Equals "QuickSwitch_ArchiveNeverActive" $false ([AgyModelBadge.QuickSwitchLogic]::IsItemActive($cfg.QuickSwitchItems[5], "Gemini Helium Low"))
}

function Test-QuickSwitchLayoutAndHitTest {
    $items = [AgyModelBadge.QuickSwitchLogic]::CreateDefaultItems()
    $badgeSize = New-Object System.Drawing.Size(140, 28)
    $measure = [Func[string, bool, System.Drawing.Size]]{
        param($txt, $isBtn)
        return New-Object System.Drawing.Size(($txt.Length * 7), 16)
    }
    $layout = [AgyModelBadge.QuickSwitchLogic]::ComputeLayout($badgeSize, $items, $measure)
    Assert-Equals "QuickSwitch_LayoutElemCount" 7 $layout.Elements.Count
    Assert-Equals "QuickSwitch_GripWidthPositive" $true ($layout.GripRect.Width -gt 0)
    Assert-Equals "QuickSwitch_GripLeftOfBadge" $true ($layout.GripRect.Right -le $layout.BadgeRect.Left)
    Assert-Equals "QuickSwitch_BadgeIsNotButton" $false $layout.Elements[0].IsButton
    Assert-Equals "QuickSwitch_LabelIsNotButton" $false $layout.Elements[1].IsButton
    Assert-Equals "QuickSwitch_Btn1IsButton" $true $layout.Elements[2].IsButton
    Assert-Equals "QuickSwitch_ArchiveIsButton" $true $layout.Elements[6].IsButton
    Assert-Equals "QuickSwitch_TotalWidthGtBadge" $true ($layout.TotalSize.Width -gt 142)

    $gripCenter = New-Object System.Drawing.Point(($layout.GripRect.X + 4), ($layout.GripRect.Y + 4))
    Assert-Equals "HitTestGrip_Inside" $true ([AgyModelBadge.QuickSwitchLogic]::HitTestGrip($layout, $gripCenter))
    Assert-Equals "HitTestGrip_NotButton" -1 ([AgyModelBadge.QuickSwitchLogic]::HitTestButton($layout, $gripCenter))

    $badgeCenter = New-Object System.Drawing.Point(($layout.BadgeRect.X + 20), ($layout.BadgeRect.Y + 10))
    Assert-Equals "HitTest_BadgeTransparent" -1 ([AgyModelBadge.QuickSwitchLogic]::HitTestButton($layout, $badgeCenter))
    Assert-Equals "HitTestGrip_BadgeFalse" $false ([AgyModelBadge.QuickSwitchLogic]::HitTestGrip($layout, $badgeCenter))

    $labelRect = $layout.Elements[1].Bounds
    $labelCenter = New-Object System.Drawing.Point(($labelRect.X + 4), ($labelRect.Y + 4))
    Assert-Equals "HitTest_LabelTransparent" -1 ([AgyModelBadge.QuickSwitchLogic]::HitTestButton($layout, $labelCenter))

    $lowRect = $layout.Elements[2].Bounds
    $lowCenter = New-Object System.Drawing.Point(($lowRect.X + 4), ($lowRect.Y + 4))
    Assert-Equals "HitTest_LowButton" 1 ([AgyModelBadge.QuickSwitchLogic]::HitTestButton($layout, $lowCenter))

    $orchRect = $layout.Elements[4].Bounds
    $orchCenter = New-Object System.Drawing.Point(($orchRect.X + 4), ($orchRect.Y + 4))
    Assert-Equals "HitTest_OrchButton" 3 ([AgyModelBadge.QuickSwitchLogic]::HitTestButton($layout, $orchCenter))

    $unpinRect = $layout.Elements[6].Bounds
    $unpinCenter = New-Object System.Drawing.Point(($unpinRect.X + 4), ($unpinRect.Y + 4))
    Assert-Equals "HitTest_ArchiveButton" 5 ([AgyModelBadge.QuickSwitchLogic]::HitTestButton($layout, $unpinCenter))
}

function Test-ResolveActionHotkey {
    $unpin = [AgyModelBadge.QuickSwitchLogic]::ResolveActionHotkey("unpin")
    Assert-Equals "ResolveActionHotkey_UnpinLabel" "Alt+Shift+P" $unpin.Label
    Assert-Equals "ResolveActionHotkey_UnpinKey" ([byte]0x50) $unpin.Key
    Assert-Equals "ResolveActionHotkey_UnpinModCount" 2 $unpin.Modifiers.Length
    Assert-Equals "ResolveActionHotkey_UnpinMod0" ([byte]0x12) $unpin.Modifiers[0]
    Assert-Equals "ResolveActionHotkey_UnpinMod1" ([byte]0x10) $unpin.Modifiers[1]

    $pin = [AgyModelBadge.QuickSwitchLogic]::ResolveActionHotkey("PIN")
    Assert-Equals "ResolveActionHotkey_PinLabel" "Alt+Shift+P" $pin.Label

    $archive = [AgyModelBadge.QuickSwitchLogic]::ResolveActionHotkey("archive")
    Assert-Equals "ResolveActionHotkey_ArchiveLabel" "Ctrl+Alt+A" $archive.Label
    Assert-Equals "ResolveActionHotkey_ArchiveKey" ([byte]0x41) $archive.Key
    Assert-Equals "ResolveActionHotkey_ArchiveModCount" 2 $archive.Modifiers.Length
    Assert-Equals "ResolveActionHotkey_ArchiveMod0" ([byte]0x11) $archive.Modifiers[0]
    Assert-Equals "ResolveActionHotkey_ArchiveMod1" ([byte]0x12) $archive.Modifiers[1]

    Assert-Equals "ResolveActionHotkey_Unknown" $null ([AgyModelBadge.QuickSwitchLogic]::ResolveActionHotkey("unknown"))
    Assert-Equals "ResolveActionHotkey_Empty" $null ([AgyModelBadge.QuickSwitchLogic]::ResolveActionHotkey(""))
}

Test-ParseModelName
Test-ResolveStyle
Test-ComputeBounds
Test-FormatUsagePercent
Test-CombineUsageAndModel
Test-ParseAndSelectQuotaState
Test-ParseAgyUsageJson
Test-IsRectInsideWindow
Test-ShouldHoldLastSnapshot
Test-QuickSwitchDefaultsAndActive
Test-QuickSwitchLayoutAndHitTest
Test-ResolveActionHotkey

Write-Output "Tests finished: $($script:Passed) passed, $($script:Failed) failed."
if ($script:Failed -gt 0) {
    exit 1
}
