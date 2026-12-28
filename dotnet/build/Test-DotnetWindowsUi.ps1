# SPDX-License-Identifier: GPL-3.0-or-later
param(
    [uri]$ServerUrl = 'http://127.0.0.1:4725/',
    [ValidateSet('Windows', 'NovaWindows')]
    [string]$AutomationName = 'Windows',
    [ValidateSet('Startup', 'Shell', 'Dialogs', 'Settings', 'Recovery', 'Core', 'Editors', 'Documents', 'VehicleWrite', 'Repairs', 'PendingRepairs', 'Maintenance', 'Bundle', 'Workspace', 'Cards', 'All')]
    [string]$Profile = 'Core',
    [string]$AppPath,
    [string]$Configuration = 'Release',
    [ValidateRange(0, 50)]
    [int]$LaunchWaitSeconds = 5
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'This live UI gate requires Windows.' }

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($AppPath)) {
    $AppPath = Join-Path $repoRoot 'dotnet/artifacts/nightly/win-x64/app/Vehimap.exe'
}
$AppPath = (Resolve-Path -LiteralPath $AppPath).Path
$status = Invoke-RestMethod -Uri ([uri]::new($ServerUrl, 'status')) -TimeoutSec 5
if ($status.value.ready -ne $true) { throw 'The Appium server is not ready.' }

$startup = 'Main_shell_exposes_visible_startup_controls_when_appium_is_available'
$menu = 'Main_menu_can_be_invoked_with_f10_without_entering_regular_tab_order_when_appium_is_available'
$shell = @(
    $startup,
    $menu,
    'Main_menu_roots_are_skipped_by_regular_tab_navigation_when_appium_is_available',
    'Primary_workspace_headers_are_exposed_when_appium_is_available',
    'App_menu_opens_accessible_tray_actions_dialog_when_appium_is_available'
)
$recovery = @(
    $startup,
    'Emergency_restore_exposes_the_failed_root_and_blocks_normal_import_when_appium_is_available',
    'Vehicle_delete_confirmation_returns_to_the_detail_without_removing_data'
)
$core = @(
    $startup,
    $menu,
    'Vehicle_detail_save_returns_focus_to_primary_action_when_appium_is_available',
    'Vehicle_detail_cancel_returns_focus_to_primary_action_when_appium_is_available',
    'Vehicle_detail_editor_keeps_standard_textbox_cursor_navigation_when_appium_is_available',
    'Vehicle_detail_editor_opens_combobox_with_arrow_key_when_appium_is_available'
)
$maintenance = @(
    'Maintenance_workspace_opens_completion_dialog_when_appium_is_available',
    'Dashboard_opens_maintenance_completion_dialog_when_maintenance_term_is_selected'
)
$bundle = @(
    'Vehicle_menu_opens_manual_starter_bundle_when_appium_is_available',
    'Maintenance_workspace_opens_recommended_templates_when_appium_is_available'
)
$workspace = @(
    'DesktopAccessibilitySmokeTests.Dashboard_opens_maintenance_completion_dialog_when_maintenance_term_is_selected',
    'DesktopAccessibilitySmokeTests.App_menu_opens_accessible_tray_actions_dialog_and_routes_current_alert_when_appium_is_available',
    'DesktopAccessibilitySmokeTests.Record_workspace_copies_resolved_attachment_path_to_clipboard_when_appium_is_available',
    'DesktopAccessibilitySmokeTests.Vehicle_detail_editor_saves_new_vehicle_and_opens_starter_bundle_when_appium_is_available',
    'DesktopContinuousIntegrationSmokeTests.Vehicle_detail_editor_saves_new_vehicle_and_opens_starter_bundle_when_appium_is_available',
    'DesktopContinuousIntegrationSmokeTests.Cancelling_modal_editor_discards_changes_and_restores_workspace_when_appium_is_available',
    'DesktopContinuousIntegrationSmokeTests.Reminder_editor_runs_in_standalone_window_when_appium_is_available',
    'DesktopContinuousIntegrationSmokeTests.Timeline_can_open_matching_reminder_when_appium_is_available',
    'DesktopContinuousIntegrationSmokeTests.Cost_workspace_can_open_selected_vehicle_with_enter_when_appium_is_available',
    'DesktopContinuousIntegrationSmokeTests.Fuel_analysis_block_is_accessible_and_can_open_related_fuel_when_appium_is_available'
)
$filter = switch ($Profile) {
    'Cards' { 'FullyQualifiedName~DesktopContinuousIntegrationSmokeTests.Workspace_card_|FullyQualifiedName~DesktopContinuousIntegrationSmokeTests.Vehicle_delete_confirmation_returns' }
    'Workspace' { ($workspace | ForEach-Object { "FullyQualifiedName=Vehimap.Tests.UI.$_" }) -join '|' }
    'Startup' { "FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.$startup" }
    'Dialogs' { 'FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.App_shell_dialogs_open_and_close_from_menu_when_appium_is_available' }
    'Shell' { ($shell | ForEach-Object { "FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.$_" }) -join '|' }
    'Settings' { 'FullyQualifiedName~Settings_dialog_keeps_focusable_error_state|FullyQualifiedName~DesktopContinuousIntegrationSmokeTests.Settings_dialog_persists_background_options|FullyQualifiedName~DesktopContinuousIntegrationSmokeTests.Settings_dialog_saves_dashboard_launch_preference' }
    'Recovery' { ($recovery | ForEach-Object { "FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.$_" }) -join '|' }
    'VehicleWrite' { 'FullyQualifiedName~DesktopContinuousIntegrationSmokeTests.Vehicle_editor_conflict|FullyQualifiedName~DesktopContinuousIntegrationSmokeTests.Vehicle_detail_save_returns_focus' }
    'Core' { ($core | ForEach-Object { "FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.$_" }) -join '|' }
    'Documents' { 'FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.Record_editor_runs_in_standalone_window_when_appium_is_available' }
    'Editors' { 'FullyQualifiedName~DesktopContinuousIntegrationSmokeTests&FullyQualifiedName~editor_runs_in_standalone_window|FullyQualifiedName~DesktopContinuousIntegrationSmokeTests.Editor_dialog_shift_tab|FullyQualifiedName~DesktopContinuousIntegrationSmokeTests.Cancelling_modal_editor' }
    'Repairs' { 'FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.Unplanned_repair_dialog_saves_once_and_restores_focus_when_appium_is_available' }
    'PendingRepairs' { 'FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.Pending_repairs_support_modal_create_reschedule_and_complete_when_appium_is_available' }
    'Maintenance' { ($maintenance | ForEach-Object { "FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.$_" }) -join '|' }
    'Bundle' { ($bundle | ForEach-Object { "FullyQualifiedName=Vehimap.Tests.UI.DesktopContinuousIntegrationSmokeTests.$_" }) -join '|' }
    'All' { 'FullyQualifiedName~DesktopContinuousIntegrationSmokeTests|FullyQualifiedName~DesktopAccessibilitySmokeTests' }
}

