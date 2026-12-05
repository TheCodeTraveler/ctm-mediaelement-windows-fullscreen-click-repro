param(
    [Parameter(Mandatory)][ValidateSet('app-full-screen', 'app-restores-window', 'control')][string[]]$Scenarios
)
$ErrorActionPreference = 'Stop'

# What each scenario must show with CommunityToolkit.Maui.MediaElement 12.0.0.
# app-full-screen and app-restores-window show the bug (the job that reproduces the bug); control shows correct behavior (the control job).
# Window: FullScreen, or Windowed (any other presenter). Video: Popup (shown full screen) or Page (in the page).
$expectations = @{
    'app-full-screen' = @(
        @{ Step = 'start';                               Window = 'Windowed';   Video = 'Page';  Note = 'the app starts windowed' },
        @{ Step = 'the app made the window full screen'; Window = 'FullScreen'; Video = 'Page';  Note = 'the app runs full screen, like a kiosk' },
        @{ Step = 'click 1';                             Window = 'Windowed';   Video = 'Page';  Note = 'BUG: the window left full screen and the video was not enlarged' },
        @{ Step = 'click 2';                             Window = 'FullScreen'; Video = 'Popup'; Note = 'the video is enlarged only on the second click' },
        @{ Step = 'click 3';                             Window = 'Windowed';   Video = 'Page';  Note = 'BUG: the app that ran full screen ends windowed' }
    )
    'app-restores-window' = @(
        @{ Step = 'start';                        Window = 'Windowed';   Video = 'Page';  Note = 'the app starts windowed' },
        @{ Step = 'click 1';                      Window = 'FullScreen'; Video = 'Popup'; Note = 'correct' },
        @{ Step = 'the app restored the window';  Window = 'Windowed';   Video = 'Popup'; Note = 'the video is still full screen' },
        @{ Step = 'click 2';                      Window = 'FullScreen'; Video = 'Popup'; Note = 'BUG: the window went back to full screen and the video stayed full screen' },
        @{ Step = 'click 3';                      Window = 'Windowed';   Video = 'Page';  Note = 'leaving full screen took a second click' }
    )
    'control' = @(
        @{ Step = 'start';   Window = 'Windowed';   Video = 'Page';  Note = 'the app starts windowed' },
        @{ Step = 'click 1'; Window = 'FullScreen'; Video = 'Popup'; Note = 'correct' },
        @{ Step = 'click 2'; Window = 'Windowed';   Video = 'Page';  Note = 'correct' }
    )
}

function Get-WindowState($step) { if ($step.windowPresenter -eq 'FullScreen') { 'FullScreen' } else { 'Windowed' } }

function Get-VideoState($step) {
    if ($step.isVideoInFullScreenPopup -and -not $step.isVideoInPage) { 'Popup' }
    elseif ($step.isVideoInPage -and -not $step.isVideoInFullScreenPopup) { 'Page' }
    else { "Unknown (page=$($step.isVideoInPage), popup=$($step.isVideoInFullScreenPopup))" }
}

$summary = @('| Scenario | Step | Expected | Observed | Result |', '| --- | --- | --- | --- | --- |')
$allAsExpected = $true

foreach ($scenario in $Scenarios) {
    $path = Join-Path $PSScriptRoot "..\results\$scenario\results.json"
    if (-not (Test-Path $path)) {
        $errorPath = Join-Path $PSScriptRoot "..\results\$scenario\error.txt"
        $observed = if (Test-Path $errorPath) { 'no results.json: ' + ((Get-Content $errorPath -TotalCount 1) -replace '\|', '/') } else { 'no results.json (the app did not run or crashed)' }
        $summary += "| $scenario | - | results.json | $observed | UNEXPECTED |"
        $allAsExpected = $false
        continue
    }

    $results = Get-Content $path -Raw | ConvertFrom-Json
    if ($results.scenario -ne $scenario) {
        $summary += "| $scenario | - | scenario $scenario | scenario $($results.scenario) | UNEXPECTED |"
        $allAsExpected = $false
        continue
    }

    foreach ($expectation in $expectations[$scenario]) {
        $step = $results.steps | Where-Object { $_.step -eq $expectation.Step } | Select-Object -First 1
        if ($null -eq $step) {
            $summary += "| $scenario | $($expectation.Step) | $($expectation.Window), video in $($expectation.Video) | step missing | UNEXPECTED |"
            $allAsExpected = $false
            continue
        }

        $window = Get-WindowState $step
        $video = Get-VideoState $step
        $isAsExpected = ($window -eq $expectation.Window) -and ($video -eq $expectation.Video)

        # A click step counts only when the button really received that click and the click changed something
        if ($expectation.Step -match '^click (\d+)$') {
            $isAsExpected = $isAsExpected -and ($step.clicksReceived -eq [int]$Matches[1]) -and $step.didStepChangeAnything
        }

        $allAsExpected = $allAsExpected -and $isAsExpected
        $observed = "$window ($($step.windowPresenter)), video in $video ($($step.videoWidth)x$($step.videoHeight) of $($step.screenWidth)x$($step.screenHeight)), icon $($step.buttonIcon), clicks $($step.clicksReceived)"
        $summary += "| $scenario | $($expectation.Step) | $($expectation.Window), video in $($expectation.Video): $($expectation.Note) | $observed | $(if ($isAsExpected) { 'as expected' } else { 'UNEXPECTED' }) |"
    }

    $summary += "| $scenario | versions | | MediaElement $($results.mediaElementVersion), Maui.Controls $($results.mauiControlsVersion), app window in the foreground: $($results.isAppWindowInTheForeground) | |"
}

$summary += ''
$summary += $(if ($allAsExpected) { 'Green: every scenario matched its expectation.' } else { 'Red: a scenario did not match its expectation.' })
$summary | Write-Host
if ($env:GITHUB_STEP_SUMMARY) { $summary | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }
if (-not $allAsExpected) { exit 1 }
exit 0
