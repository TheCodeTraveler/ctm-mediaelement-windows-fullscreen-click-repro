<#
.SYNOPSIS
    One command: builds the app, runs the scenarios and checks the results.
    Needs Windows x64, PowerShell, the .NET SDK from global.json and the MAUI workload (dotnet workload install maui).
.EXAMPLE
    .\eng\repro.ps1
    .\eng\repro.ps1 -Scenarios app-full-screen,app-restores-window
#>
param(
    [ValidateSet('All', 'Build', 'Run', 'Assert')][string]$Phase = 'All',
    [ValidateSet('app-full-screen', 'app-restores-window', 'control')][string[]]$Scenarios = @('app-full-screen', 'app-restores-window', 'control')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

if ($Phase -in 'All', 'Build') {
    dotnet build (Join-Path $root 'FullScreenClickRepro.csproj') -c Release -r win-x64 -o (Join-Path $root 'bin/Release/app')
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }

    $assets = Get-Content (Join-Path $root 'obj/project.assets.json') -Raw | ConvertFrom-Json
    $resolved = $assets.libraries.PSObject.Properties.Name | Where-Object { $_ -match '^(CommunityToolkit\.Maui\.MediaElement|Microsoft\.Maui\.Controls|Microsoft\.Maui\.Core|Microsoft\.WindowsAppSDK)/' }
    $versions = @("dotnet $(dotnet --version)", 'workloads:') + (dotnet workload list) + @('packages:') + $resolved + @("runner image: $env:ImageOS $env:ImageVersion")
    New-Item -ItemType Directory -Force -Path (Join-Path $root 'results') | Out-Null
    $versions | Set-Content (Join-Path $root 'results/versions.txt')
    $versions | Write-Host
    if ($env:GITHUB_STEP_SUMMARY) { @('### Versions', '```') + $versions + '```' | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }
}

if ($Phase -in 'All', 'Run') {
    foreach ($scenario in $Scenarios) {
        & (Join-Path $PSScriptRoot 'run-scenario.ps1') -Scenario $scenario
    }
}

if ($Phase -in 'All', 'Assert') {
    & (Join-Path $PSScriptRoot 'assert-results.ps1') -Scenarios $Scenarios
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