$runRoot = Join-Path $repoRoot ('dotnet/artifacts/windows-ui/' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$settings = @{
    VEHIMAP_APPIUM_SERVER_URL = $ServerUrl.AbsoluteUri
    VEHIMAP_UI_APP = $AppPath
    VEHIMAP_UI_AUTOMATION_NAME = $AutomationName
    VEHIMAP_UI_REQUIRE_APPIUM = '1'
    VEHIMAP_UI_EVIDENCE_PATH = $runRoot
    VEHIMAP_UI_LAUNCH_WAIT_SECONDS = [string]$LaunchWaitSeconds
}
# Pass the environment only to the isolated test host, not the build or the caller.
$testEnvironment = foreach ($key in $settings.Keys) {
    '--environment'
    "$key=$($settings[$key])"
}

Write-Host "Live UI gate: $AutomationName / $Profile / $ServerUrl"
Write-Host "Application: $AppPath"
Write-Host "Evidence: $runRoot"
& dotnet test (Join-Path $repoRoot 'dotnet/tests/Vehimap.Tests.UI/Vehimap.Tests.UI.csproj') `
    --configuration $Configuration --filter $filter @testEnvironment `
    --logger 'console;verbosity=normal' --logger 'trx;LogFileName=windows-ui.trx' --results-directory $runRoot
$testExitCode = $LASTEXITCODE

$exitDeadline = [DateTime]::UtcNow.AddSeconds(5)
do {
    $remaining = @(Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($AppPath)) -ErrorAction SilentlyContinue)
    if ($remaining.Count -eq 0) { break }
    Start-Sleep -Milliseconds 100
} while ([DateTime]::UtcNow -lt $exitDeadline)
if ($remaining.Count -gt 0) {
    throw "A Vehimap process remains after UI teardown (PID: $($remaining.Id -join ', ')). Close it before another run. Test evidence: $runRoot"
}
if ($testExitCode -ne 0) { throw "Live UI tests failed. No Vehimap process remains. See $runRoot" }

[xml]$results = Get-Content -LiteralPath (Join-Path $runRoot 'windows-ui.trx') -Raw
$counters = $results.TestRun.ResultSummary.Counters
$expected = switch ($Profile) {
    'Cards' { 3 }
    'Startup' { 1 }
    'Dialogs' { 1 }
    'Shell' { $shell.Count }
    'Settings' { 4 }
    'Recovery' { $recovery.Count }
    'Core' { $core.Count }
    'Editors' { 12 }
    'Documents' { 1 }
    'VehicleWrite' { 2 }
    'Repairs' { 3 }
    'PendingRepairs' { 2 }
    'Maintenance' { $maintenance.Count }
    'Bundle' { $bundle.Count }
    'Workspace' { $workspace.Count }
    'All' { [int]$counters.total }
}
if ($expected -lt 1 -or [int]$counters.total -ne $expected -or [int]$counters.passed -ne $expected -or [int]$counters.executed -ne $expected) {
    throw 'The live UI gate did not execute and pass every expected scenario.'
}

Write-Host "Live UI gate OK: $expected scenarios passed; no Vehimap process remains."
