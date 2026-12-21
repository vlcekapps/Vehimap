# SPDX-License-Identifier: GPL-3.0-or-later
param(
    [ValidateRange(5, 2000)]
    [int]$Vehicles = 500,
    [switch]$NoBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'tests/Vehimap.Tests.Unit/Vehimap.Tests.Unit.csproj'
$directory = Join-Path $root 'artifacts/fleet'
[void][System.IO.Directory]::CreateDirectory($directory)
$report = Join-Path $directory "fleet-$Vehicles-$([guid]::NewGuid().ToString('N')).json"
$oldSize = $env:VEHIMAP_TEST_FLEET_SIZE
$oldReport = $env:VEHIMAP_TEST_FLEET_REPORT
try {
    $env:VEHIMAP_TEST_FLEET_SIZE = "$Vehicles"
    $env:VEHIMAP_TEST_FLEET_REPORT = $report
    $options = @('-c', 'Release', '-p:UseSharedCompilation=false', '--filter', 'FullyQualifiedName~Large_fleet_survives')
    if ($NoBuild) { $options += '--no-build' }
    dotnet test $project @options
    if ($LASTEXITCODE -ne 0) { throw "Fleet test failed ($LASTEXITCODE)." }
    $result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if ($result.Vehicles -ne $Vehicles -or $result.Fuel -ne 50 * $Vehicles -or $result.History -ne 20 * $Vehicles) {
        throw 'Unexpected fleet size.'
    }
    $result.Measurements | Format-Table Phase, Milliseconds, AllocatedBytes
    Write-Host "Vehicles: $Vehicles; history: $($result.History); fuel: $($result.Fuel)"
    Write-Host "Test host peak working set: $([math]::Round($result.ProcessPeakWorkingSetBytes / 1MB, 1)) MiB"
    Write-Host "Report: $report"
}
finally {
    $env:VEHIMAP_TEST_FLEET_SIZE = $oldSize
    $env:VEHIMAP_TEST_FLEET_REPORT = $oldReport
}
