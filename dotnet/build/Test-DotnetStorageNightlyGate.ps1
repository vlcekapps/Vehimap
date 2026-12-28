# SPDX-License-Identifier: GPL-3.0-or-later
param(
    [string]$RuntimeIdentifier = "win-x64",
    [string]$Configuration = "Release"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$dotnetRoot = Split-Path -Parent $PSScriptRoot
$compatibilityProject = Join-Path $dotnetRoot "tests\Vehimap.Tests.LegacyCompatibility\Vehimap.Tests.LegacyCompatibility.csproj"
$unitProject = Join-Path $dotnetRoot "tests\Vehimap.Tests.Unit\Vehimap.Tests.Unit.csproj"

Write-Host "Vehimap SQLite 2.0 storage nightly gate"
Write-Host "Runtime: $RuntimeIdentifier"
Write-Host "Configuration: $Configuration"
Write-Host "Project: $compatibilityProject"
Write-Host ""
Write-Host "Overuji migraci legacy fixture dat, health check SQLite databaze, SQLite-only runtime zapis, SQLite backup, import stare zalohy a balicek vozidla."
Write-Host "Includes restore journal recovery after process termination and interrupted rollback."
Write-Host "Includes emergency restore confirmation, raw database preservation and simulated disk-full failures."
Write-Host "Includes archive limits and package copy/commit rollback with shell lifecycle guards."
Write-Host "Includes killed vehicle imports, repeatable quarantine and staged repair history verification."
Write-Host "Includes attachment replacement, shared references and vehicle selection after commit."
Write-Host "Includes conflicting SQLite writes, editor retries and package import rollback."
Write-Host "Includes stale confirmations, concurrent preference changes and guarded attachment cleanup."
Write-Host "Includes export destination checks and preservation of existing files on failure."

Push-Location $dotnetRoot
try {
    dotnet test $compatibilityProject --configuration $Configuration --filter "FullyQualifiedName~Vehimap.Tests.LegacyCompatibility.SqliteStorageCompatibilityTests" -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    $storageTests = @(
        'Vehimap.Tests.Unit.RuntimeStorageWriteGuardTests'
        'Vehimap.Tests.Unit.DataArchiveSafetyTests'
        'Vehimap.Tests.Unit.ExportFileSafetyTests'
        'Package_import_publishes_only_committed_data'
        'DesktopAppShellControllerTests.Emergency_restore'
        'DesktopAppShellControllerTests.Reload_safety'
        'DesktopAppShellControllerTests.Ordinary_restore'
        'DesktopAppShellControllerTests.Import_backup_and_package_preserve'
        'DesktopAppShellControllerTests.Cancelled_vehicle_package_picker'
        'Restore_notice_focuses'
        'Load_error_does_not_recommend'
        'Import_backup_failure_reports_status'
        'DesktopSessionControllerTests.Automatic_backup'
        'DesktopSessionControllerTests.Restore_backup'
        'Destructive_confirmation_starts_safe'
        'DesktopAppShellControllerTests.Recovery_errors'
        'Replacing_a_same_name_attachment'
        'Switching_to_external_path'
        'AttachmentReplacement_'
        'Repair_workspace_'
        'Maintenance_completion_'
        'Starter_bundle_'
        'Maintenance_template_preview_'
        'VehicleStarterBundleServiceTests'
        'VehicleRepairTests'
        'Attachment_switch_to_empty_external_path'
        'Attachment_clear_external_path'
        'Deleting_a_vehicle_only_removes'
        'DeletionSafety_'
        'MutationSafety_'
        'EntryDelete_'
        'Committed_vehicle_hidden_by_filters'
        'New_vehicle_with_a_post_commit_warning'
        'Saved_editor_closes_once_and_reports_a_post_commit'
        'Deleting_an_entry_keeps_the_post_commit_warning'
        'Repeating_reminder_previews_the_actual_date'
        'A_stale_reminder_row_cannot_advance'
        'Stale_vehicle_editor'
        'Large_fleet_survives'
    )
    $filter = ($storageTests | ForEach-Object { "FullyQualifiedName~$_" }) -join '|'
    dotnet test $unitProject --configuration $Configuration --filter $filter -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}
finally {
    Pop-Location
}

Write-Host ""
Write-Host "SQLite 2.0 storage nightly gate OK"
