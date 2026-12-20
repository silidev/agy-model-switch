$ErrorActionPreference = "Stop"

$testFile = $MyInvocation.MyCommand.Path
$testFileName = Split-Path -Leaf $testFile
$repoRoot = Split-Path -Parent (Split-Path -Parent $testFile)
$badgeConfigCs = Join-Path $repoRoot "badge\BadgeConfig.cs"

Add-Type -Path $badgeConfigCs -ReferencedAssemblies @(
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
    Assert-Equals "ResolveStyle_Orchestrator" ([System.Drawing.ColorTranslator]::FromHtml("#6D28D9").ToArgb()) ($sOrch.BgColor.ToArgb())

    $sNeon = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "gemini neon high")
    Assert-Equals "ResolveStyle_NeonCaseInsensitive" ([System.Drawing.ColorTranslator]::FromHtml("#D97706").ToArgb()) ($sNeon.BgColor.ToArgb())

    $sCarbon = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Gemini Carbon High")
    Assert-Equals "ResolveStyle_Carbon" ([System.Drawing.ColorTranslator]::FromHtml("#1D4ED8").ToArgb()) ($sCarbon.BgColor.ToArgb())

    $sHelium = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Gemini Helium Low")
    Assert-Equals "ResolveStyle_Helium" ([System.Drawing.ColorTranslator]::FromHtml("#047857").ToArgb()) ($sHelium.BgColor.ToArgb())

    $sHydrogen = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Gemini Hydrogen")
    Assert-Equals "ResolveStyle_Hydrogen" ([System.Drawing.ColorTranslator]::FromHtml("#047857").ToArgb()) ($sHydrogen.BgColor.ToArgb())

    $sFallback = [AgyModelBadge.BadgeLogic]::ResolveStyle($cfg, "Claude Sonnet")
    Assert-Equals "ResolveStyle_Fallback" ([System.Drawing.ColorTranslator]::FromHtml("#334155").ToArgb()) ($sFallback.BgColor.ToArgb())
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

Test-ParseModelName
Test-ResolveStyle
Test-ComputeBounds

Write-Output "Tests finished: $($script:Passed) passed, $($script:Failed) failed."
if ($script:Failed -gt 0) {
    exit 1
}
