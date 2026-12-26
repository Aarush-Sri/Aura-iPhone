param(
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fx "csc.exe"
$wpf = Join-Path $fx "WPF"

if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$refs = @(
    "/r:$wpf\PresentationFramework.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:$fx\System.Xaml.dll",
    "/r:$fx\System.Net.Http.dll",
    "/r:$fx\System.Web.Extensions.dll",
    "/r:$fx\System.Windows.Forms.dll",
    "/r:$fx\System.Drawing.dll"
)

$appOut = Join-Path $root "DesktopBot.exe"
$appSources = @(
    (Join-Path $root "src\Models.cs"),
    (Join-Path $root "src\DotEnvLoader.cs"),
    (Join-Path $root "src\ConfigStore.cs"),
    (Join-Path $root "src\DirectiveParser.cs"),
    (Join-Path $root "src\SpriteEngine.cs"),
    (Join-Path $root "src\CloudAiClient.cs"),
    (Join-Path $root "src\PcmAudioIO.cs"),
    (Join-Path $root "src\AuraVoiceClient.cs"),
    (Join-Path $root "src\AuraAlertClient.cs"),
    (Join-Path $root "src\GlobalHotkey.cs"),
    (Join-Path $root "src\UiTheme.cs"),
    (Join-Path $root "src\SettingsWindow.cs"),
    (Join-Path $root "src\MainWindow.cs"),
    (Join-Path $root "src\TrayManager.cs"),
    (Join-Path $root "src\Program.cs")
)

$appRefs = $refs + @(
    "/r:$fx\System.Runtime.dll"
)

Write-Host "Building DesktopBot.exe..." -ForegroundColor Cyan
$manifest = Join-Path $root "app.manifest"
& $csc /nologo /target:winexe /optimize+ /win32manifest:$manifest /out:$appOut @appRefs @appSources
if ($LASTEXITCODE -ne 0) {
    throw "Compilation of DesktopBot.exe failed."
}
Write-Host "Built: $appOut" -ForegroundColor Green

if (-not $SkipTests) {
    $testDir = Join-Path $root "tests\bin"
    if (-not (Test-Path $testDir)) {
        New-Item -ItemType Directory -Path $testDir | Out-Null
    }
    $testExe = Join-Path $testDir "BotUnitTests.exe"
    $testSources = @(
        (Join-Path $root "src\Models.cs"),
        (Join-Path $root "src\DotEnvLoader.cs"),
        (Join-Path $root "src\ConfigStore.cs"),
        (Join-Path $root "src\DirectiveParser.cs"),
        (Join-Path $root "src\SpriteEngine.cs"),
        (Join-Path $root "src\CloudAiClient.cs"),
        (Join-Path $root "src\PcmAudioIO.cs"),
        (Join-Path $root "src\AuraVoiceClient.cs"),
        (Join-Path $root "src\AuraAlertClient.cs"),
        (Join-Path $root "src\GlobalHotkey.cs"),
        (Join-Path $root "src\UiTheme.cs"),
        (Join-Path $root "tests\BotUnitTests.cs")
    )

    Write-Host "Building BotUnitTests.exe..." -ForegroundColor Cyan
    & $csc /nologo /target:exe /out:$testExe @refs @testSources
    if ($LASTEXITCODE -ne 0) {
        throw "Compilation of BotUnitTests.exe failed."
    }

    Write-Host "Running unit tests..." -ForegroundColor Cyan
    & $testExe
    if ($LASTEXITCODE -ne 0) {
        throw "Unit tests failed."
    }
}
