param(
    [string]$OutDir = (Join-Path $env:LOCALAPPDATA "agy-model-switch")
)

$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$exePath = Join-Path $OutDir "AgyModelBadge.exe"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

# Stop any running instance so the target exe is not locked
$running = Get-Process -Name "AgyModelBadge" -ErrorAction SilentlyContinue
if ($running) {
    if (Test-Path $exePath) {
        Start-Process -FilePath $exePath -ArgumentList "--stop" -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue
    }
    $deadline = (Get-Date).AddSeconds(2)
    while ((Get-Process -Name "AgyModelBadge" -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 100
    }
    Get-Process -Name "AgyModelBadge" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}

$srcDir = Join-Path $PSScriptRoot "badge"
$sources = @(
    (Join-Path $srcDir "QuickSwitch.cs"),
    (Join-Path $srcDir "MouseLock.cs"),
    (Join-Path $srcDir "DirectUiaSwitcher.cs"),
    (Join-Path $srcDir "ModelSwitcher.cs"),
    (Join-Path $srcDir "BadgeConfig.cs"),
    (Join-Path $srcDir "UsageTracker.cs"),
    (Join-Path $srcDir "AgyUiaTracker.cs"),
    (Join-Path $srcDir "BadgeForm.cs"),
    (Join-Path $srcDir "Program.cs")
)

$args = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/out:$exePath",
    "/r:System.Windows.Forms.dll",
    "/r:System.Drawing.dll",
    "/r:System.Web.Extensions.dll",
    "/r:$wpfDir\UIAutomationClient.dll",
    "/r:$wpfDir\UIAutomationTypes.dll",
    "/r:$wpfDir\WindowsBase.dll"
) + $sources

$output = & $csc @args 2>&1
if ($LASTEXITCODE -ne 0) {
    $msg = ($output | Out-String).Trim()
    throw "csc.exe failed (exit $LASTEXITCODE):`n$msg"
}

Write-Output "BUILD OK: $exePath"
