param(
    [Parameter(Mandatory)][ValidateSet('app-full-screen', 'app-restores-window', 'control')][string]$Scenario,
    [int]$TimeoutSeconds = 120
)
$ErrorActionPreference = 'Stop'

$exe = Get-ChildItem -Path (Join-Path $PSScriptRoot '..\bin\Release') -Recurse -Filter 'FullScreenClickRepro.exe' | Select-Object -First 1
if ($null -eq $exe) { throw 'FullScreenClickRepro.exe was not built.' }

$resultsDirectory = Join-Path $PSScriptRoot "..\results\$Scenario"
New-Item -ItemType Directory -Force -Path $resultsDirectory | Out-Null
$resultsDirectory = (Resolve-Path $resultsDirectory).Path
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $resultsDirectory '*')

$env:REPRO_SCENARIO = $Scenario
$env:REPRO_RESULTS_DIR = $resultsDirectory
$process = Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName -PassThru
if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
    $process.Kill()
    Write-Output "::error::The $Scenario scenario did not finish within $TimeoutSeconds seconds."
}

foreach ($name in 'marker.txt', 'error.txt') {
    $path = Join-Path $resultsDirectory $name
    if (Test-Path $path) { Get-Content $path }
}
