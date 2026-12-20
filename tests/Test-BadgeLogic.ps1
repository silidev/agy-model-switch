$ErrorActionPreference = "Stop"

$testFile = $MyInvocation.MyCommand.Path
$testFileName = Split-Path -Leaf $testFile
$repoRoot = Split-Path -Parent (Split-Path -Parent $testFile)
$badgeConfigCs = Join-Path $repoRoot "badge\BadgeConfig.cs"
$usageTrackerCs = Join-Path $repoRoot "badge\UsageTracker.cs"

Add-Type -Path @($badgeConfigCs, $usageTrackerCs) -ReferencedAssemblies @(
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

Test-ParseModelName
Test-ResolveStyle
Test-ComputeBounds
Test-FormatUsagePercent
Test-CombineUsageAndModel
Test-ParseAndSelectQuotaState
Test-ParseAgyUsageJson
Test-IsRectInsideWindow
Test-ShouldHoldLastSnapshot

Write-Output "Tests finished: $($script:Passed) passed, $($script:Failed) failed."
if ($script:Failed -gt 0) {
    exit 1
}
