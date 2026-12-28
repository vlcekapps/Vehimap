// SPDX-License-Identifier: GPL-3.0-or-later
using OpenQA.Selenium;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.UI;

[Trait("UiProfile", "Extended")]
public sealed class DesktopContinuousIntegrationSmokeTests
{
    private static readonly string[] LegacyFileNames =
    [
        "vehicles.tsv",
        "history.tsv",
        "fuel.tsv",
        "records.tsv",
        "vehicle_meta.tsv",
        "reminders.tsv",
        "maintenance.tsv",
        "settings.ini"
    ];

    [AppiumFact]
    [Trait("UiProfile", "Smoke")]
    public void Main_shell_exposes_visible_startup_controls_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            Assert.NotNull(session.WaitForElementByAccessibilityId("VehicleListBox"));
            Assert.Equal("VehicleListBox", session.WaitForFocusedAutomationId(12, "VehicleListBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ShellStatusText"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("DetailTabButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenVehicleDetailWindowButton"));
        }
    }

    [AppiumFact]
    public void Emergency_restore_exposes_the_failed_root_and_blocks_normal_import_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, damagedDatabase: true))
            throw new InvalidOperationException(reason);

        using var session = startedSession!;
        var root = Assert.IsType<string>(session.TemporaryDataPath);
        var database = Path.Combine(root, "vehimap.db");
        var error = session.GetNameByAccessibilityId("LoadErrorText");
        Assert.Contains(database, error, StringComparison.OrdinalIgnoreCase);
        var supportedLanguages = new[] { "cs-CZ", "en-US" }
            .Select(culture => new ResourceAppLocalizer(System.Globalization.CultureInfo.GetCultureInfo(culture)));
        var localizer = Assert.Single(supportedLanguages,
            strings => error.Contains(strings.GetString("Recovery.StartupHint"), StringComparison.Ordinal));
        Assert.Contains(localizer.GetString("Recovery.Unreadable"), error);
        session.ClickByAccessibilityId("FileMenuRoot");
        Assert.Equal(localizer.GetString("Recovery.Title"), session.GetNameByAccessibilityId("RecoverDatabaseButton"));
        Assert.True(session.IsEnabledByAccessibilityId("RecoverDatabaseButton"));
        Assert.False(session.IsEnabledByAccessibilityId("BackupImportButton"));
        Assert.True(session.IsEnabledByAccessibilityId("ReloadButton"));
        Assert.Equal(localizer.GetString("Recovery.LoadErrorTitle"), session.GetNameByAccessibilityId("ShowLoadErrorButton"));
        session.ClickByAccessibilityId("ShowLoadErrorButton");
        session.WithinWindow("ConfirmationWindow");
        Assert.Equal("ConfirmationMessageBox", session.WaitForFocusedAutomationId(12, "ConfirmationMessageBox"));
        Assert.Equal(localizer.GetString("Recovery.LoadErrorMessage"), session.GetNameByAccessibilityId("ConfirmationMessageBox"));
        session.SendKeysToActiveElement(Keys.Tab);
        Assert.Equal("ConfirmationCancelButton", session.WaitForFocusedAutomationId(12, "ConfirmationCancelButton"));
        session.SendKeysToActiveElement(Keys.Escape);
        session.WaitForElementToDisappearByAccessibilityId("ConfirmationMessageBox");
        session.WithinWindow("MainWindow");
        Assert.Equal("VehicleListBox", session.WaitForFocusedAutomationId(12, "VehicleListBox"));
        Assert.Equal("damaged database", File.ReadAllText(database));
        Assert.True(File.Exists(Path.Combine(root, "attachments", "veh_1", "appium-copy.txt")));
        Assert.False(Directory.Exists(Path.Combine(root, "import-backups")));
    }

    [AppiumFact]
    public void App_menu_opens_accessible_tray_actions_dialog_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickMenuItem("AppMenuRoot", "OpenTrayActionsButton");

            Assert.NotNull(session.WaitForElementByAccessibilityId("TrayActionsWindow"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("TrayActionsBackgroundStatusText"));
            Assert.Equal(
                "ShowMainWindowTrayActionButton",
                session.WaitForFocusedAutomationId(12, "ShowMainWindowTrayActionButton"));
            Assert.True(session.IsEnabledByAccessibilityId("OpenBackgroundStatusTrayActionButton"));
            Assert.True(session.IsEnabledByAccessibilityId("CloseTrayActionsButton"));

            session.ClickByAccessibilityId("CloseTrayActionsButton");
            session.WaitForElementToDisappearByAccessibilityId("TrayActionsWindow");
        }
    }

    [AppiumFact]
    public void Settings_dialog_persists_background_options_and_creates_backup_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            Assert.NotNull(session.TemporaryDataPath);
            var backupDirectory = Path.Combine(session.TemporaryDataPath!, "auto-backups");
            var backupCountBefore = Directory.Exists(backupDirectory)
                ? Directory.GetFiles(backupDirectory, "*.vehimapbak").Length
                : 0;

            SettingsNavigationScenario.OpenAtDashboardToggle(session);
            SettingsNavigationScenario.TabThrough(session, "RunAtStartupCheckBox", "HideOnLaunchCheckBox",
                "AutomaticBackupsEnabledCheckBox");

            Assert.NotNull(session.WaitForElementByAccessibilityId("RunAtStartupCheckBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("HideOnLaunchCheckBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("AutomaticBackupsEnabledCheckBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("AutomaticBackupIntervalDaysBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("AutomaticBackupKeepCountBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("CreateAutomaticBackupButton"));

            if (!session.IsSelectedByAccessibilityId("AutomaticBackupsEnabledCheckBox"))
            {
                session.ClickByAccessibilityId("AutomaticBackupsEnabledCheckBox");
            }

            session.WaitUntilCondition(
                () => session.IsEnabledByAccessibilityId("AutomaticBackupIntervalDaysBox", 1)
                    && session.IsEnabledByAccessibilityId("AutomaticBackupKeepCountBox", 1),
                "Po zapnuti automatickych zaloh maji byt pole intervalu a poctu ponechanych zaloh aktivni.");
            SettingsNavigationScenario.TabThrough(session, "AutomaticBackupIntervalDaysBox");
            session.ReplaceTextByAccessibilityId("AutomaticBackupIntervalDaysBox", "2");
            SettingsNavigationScenario.TabThrough(session, "AutomaticBackupKeepCountBox");
            session.ReplaceTextByAccessibilityId("AutomaticBackupKeepCountBox", "5");
            SettingsNavigationScenario.TabThrough(session, "CreateAutomaticBackupButton");
            session.ClickByAccessibilityId("CreateAutomaticBackupButton");

            session.WaitForElementToDisappearByAccessibilityId("SettingsWindow");
            session.WaitUntilCondition(
                () => Directory.Exists(backupDirectory)
                    && Directory.GetFiles(backupDirectory, "*.vehimapbak").Length > backupCountBefore,
                "Tlacitko Zalohovat ihned v nastaveni ma vytvorit automatickou zalohu v izolovane datove slozce.");
            AssertSqliteRuntimeDataOnly(session.TemporaryDataPath!);
        }
    }

    [AppiumFact]
    public void App_shell_dialogs_open_and_close_from_menu_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickMenuItem("AppMenuRoot", "SettingsButton");
            Assert.NotNull(session.WaitForElementByAccessibilityId("TechnicalReminderDaysBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("RunAtStartupCheckBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("HideOnLaunchCheckBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("AutomaticBackupsEnabledCheckBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("CreateAutomaticBackupButton"));
            session.ClickByAccessibilityId("CancelSettingsButton");
            session.WaitForElementToDisappearByAccessibilityId("SettingsWindow");

            session.ClickMenuItem("AppMenuRoot", "AboutButton");
            Assert.NotNull(session.WaitForElementByAccessibilityId("ReleaseNotesButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ThankAuthorButton"));
            session.ClickByAccessibilityId("CloseAboutButton");
            session.WaitForElementToDisappearByAccessibilityId("AboutWindow");

            session.ClickMenuItem("AppMenuRoot", "UpdateCheckButton");
            Assert.NotNull(session.WaitForElementByAccessibilityId("UpdateCloseButton", 35));
            session.WaitForFocusedAutomationId(12, "CopyUpdateDetailsButton");
            session.SendKeysToActiveElement(Keys.Escape);
            session.WaitForElementToDisappearByAccessibilityId("UpdateCheckWindow");
            session.WaitForFocusedAutomationId(12, "VehicleListBox");
        }
    }

    [AppiumFact]
    public void Settings_dialog_saves_dashboard_launch_preference_and_updates_dashboard_state_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            Assert.NotNull(session.TemporaryDataPath);

            SettingsNavigationScenario.OpenAtDashboardToggle(session);
            Assert.False(session.IsSelectedByAccessibilityId("ShowDashboardOnLaunchCheckBox"));

            session.ClickByAccessibilityId("ShowDashboardOnLaunchCheckBox");
            Assert.True(session.IsSelectedByAccessibilityId("ShowDashboardOnLaunchCheckBox"));

            session.ClickByAccessibilityId("SaveSettingsButton");
            session.WaitForElementToDisappearByAccessibilityId("SettingsWindow");
            AssertSqliteRuntimeDataOnly(session.TemporaryDataPath!);

            session.ClickByAccessibilityId("DashboardTabButton");
            session.WaitUntilCondition(
                () => session.IsSelectedByAccessibilityId("DashboardShowOnLaunchCheckBox", 1),
                "Dashboard ma po ulozeni nastaveni ukazat zapnutou volbu zobrazeni pri startu.");

            session.ClickMenuItem("AppMenuRoot", "SettingsButton");
            Assert.True(session.IsSelectedByAccessibilityId("ShowDashboardOnLaunchCheckBox"));
            session.ClickByAccessibilityId("CancelSettingsButton");
            session.WaitForElementToDisappearByAccessibilityId("SettingsWindow");
        }
    }

    private static void AssertSqliteRuntimeDataOnly(string dataPath)
    {
        Assert.True(File.Exists(Path.Combine(dataPath, "vehimap.db")));
        foreach (var fileName in LegacyFileNames)
        {
            Assert.False(File.Exists(Path.Combine(dataPath, fileName)));
        }
    }

    private static VehimapDataSet ReadPersistedData(DesktopAppiumTestSession session)
    {
        Assert.NotNull(session.TemporaryDataPath);
        var dataPath = session.TemporaryDataPath!;
        AssertSqliteRuntimeDataOnly(dataPath);
        var root = new VehimapDataRoot(Path.GetDirectoryName(dataPath)!, dataPath, true);
        return new SqliteVehimapDataStore().LoadAsync(root).GetAwaiter().GetResult();
    }

    [AppiumFact]
    public void Settings_dialog_keeps_focusable_error_state_for_invalid_values_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            SettingsNavigationScenario.OpenAtReminderDays(session);
            session.ReplaceTextByAccessibilityId("TechnicalReminderDaysBox", "abc");
            session.ClickByAccessibilityId("SaveSettingsButton");

            Assert.NotNull(session.WaitForElementByAccessibilityId("SettingsWindow"));
            Assert.Equal("TechnicalReminderDaysBox", session.WaitForFocusedAutomationId(12, "TechnicalReminderDaysBox"));
            Assert.Contains("rozsahu", session.GetNameByAccessibilityId("SettingsStatusText"), StringComparison.CurrentCulture);
            session.ClickByAccessibilityId("CancelSettingsButton");
        }
    }

    [AppiumFact]
    public void Vehicle_menu_opens_manual_starter_bundle_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, requireIsolation: true))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.WaitForMainWindowForeground();
            session.WaitForPopulatedListFocus("VehicleListBox");
            var before = ReadPersistedData(session);
            session.ClickByAccessibilityId("VehicleMenuRoot");

            Assert.Equal("Otevřít balíček pro vybrané vozidlo", session.GetNameByAccessibilityId("OpenVehicleStarterBundleMenuItem"));
            Assert.True(session.IsEnabledByAccessibilityId("OpenVehicleStarterBundleMenuItem"));

            session.ClickByAccessibilityId("OpenVehicleStarterBundleMenuItem");

            Assert.NotNull(session.WaitForElementByAccessibilityId("VehicleStarterBundleWindow"));
            session.WithinWindow("VehicleStarterBundleWindow");
            session.WaitForPopulatedListFocus("BundleItemsListBox");
            var summary = session.GetNameByAccessibilityId("BundleSummaryText");
            Assert.Contains("Servis", summary, StringComparison.CurrentCulture);
            Assert.Contains("Doklady", summary, StringComparison.CurrentCulture);
            Assert.Contains("Připomínky", summary, StringComparison.CurrentCulture);
            Assert.NotNull(session.WaitForElementByAccessibilityId("BundleItemsListBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ApplyBundleButton"));

            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            session.WaitForFocusedAutomationId(12, "CancelBundleButton");
            session.SendKeysToActiveElement(Keys.Escape);
            session.WaitForElementToDisappearByAccessibilityId("CancelBundleButton");
            session.WithinWindow("MainWindow");
            session.WaitForPopulatedListFocus("VehicleListBox");
            var after = ReadPersistedData(session);
            Assert.Equal(before.MaintenancePlans, after.MaintenancePlans);
            Assert.Equal(before.Records, after.Records);
            Assert.Equal(before.Reminders, after.Reminders);
        }
    }

    [AppiumFact]
    public void Vehicle_menu_opens_accessible_service_book_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("VehicleMenuRoot");

            Assert.Equal("Otevřít servisní knížku vybraného vozidla", session.GetNameByAccessibilityId("OpenServiceBookMenuItem"));
            Assert.True(session.IsEnabledByAccessibilityId("OpenServiceBookMenuItem"));

            session.ClickByAccessibilityId("OpenServiceBookMenuItem");

            Assert.NotNull(session.WaitForElementByAccessibilityId("ServiceBookWindow"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ServiceBookVehicleSummaryText"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ServiceBookStatusText"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ServiceBookContentScrollViewer"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ExportServiceBookHtmlButton"));

            session.ClickByAccessibilityId("CloseServiceBookWindowButton");
            session.WaitForElementToDisappearByAccessibilityId("ServiceBookWindow");
        }
    }

    [AppiumFact]
    public void Overview_menu_opens_accessible_smart_advisor_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("OverviewMenuRoot");

            Assert.Equal("Otevřít chytrého poradce", session.GetNameByAccessibilityId("OpenSmartAdvisorMenuItem"));

            session.ClickByAccessibilityId("OpenSmartAdvisorMenuItem");

            Assert.NotNull(session.WaitForElementByAccessibilityId("SmartAdvisorWindow"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("SmartAdvisorSummaryText"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("SmartAdvisorSearchBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("SmartAdvisorListBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("SmartAdvisorOpenItemButton"));

            session.ClickByAccessibilityId("CloseSmartAdvisorWindowButton");
            session.WaitForElementToDisappearByAccessibilityId("SmartAdvisorWindow");
        }
    }

    [AppiumFact]
    public void Vehicle_detail_editor_saves_new_vehicle_and_opens_starter_bundle_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("DetailTabButton");
            session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
            session.ClickByAccessibilityId("CreateVehicleButton");

            Assert.Equal("Název vozidla", session.GetNameByAccessibilityId("VehicleEditorNameBox"));
            Assert.Equal("Kategorie vozidla", session.GetNameByAccessibilityId("VehicleEditorCategoryBox"));

            session.SendKeysByAccessibilityId("VehicleEditorNameBox", "CI vozidlo");
            session.SendKeysByAccessibilityId("VehicleEditorMakeModelBox", "Test model");
            session.SendKeysByAccessibilityId("VehicleEditorNextTkBox", "12/2099");
            session.SendKeysByAccessibilityId("VehicleEditorStateBox", "Běžný provoz");
            session.SendKeysByAccessibilityId("VehicleEditorPowertrainBox", "Benzín");
            session.SendKeysByAccessibilityId("VehicleEditorNoteBox", "Vytvořeno CI smoke testem");
            session.ClickByAccessibilityId("SaveVehicleButton");

            Assert.NotNull(session.WaitForElementByAccessibilityId("VehicleStarterBundleWindow"));
            var summary = session.GetNameByAccessibilityId("BundleSummaryText");
            Assert.Contains("Servis", summary, StringComparison.CurrentCulture);
            Assert.Contains("Doklady", summary, StringComparison.CurrentCulture);
            Assert.Contains("Připomínky", summary, StringComparison.CurrentCulture);
            Assert.NotNull(session.WaitForElementByAccessibilityId("BundleItemsListBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ApplyBundleButton"));

            session.ClickByAccessibilityId("CancelBundleButton");
            session.WaitForElementToDisappearByAccessibilityId("VehicleStarterBundleWindow");
            session.ClickByAccessibilityId("CloseVehicleDetailWindowButton");
        }
    }

    [AppiumFact]
    public void Maintenance_workspace_opens_recommended_templates_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, requireIsolation: true))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.WaitForMainWindowForeground();
            session.SendKeysByAccessibilityId("VehicleSearchBox", "Milena");
            var before = ReadPersistedData(session);
            session.ClickByAccessibilityId("MaintenanceTabButton");
            session.ClickByAccessibilityId("OpenMaintenanceWindowButton");

            session.WithinWindow("MaintenanceWindow");
            Assert.True(session.IsEnabledByAccessibilityId("OpenMaintenanceTemplatesButton"));

            session.ClickByAccessibilityId("OpenMaintenanceTemplatesButton");

            session.WithinWindow("VehicleStarterBundleWindow");
            session.WaitForPopulatedListFocus("BundleItemsListBox");
            Assert.Contains("Doporučené servisní šablony", session.GetNameByAccessibilityId("VehicleStarterBundleHeadingText"), StringComparison.CurrentCulture);
            Assert.Contains("servisní", session.GetNameByAccessibilityId("BundleSummaryText"), StringComparison.CurrentCulture);
            Assert.NotNull(session.WaitForElementByAccessibilityId("BundleItemsListBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("BundleMaintenanceTitleBox"));

            session.SendKeysToActiveElement(Keys.Control + Keys.Shift + "a");
            Assert.False(session.IsEnabledByAccessibilityId("ApplyBundleButton"));
            session.SendKeysToActiveElement(Keys.Space);
            Assert.True(session.IsEnabledByAccessibilityId("ApplyBundleButton"));
            session.ReplaceTextByAccessibilityId("BundleMaintenanceTitleBox", "Appium: servis ze šablony");
            session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForFocusedAutomationId(12, "BundleMaintenanceIntervalDistanceBox");
            session.SendKeysToActiveElement(Keys.Tab);
            session.ReplaceFocusedText("BundleMaintenanceIntervalMonthsBox", "0");
            session.SendKeysToActiveElement(Keys.Control + "s");
            session.WaitForFocusedAutomationId(12, "BundleMaintenanceIntervalMonthsBox");
            Assert.Contains("kladné celé číslo", session.GetNameByAccessibilityId("BundleStatusText"));
            Assert.Equal(before.MaintenancePlans, ReadPersistedData(session).MaintenancePlans);
            session.ReplaceFocusedText("BundleMaintenanceIntervalMonthsBox", "8");
            session.SendKeysToActiveElement(Keys.Control + "s");
            session.WaitForElementToDisappearByAccessibilityId("ApplyBundleButton");
            session.WithinWindow("MaintenanceWindow");
            session.WaitForPopulatedListFocus("MaintenanceListBox");
            var after = ReadPersistedData(session);
            Assert.Equal(before.MaintenancePlans.Count + 1, after.MaintenancePlans.Count);
            var added = Assert.Single(after.MaintenancePlans, plan => plan.Title == "Appium: servis ze šablony");
            Assert.Equal(Assert.Single(after.Vehicles, v => v.Name == "Milena").Id, added.VehicleId);
            Assert.Equal("8", added.IntervalMonths);
            Assert.Equal(before.Records, after.Records);
            Assert.Equal(before.Reminders, after.Reminders);
            session.ClickByAccessibilityId("CloseMaintenanceWindowButton");
        }
    }

    [AppiumFact]
    public void Maintenance_workspace_opens_completion_dialog_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, requireIsolation: true))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.WaitForMainWindowForeground();
            session.SendKeysByAccessibilityId("VehicleSearchBox", "Milena");
            session.ClickByAccessibilityId("MaintenanceTabButton");
            session.ClickByAccessibilityId("OpenMaintenanceWindowButton");
            session.WithinWindow("MaintenanceWindow");
            Assert.True(session.IsEnabledByAccessibilityId("CompleteMaintenanceButton"));
            session.ClickByAccessibilityId("CompleteMaintenanceButton");
            session.WithinWindow("MaintenanceCompletionWindow");
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionDateBox");
            Assert.Equal("Datum provedení servisního úkonu", session.GetNameByAccessibilityId("MaintenanceCompletionDateBox"));
            Assert.Equal("Tachometr při provedení servisního úkonu v km", session.GetNameByAccessibilityId("MaintenanceCompletionOdometerBox"));
            Assert.Equal("Cena servisního úkonu v CZK", session.GetNameByAccessibilityId("MaintenanceCompletionHistoryCostBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("MaintenanceCompletionHistoryNoteBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("SaveMaintenanceCompletionButton"));

            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            session.WaitForFocusedAutomationId(12, "CancelMaintenanceCompletionButton");
            session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionDateBox");
            session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionOdometerBox");
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionDateBox");
            session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionOdometerBox");
            session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionAddHistoryCheckBox");
            session.SendKeysToActiveElement(Keys.Space);
            session.WaitForElementToDisappearByAccessibilityId("MaintenanceCompletionHistoryCostBox");
            session.WaitForElementToDisappearByAccessibilityId("MaintenanceCompletionHistoryNoteBox");
            session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForFocusedAutomationId(12, "SaveMaintenanceCompletionButton");
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionAddHistoryCheckBox");
            session.SendKeysToActiveElement(Keys.Space);
            session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionHistoryCostBox");
            session.SendKeysToActiveElement(Keys.Escape);
            session.WaitForElementToDisappearByAccessibilityId("CancelMaintenanceCompletionButton");
            session.WithinWindow("MaintenanceWindow");
            session.WaitForFocusedAutomationId(12, "CompleteMaintenanceButton");
            var before = ReadPersistedData(session);
            session.ClickByAccessibilityId("CompleteMaintenanceButton");
            session.WithinWindow("MaintenanceCompletionWindow");
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionDateBox");
            session.SendKeysToActiveElement(Keys.Tab);
            session.ReplaceFocusedText("MaintenanceCompletionOdometerBox", "122999");
            session.SendKeysToActiveElement(Keys.Tab);
            session.SendKeysToActiveElement(Keys.Tab);
            session.ReplaceFocusedText("MaintenanceCompletionHistoryCostBox", "2150,50");
            session.SendKeysToActiveElement(Keys.Tab);
            session.ReplaceFocusedText("MaintenanceCompletionHistoryNoteBox", "Appium: provedený servis");
            session.SendKeysToActiveElement(Keys.Control + "s");
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionOdometerBox");
            Assert.Contains("123000", string.Concat(session.GetNameByAccessibilityId("MaintenanceCompletionStatusText")
                .Where(c => !char.IsWhiteSpace(c))));
            Assert.Equal(before.HistoryEntries, ReadPersistedData(session).HistoryEntries);
            session.ReplaceFocusedText("MaintenanceCompletionOdometerBox", "123400");
            session.SendKeysToActiveElement(Keys.Control + "s");
            session.WaitForElementToDisappearByAccessibilityId("SaveMaintenanceCompletionButton");
            session.WithinWindow("MaintenanceWindow");
            session.WaitForPopulatedListFocus("MaintenanceListBox");
            var after = ReadPersistedData(session);
            Assert.Equal(before.HistoryEntries.Count + 1, after.HistoryEntries.Count);
            var history = Assert.Single(after.HistoryEntries, item => item.Note == "Appium: provedený servis");
            var plan = Assert.Single(after.MaintenancePlans);
            Assert.Equal("2150.5", history.Cost);
            Assert.Equal("123400", history.Odometer);
            Assert.Equal(history.VehicleId, plan.VehicleId);
            Assert.Equal(history.EventDate, plan.LastServiceDate);
            Assert.Equal(history.Odometer, plan.LastServiceOdometer);
            session.ClickByAccessibilityId("CloseMaintenanceWindowButton");
        }
    }

    [AppiumFact]
    public void Dashboard_opens_maintenance_completion_dialog_when_maintenance_term_is_selected()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, requireIsolation: true))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.WaitForMainWindowForeground();
            var original = ReadPersistedData(session);
            session.ClickByAccessibilityId("DashboardTabButton");
            Assert.NotNull(session.WaitForElementByAccessibilityId("DashboardTimelineListBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("DashboardCompleteMaintenanceButton"));

            // This list is in a scrolling column. The first row can be below the
            // viewport even when Windows reports it as visible to automation.
            for (var step = 0; step < 30 && session.GetFocusedAutomationId() != "DashboardTimelineOpenButton"; step++)
                session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForFocusedAutomationId(12, "DashboardTimelineOpenButton");
            session.SendKeysToActiveElement(Keys.Tab);
            session.WaitForPopulatedListFocus("DashboardTimelineListBox");
            session.SendKeysToActiveElement(Keys.Home);

            for (var attempt = 0; attempt < 12 && !session.IsEnabledByAccessibilityId("DashboardCompleteMaintenanceButton", 2); attempt++)
            {
                session.SendKeysToActiveElement(Keys.ArrowDown);
            }

            Assert.True(session.IsEnabledByAccessibilityId("DashboardCompleteMaintenanceButton"));

            var selected = session.GetSelectedListItem("DashboardTimelineListBox").GetAttribute("Name");
            Assert.Contains("Motorový olej", selected);
            session.SendKeysToActiveElement(Keys.Control + "l");
            session.WithinWindow("MaintenanceCompletionWindow");
            session.WaitForFocusedAutomationId(12, "MaintenanceCompletionDateBox");
            Assert.NotNull(session.WaitForElementByAccessibilityId("MaintenanceCompletionDateBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("MaintenanceCompletionOdometerBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("MaintenanceCompletionAddHistoryCheckBox"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("SaveMaintenanceCompletionButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("CancelMaintenanceCompletionButton"));

            session.ClickByAccessibilityId("CancelMaintenanceCompletionButton");
            session.WaitForElementToDisappearByAccessibilityId("MaintenanceCompletionWindow");
            session.WithinWindow("MainWindow");
            session.WaitForPopulatedListFocus("DashboardTimelineListBox");
            Assert.Equal(selected, session.GetSelectedListItem("DashboardTimelineListBox").GetAttribute("Name"));
            Assert.Equal(original.MaintenancePlans, ReadPersistedData(session).MaintenancePlans);
            Assert.Equal(original.HistoryEntries, ReadPersistedData(session).HistoryEntries);
        }
    }

    [AppiumFact]
    public void Main_menu_can_be_invoked_with_f10_without_entering_regular_tab_order_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            Assert.Equal("VehicleListBox", session.WaitForFocusedAutomationId(12, "VehicleListBox"));
            session.SendKeysToActiveElement(Keys.F10);

            var focusedId = session.WaitForFocusedAutomationId(12, "FileMenuRoot");

            Assert.Equal("FileMenuRoot", focusedId);

            session.SendKeysToActiveElement(Keys.F10);
            Assert.Equal("VehicleListBox", session.WaitForFocusedAutomationId(12, "VehicleListBox"));

            session.SendKeysToActiveElement(Keys.F10);
            Assert.Equal("FileMenuRoot", session.WaitForFocusedAutomationId(12, "FileMenuRoot"));

            session.SendKeysToActiveElement(Keys.ArrowDown);

            Assert.NotNull(session.WaitForElementByAccessibilityId("PrintableReportButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("FileExitAppButton"));
        }
    }

    [AppiumFact]
    public void Main_menu_roots_are_skipped_by_regular_tab_navigation_when_appium_is_available() =>
        ShellNavigationScenario.VerifyTabOrder();

    [AppiumFact]
    public void Primary_workspace_headers_are_exposed_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            Assert.NotNull(session.WaitForElementByAccessibilityId("DetailTabButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("HistoryTabButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("RecordTabButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("SearchTabButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("UpcomingOverviewTabButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("DashboardTabButton"));
        }
    }

    [AppiumFact]
    public void Workspace_windows_open_from_selected_tabs_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            OpenAndCloseWorkspaceWindow(
                session,
                "DetailTabButton",
                "OpenVehicleDetailWindowButton",
                "CloseVehicleDetailWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "HistoryTabButton",
                "OpenHistoryWindowButton",
                "CloseHistoryWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "FuelTabButton",
                "OpenFuelWindowButton",
                "CloseFuelWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "ReminderTabButton",
                "OpenReminderWindowButton",
                "CloseRemindersWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "MaintenanceTabButton",
                "OpenMaintenanceWindowButton",
                "CloseMaintenanceWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "TimelineTabButton",
                "OpenTimelineWindowButton",
                "CloseTimelineWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "RecordTabButton",
                "OpenRecordWindowButton",
                "CloseRecordsWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "AuditTabButton",
                "OpenAuditWindowButton",
                "CloseAuditWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "CostTabButton",
                "OpenCostWindowButton",
                "CloseCostWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "DashboardTabButton",
                "OpenDashboardWindowButton",
                "CloseDashboardWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "SearchTabButton",
                "OpenGlobalSearchWindowButton",
                "CloseGlobalSearchWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "UpcomingOverviewTabButton",
                "OpenUpcomingOverviewWindowButton",
                "CloseUpcomingOverviewWindowButton");
            OpenAndCloseWorkspaceWindow(
                session,
                "OverdueOverviewTabButton",
                "OpenOverdueOverviewWindowButton",
                "CloseOverdueOverviewWindowButton");
        }
    }

    [AppiumFact]
    public void Workspace_window_can_be_closed_with_escape_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("AuditTabButton");
            session.ClickByAccessibilityId("OpenAuditWindowButton");
            Assert.NotNull(session.WaitForElementByAccessibilityId("CloseAuditWindowButton"));

            session.SendKeysToActiveElement(Keys.Escape);

            session.WaitForElementToDisappearByAccessibilityId("CloseAuditWindowButton");
        }
    }

    [AppiumFact]
    public void Global_search_can_open_matching_record_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("SearchTabButton");
            session.SendKeysByAccessibilityId("GlobalSearchTextBox", "Kooperativa");
            session.ClickByAccessibilityId("SearchOpenButton");

            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenRecordWindowButton"));
        }
    }

    [AppiumFact]
    public void Timeline_can_open_matching_reminder_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("TimelineTabButton");
            session.SendKeysByAccessibilityId("TimelineSearchBox", "Objednat servis");
            session.ClickByAccessibilityId("TimelineOpenButton");

            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenReminderWindowButton"));
        }
    }

    [AppiumFact]
    public void Upcoming_overview_can_open_matching_item_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("UpcomingOverviewTabButton");
            session.SendKeysByAccessibilityId("UpcomingOverviewSearchBox", "Objednat servis");
            session.ClickByAccessibilityId("UpcomingOverviewOpenButton");

            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenReminderWindowButton"));
        }
    }

    [AppiumFact]
    public void Overdue_overview_can_open_matching_item_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("OverdueOverviewTabButton");
            session.SendKeysByAccessibilityId("OverdueOverviewSearchBox", "Propadlá pojistka");
            session.ClickByAccessibilityId("OverdueOverviewOpenButton");

            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenRecordWindowButton"));
        }
    }

    [AppiumFact]
    public void Cost_workspace_can_open_selected_vehicle_with_enter_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("CostTabButton");
            session.SendKeysByAccessibilityId("CostListBox", Keys.Enter);

            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenVehicleDetailWindowButton"));
        }
    }

    [AppiumFact]
    public void Fuel_analysis_block_is_accessible_and_can_open_related_fuel_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("FuelTabButton");

            var summary = session.GetNameByAccessibilityId("FuelAnalysisSummaryText");
            Assert.Contains("Průměrná spotřeba", summary, StringComparison.Ordinal);
            Assert.Equal("Vývoj spotřeby tankování", session.GetNameByAccessibilityId("FuelConsumptionSegmentsListBox"));
            Assert.Equal("Místa tankování a paliva", session.GetNameByAccessibilityId("FuelGroupSummariesListBox"));
            Assert.Equal("Upozornění analýzy tankování", session.GetNameByAccessibilityId("FuelAnalysisWarningsListBox"));

            session.ClickByAccessibilityId("OpenFuelConsumptionSegmentButton");

            Assert.Contains(
                "Související tankování bylo vybráno",
                session.GetNameByAccessibilityId("FuelEditorStatusText"),
                StringComparison.Ordinal);
        }
    }

    [AppiumFact]
    public void Reminder_editor_runs_in_standalone_window_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("ReminderTabButton");
            session.ClickByAccessibilityId("OpenReminderWindowButton");
            Assert.NotNull(session.WaitForElementByAccessibilityId("CloseRemindersWindowButton"));

            session.ClickByAccessibilityId("CreateReminderButton");
            session.WithinWindow("ReminderEditorWindow");
            Assert.Equal("Název připomínky", session.GetNameByAccessibilityId("ReminderEditorTitleBox"));
            Assert.Equal("Termín připomínky", session.GetNameByAccessibilityId("ReminderEditorDueDateBox"));

            session.ReplaceTextByAccessibilityId("ReminderEditorTitleBox", "Appium připomínka");
            session.ReplaceTextByAccessibilityId("ReminderEditorDueDateBox", "12/2026");
            session.ClickByAccessibilityId("SaveReminderButton");
            session.WaitForElementToDisappearByAccessibilityId("SaveReminderButton");
            Assert.Single(ReadPersistedData(session).Reminders, item => item.Title == "Appium připomínka");
        }
    }

    [AppiumFact]
    public void Record_editor_runs_in_standalone_window_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, requireIsolation: true))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("RecordTabButton");
            session.ClickByAccessibilityId("OpenRecordWindowButton");
            Assert.NotNull(session.WaitForElementByAccessibilityId("CloseRecordsWindowButton"));

            session.ClickByAccessibilityId("CreateRecordButton");
            session.WithinWindow("RecordEditorWindow");
            Assert.Equal("Název dokladu", session.GetNameByAccessibilityId("RecordEditorTitleBox"));
            Assert.Equal("Režim přílohy dokladu", session.GetNameByAccessibilityId("RecordAttachmentModeComboBox"));

            session.ReplaceTextByAccessibilityId("RecordEditorTitleBox", "Appium doklad");
            const string input = "RecordEditorPathInputBox";
            var root = Assert.IsType<string>(session.TemporaryDataPath);
            var source = Path.Combine(root, "first.txt");
            session.ReplaceTextByAccessibilityId(input, source);
            session.ClickByAccessibilityId("SaveRecordButton");
            Assert.Equal(input, session.WaitForFocusedAutomationId(12, input));
            Assert.DoesNotContain(ReadPersistedData(session).Records, item => item.Title == "Appium doklad");
            File.WriteAllText(source, "first");
            session.ClickByAccessibilityId("SaveRecordButton");
            session.WaitForElementToDisappearByAccessibilityId("SaveRecordButton");
            var saved = Assert.Single(ReadPersistedData(session).Records, item => item.Title == "Appium doklad");
            var original = ManagedAttachmentPathGuard.ResolveManagedAttachmentPath(root, saved.FilePath);
            Assert.Equal("first", File.ReadAllText(original));
            session.WithinWindow("RecordsWindow");
            session.ClickByAccessibilityId("EditRecordButton");
            session.WithinWindow("RecordEditorWindow");
            var replacement = Path.Combine(root, "second.txt");
            File.WriteAllText(replacement, "second");
            session.ReplaceTextByAccessibilityId(input, replacement);
            session.ClickByAccessibilityId("SaveRecordButton");
            session.WithinWindow("ConfirmationWindow");
            Assert.Equal("ConfirmationCancelButton", session.WaitForFocusedAutomationId(12, "ConfirmationCancelButton"));
            session.SendKeysToActiveElement(Keys.Escape);
            session.WaitForElementToDisappearByAccessibilityId("ConfirmationConfirmButton");
            session.WithinWindow("RecordEditorWindow");
            Assert.Equal(input, session.WaitForFocusedAutomationId(12, input));
            Assert.Equal(saved, Assert.Single(ReadPersistedData(session).Records, item => item.Id == saved.Id));
            Assert.Equal("first", File.ReadAllText(original));
            session.SendKeysToActiveElement(Keys.Control + "s");
            session.WithinWindow("ConfirmationWindow");
            session.ClickByAccessibilityId("ConfirmationConfirmButton");
            session.WithinWindow("RecordsWindow");
            session.WaitForElementToDisappearByAccessibilityId("RecordEditorWindow");
            Assert.NotNull(session.WaitForElementByAccessibilityId("EditRecordButton"));
            var updated = Assert.Single(ReadPersistedData(session).Records, item => item.Id == saved.Id);
            Assert.Equal("second", File.ReadAllText(ManagedAttachmentPathGuard.ResolveManagedAttachmentPath(root, updated.FilePath)));
            Assert.False(File.Exists(original));
            Assert.True(File.Exists(source));
            Assert.True(File.Exists(replacement));
        }
    }

    [AppiumFact]
    public void History_editor_runs_in_standalone_window_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("HistoryTabButton");
            session.ClickByAccessibilityId("OpenHistoryWindowButton");
            Assert.NotNull(session.WaitForElementByAccessibilityId("CloseHistoryWindowButton"));

            session.ClickByAccessibilityId("CreateHistoryButton");
            session.WithinWindow("HistoryEditorWindow");
            Assert.Equal("Datum historického záznamu", session.GetNameByAccessibilityId("HistoryEditorDateBox"));
            Assert.Equal("Typ historické události", session.GetNameByAccessibilityId("HistoryEditorTypeBox"));

            session.ReplaceTextByAccessibilityId("HistoryEditorDateBox", "15.10.2026");
            session.ReplaceTextByAccessibilityId("HistoryEditorTypeBox", "Servis");
            session.ReplaceTextByAccessibilityId("HistoryEditorOdometerBox", "123456");
            session.ReplaceTextByAccessibilityId("HistoryEditorCostBox", "2500");
            session.ReplaceTextByAccessibilityId("HistoryEditorNoteBox", "Appium historický záznam");
            session.ClickByAccessibilityId("SaveHistoryButton");
            session.WaitForElementToDisappearByAccessibilityId("SaveHistoryButton");
            var saved = Assert.Single(ReadPersistedData(session).HistoryEntries, item => item.Note == "Appium historický záznam");
            Assert.Equal("123456", saved.Odometer);
            Assert.Equal(2500m, decimal.Parse(saved.Cost, System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [AppiumTheory]
    [InlineData("menu")]
    [InlineData("tab")]
    [InlineData("window")]
    public void Unplanned_repair_dialog_saves_once_and_restores_focus_when_appium_is_available(string origin)
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
            throw new InvalidOperationException(reason);

        using var session = startedSession!;
        session.WaitForMainWindowForeground();
        Assert.Equal("VehicleListBox", session.WaitForFocusedAutomationId(12, "VehicleListBox"));
        var original = ReadPersistedData(session);
        if (origin == "menu")
        {
            session.SendKeysToActiveElement(Keys.F10);
            Assert.Equal("FileMenuRoot", session.WaitForFocusedAutomationId(12, "FileMenuRoot"));
            session.SendKeysToActiveElement(Keys.ArrowRight);
            Assert.Equal("VehicleMenuRoot", session.WaitForFocusedAutomationId(12, "VehicleMenuRoot"));
            session.SendKeysToActiveElement(Keys.ArrowDown);
            session.WaitForElementByAccessibilityId("RecordUnplannedRepairMenuItem");
            for (var i = 0; i < 12 && session.GetFocusedAutomationId() != "RecordUnplannedRepairMenuItem"; i++)
                session.SendKeysToActiveElement(Keys.ArrowDown);
            Assert.Equal("RecordUnplannedRepairMenuItem", session.WaitForFocusedAutomationId(12, "RecordUnplannedRepairMenuItem"));
            session.SendKeysToActiveElement(Keys.Enter);
        }
        else if (origin == "window")
        {
            session.ClickByAccessibilityId("HistoryTabButton");
            session.ClickByAccessibilityId("OpenHistoryWindowButton");
            session.WithinWindow("HistoryWindow");
            session.ClickByAccessibilityId("RecordUnplannedRepairButton");
        }
        else
        {
            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal("DetailTabButton", session.WaitForFocusedAutomationId(12, "DetailTabButton"));
            session.SendKeysToActiveElement(Keys.ArrowRight);
            Assert.Equal("HistoryTabButton", session.WaitForFocusedAutomationId(12, "HistoryTabButton"));
            Assert.True(session.IsSelectedByAccessibilityId("HistoryTabButton"));
            // Tab must reveal the action even below the shell's scroll viewport.
            for (var i = 0; i < 16 && session.GetFocusedAutomationId() != "RecordUnplannedRepairButton"; i++)
                session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal("RecordUnplannedRepairButton", session.WaitForFocusedAutomationId(12, "RecordUnplannedRepairButton"));
            session.SendKeysToActiveElement(Keys.Enter);
        }

        session.WithinWindow("HistoryEditorWindow");
        Assert.Equal("Zaznamenat neplánovanou opravu", session.GetNameByAccessibilityId("HistoryEditorHeadingText"));
        Assert.Equal("Datum neplánované opravy", session.GetNameByAccessibilityId("HistoryEditorDateBox"));
        Assert.Equal("Provedená oprava", session.GetNameByAccessibilityId("HistoryEditorTypeBox"));
        Assert.Equal("Stav tachometru při neplánované opravě v km", session.GetNameByAccessibilityId("HistoryEditorOdometerBox"));
        Assert.Equal("Cena neplánované opravy", session.GetNameByAccessibilityId("HistoryEditorCostBox"));
        Assert.Equal("Poznámka k neplánované opravě", session.GetNameByAccessibilityId("HistoryEditorNoteBox"));
        Assert.Equal("Uložit neplánovanou opravu", session.GetNameByAccessibilityId("SaveHistoryButton"));
        Assert.Equal("Zrušit zadávání neplánované opravy", session.GetNameByAccessibilityId("CancelHistoryButton"));
        Assert.Equal("HistoryEditorDateBox", session.WaitForFocusedAutomationId(12, "HistoryEditorDateBox"));
        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        Assert.Equal("CancelHistoryButton", session.WaitForFocusedAutomationId(12, "CancelHistoryButton"));
        session.SendKeysToActiveElement(Keys.Tab);
        Assert.Equal("HistoryEditorDateBox", session.WaitForFocusedAutomationId(12, "HistoryEditorDateBox"));
        session.SendKeysToActiveElement(Keys.Tab);
        Assert.Equal("HistoryEditorTypeBox", session.WaitForFocusedAutomationId(12, "HistoryEditorTypeBox"));
        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        Assert.Equal("HistoryEditorDateBox", session.WaitForFocusedAutomationId(12, "HistoryEditorDateBox"));
        session.SendKeysToActiveElement(Keys.Escape);
        session.WaitForElementToDisappearByAccessibilityId("CancelHistoryButton");
        session.WithinWindow(origin == "window" ? "HistoryWindow" : "MainWindow");
        Assert.Equal("RecordUnplannedRepairButton", session.WaitForFocusedAutomationId(12, "RecordUnplannedRepairButton"));
        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        Assert.Equal("CreateHistoryButton", session.WaitForFocusedAutomationId(12, "CreateHistoryButton"));
        session.SendKeysToActiveElement(Keys.Tab);
        Assert.Equal("RecordUnplannedRepairButton", session.WaitForFocusedAutomationId(12, "RecordUnplannedRepairButton"));
        Assert.Equal(original.HistoryEntries, ReadPersistedData(session).HistoryEntries);

        session.SendKeysToActiveElement(Keys.Enter);
        session.WithinWindow("HistoryEditorWindow");
        session.ReplaceTextByAccessibilityId("HistoryEditorDateBox", "31.02.2026");
        session.SendKeysToActiveElement(Keys.Control + "s");
        Assert.Equal("HistoryEditorDateBox", session.WaitForFocusedAutomationId(12, "HistoryEditorDateBox"));
        session.ReplaceTextByAccessibilityId("HistoryEditorDateBox", "9.9.2026");
        session.SendKeysToActiveElement(Keys.Control + "s");
        Assert.Equal("HistoryEditorTypeBox", session.WaitForFocusedAutomationId(12, "HistoryEditorTypeBox"));
        session.ReplaceTextByAccessibilityId("HistoryEditorTypeBox", "Appium: výměna prasklé pružiny");
        session.ReplaceTextByAccessibilityId("HistoryEditorOdometerBox", "123456");
        session.ReplaceTextByAccessibilityId("HistoryEditorCostBox", "2500,50");
        session.SendKeysToActiveElement(Keys.Control + "s");
        session.WaitForElementToDisappearByAccessibilityId("SaveHistoryButton");
        session.WithinWindow(origin == "window" ? "HistoryWindow" : "MainWindow");
        Assert.Equal("RecordUnplannedRepairButton", session.WaitForFocusedAutomationId(12, "RecordUnplannedRepairButton"));
        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        Assert.Equal("DeleteHistoryButton", session.WaitForFocusedAutomationId(12, "DeleteHistoryButton"));
        session.SendKeysToActiveElement(Keys.Tab);
        Assert.Equal("RecordUnplannedRepairButton", session.WaitForFocusedAutomationId(12, "RecordUnplannedRepairButton"));

        var data = ReadPersistedData(session);
        var saved = Assert.Single(data.HistoryEntries, item => item.EventType == "Appium: výměna prasklé pružiny");
        Assert.Equal(original.HistoryEntries.Count + 1, data.HistoryEntries.Count);
        Assert.Equal("09.09.2026", saved.EventDate);
        Assert.Equal("123456", saved.Odometer);
        Assert.Equal("2500.5", saved.Cost);
        Assert.Equal(original.MaintenancePlans, data.MaintenancePlans);
        Assert.Equal(original.Records, data.Records);
        AssertSqliteRuntimeDataOnly(session.TemporaryDataPath!);

        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        Assert.Equal("DeleteHistoryButton", session.WaitForFocusedAutomationId(12, "DeleteHistoryButton"));
        var selectedRepair = session.GetSelectedListItem("HistoryListBox");
        Assert.Contains(saved.EventType, selectedRepair.GetAttribute("Name"));
        session.SendKeysToActiveElement(Keys.Enter);
        session.WithinWindow("ConfirmationWindow");
        Assert.Equal("ConfirmationCancelButton", session.WaitForFocusedAutomationId(12, "ConfirmationCancelButton"));
        session.SendKeysToActiveElement(Keys.Escape);
        session.WaitForElementToDisappearByAccessibilityId("ConfirmationConfirmButton");
        session.WithinWindow(origin == "window" ? "HistoryWindow" : "MainWindow");
        session.WaitForElementFocus(selectedRepair);
        Assert.Equal(selectedRepair, session.GetSelectedListItem("HistoryListBox"));
        Assert.Equal(data.HistoryEntries, ReadPersistedData(session).HistoryEntries);
    }

    [AppiumTheory]
    [InlineData("menu")]
    [InlineData("detail")]
    public void Pending_repairs_support_modal_create_reschedule_and_complete_when_appium_is_available(string origin)
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, requireIsolation: true)) throw new InvalidOperationException(reason);
        using var session = startedSession!;
        var original = ReadPersistedData(session);
        session.WaitForMainWindowForeground();
        session.WaitForPopulatedListFocus("VehicleListBox");
        if (origin == "menu") session.ClickMenuItem("VehicleMenuRoot", "OpenRepairsMenuItem");
        else
        {
            session.ClickByAccessibilityId("DetailTabButton");
            // Tab also scrolls the related action into view on smaller displays.
            for (var i = 0; i < 35 && session.GetFocusedAutomationId() != "OpenDetailRepairsButton"; i++)
                session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal("OpenDetailRepairsButton", session.WaitForFocusedAutomationId(12, "OpenDetailRepairsButton"));
            session.SendKeysToActiveElement(Keys.Enter);
        }
        session.WithinWindow("RepairsWindow");
        Assert.Equal("NewRepairButton", session.WaitForFocusedAutomationId(12, "NewRepairButton"));
        session.ClickByAccessibilityId("NewRepairButton");
        session.WithinWindow("RepairEditorWindow");
        Assert.Equal("RepairTitleBox", session.WaitForFocusedAutomationId(12, "RepairTitleBox"));
        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        Assert.Equal("CancelRepairButton", session.WaitForFocusedAutomationId(12, "CancelRepairButton"));
        session.SendKeysToActiveElement(Keys.Tab);
        Assert.Equal("RepairTitleBox", session.WaitForFocusedAutomationId(12, "RepairTitleBox"));
        session.SendKeysToActiveElement(Keys.Tab);
        Assert.Equal("RepairDescriptionBox", session.WaitForFocusedAutomationId(12, "RepairDescriptionBox"));
        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        Assert.Equal("RepairTitleBox", session.WaitForFocusedAutomationId(12, "RepairTitleBox"));
        session.SendKeysToActiveElement(Keys.Escape);
        session.WaitForElementToDisappearByAccessibilityId("SaveRepairButton");
        session.WithinWindow("RepairsWindow");
        Assert.Equal("NewRepairButton", session.WaitForFocusedAutomationId(12, "NewRepairButton"));
        Assert.Empty(ReadPersistedData(session).Repairs);
        session.ClickByAccessibilityId("NewRepairButton");
        session.WithinWindow("RepairEditorWindow");
        session.ReplaceTextByAccessibilityId("RepairTitleBox", "Appium: závada topení");
        session.ReplaceTextByAccessibilityId("RepairReportedDateBox", "31.2.2026");
        session.SendKeysToActiveElement(Keys.Control + "s");
        Assert.Equal("RepairReportedDateBox", session.WaitForFocusedAutomationId(12, "RepairReportedDateBox"));
        session.ReplaceTextByAccessibilityId("RepairReportedDateBox", "1.9.2026");
        session.ReplaceTextByAccessibilityId("RepairPlannedDateBox", "20.9.2026");
        session.SendKeysToActiveElement(Keys.Control + "s");
        session.WaitForElementToDisappearByAccessibilityId("SaveRepairButton");
        session.WithinWindow("RepairsWindow");
        Assert.Equal("NewRepairButton", session.WaitForFocusedAutomationId(12, "NewRepairButton"));
        session.ClickByAccessibilityId("RescheduleRepairButton");
        session.WithinWindow("RepairEditorWindow");
        Assert.Equal("RepairPlannedDateBox", session.WaitForFocusedAutomationId(12, "RepairPlannedDateBox"));
        Assert.Equal("Nový termín opravy", session.GetNameByAccessibilityId("RepairPlannedDateBox"));
        Assert.Contains("Appium: závada topení", session.GetNameByAccessibilityId("RepairContextText"));
        session.ReplaceTextByAccessibilityId("RepairReasonBox", "Čekání na náhradní díl");
        session.SendKeysToActiveElement(Keys.Control + "s");
        Assert.Equal("RepairPlannedDateBox", session.WaitForFocusedAutomationId(12, "RepairPlannedDateBox"));
        Assert.Contains("nezměnil", session.GetNameByAccessibilityId("RepairEditorStatusText"));
        Assert.Empty(Assert.Single(ReadPersistedData(session).Repairs).ScheduleChanges);
        session.ReplaceTextByAccessibilityId("RepairPlannedDateBox", "30.9.2026");
        session.SendKeysToActiveElement(Keys.Control + "s");
        session.WaitForElementToDisappearByAccessibilityId("SaveRepairButton");
        session.WithinWindow("RepairsWindow");
        Assert.Equal("RescheduleRepairButton", session.WaitForFocusedAutomationId(12, "RescheduleRepairButton"));
        session.ClickByAccessibilityId("CompleteRepairButton");
        session.WithinWindow("RepairEditorWindow");
        Assert.Equal("RepairHistoryBox", session.WaitForFocusedAutomationId(12, "RepairHistoryBox"));
        Assert.Contains("CZK", session.GetNameByAccessibilityId("RepairCostBox"));
        session.ReplaceTextByAccessibilityId("RepairCompletedDateBox", "21.9.2026");
        session.ReplaceTextByAccessibilityId("RepairCostBox", "2500,50");
        session.ReplaceTextByAccessibilityId("RepairReasonBox", "Appium: oprava topení");
        session.SendKeysToActiveElement(Keys.Control + "s");
        session.WaitForElementToDisappearByAccessibilityId("SaveRepairButton");
        session.WithinWindow("RepairsWindow");
        var persisted = ReadPersistedData(session);
        var repair = Assert.Single(persisted.Repairs);
        Assert.Equal("repaired", repair.State);
        Assert.Equal("30.09.2026", repair.PlannedDate);
        Assert.Equal("Čekání na náhradní díl", Assert.Single(repair.ScheduleChanges).Reason);
        Assert.Equal("2500.5", persisted.HistoryEntries.Single(h => h.Id == repair.HistoryEntryId).Cost);
        var detail = session.CopyTextByAccessibilityId("RepairDetailBox");
        Assert.Contains("Appium: oprava topení", detail);
        Assert.Contains("Kč", detail);
        var compact = string.Concat(detail.Where(c => !char.IsWhiteSpace(c)));
        Assert.Contains("21.9.2026", compact.Replace(".09.", ".9.", StringComparison.Ordinal));
        Assert.Contains("30.9.2026", compact.Replace(".09.", ".9.", StringComparison.Ordinal));
        Assert.Equal(original.HistoryEntries.Count + 1, persisted.HistoryEntries.Count);
        Assert.Equal(original.MaintenancePlans, persisted.MaintenancePlans);
        session.ClickByAccessibilityId("NewRepairButton");
        session.WithinWindow("RepairEditorWindow");
        session.ReplaceTextByAccessibilityId("RepairTitleBox", "Appium: nedostupný díl");
        session.SendKeysToActiveElement(Keys.Control + "s");
        session.WaitForElementToDisappearByAccessibilityId("SaveRepairButton");
        session.WithinWindow("RepairsWindow");
        session.ClickByAccessibilityId("CannotRepairButton");
        session.WithinWindow("RepairEditorWindow");
        Assert.Equal("RepairReasonBox", session.WaitForFocusedAutomationId(12, "RepairReasonBox"));
        session.SendKeysToActiveElement(Keys.Control + "s");
        Assert.Equal("RepairReasonBox", session.WaitForFocusedAutomationId(12, "RepairReasonBox"));
        session.ReplaceTextByAccessibilityId("RepairReasonBox", "Náhradní díl se nevyrábí");
        session.SendKeysToActiveElement(Keys.Control + "s");
        session.WaitForElementToDisappearByAccessibilityId("SaveRepairButton");
        session.WithinWindow("RepairsWindow");
        var unresolved = ReadPersistedData(session).Repairs.Single(r => r.Title == "Appium: nedostupný díl");
        Assert.Equal("unrepairable", unresolved.State);
        Assert.Equal("Náhradní díl se nevyrábí", unresolved.Resolution);
        Assert.Equal(original.HistoryEntries.Count + 1, ReadPersistedData(session).HistoryEntries.Count);
        session.ClickByAccessibilityId("CloseRepairsButton");
        session.WithinWindow("MainWindow");
        session.ClickByAccessibilityId("AuditTabButton");
        session.ReplaceTextByAccessibilityId("AuditSearchBox", "Appium: nedostupný díl");
        session.ClickByAccessibilityId("AuditOpenItemButton");
        session.WithinWindow("RepairsWindow");
        Assert.Contains("Appium: nedostupný díl", session.CopyTextByAccessibilityId("RepairDetailBox"));
        session.ClickByAccessibilityId("CloseRepairsButton");
        session.WithinWindow("MainWindow");
        AssertSqliteRuntimeDataOnly(session.TemporaryDataPath!);
    }

    [AppiumFact]
    public void Fuel_editor_runs_in_standalone_window_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("FuelTabButton");
            session.ClickByAccessibilityId("OpenFuelWindowButton");
            session.ClickByAccessibilityId("CreateFuelButton");
            session.WithinWindow("FuelEditorWindow");

            Assert.Equal("Datum tankování", session.GetNameByAccessibilityId("FuelEditorDateBox"));
            Assert.Equal("Typ paliva", session.GetNameByAccessibilityId("FuelEditorFuelTypeBox"));
            Assert.Equal("Detail paliva", session.GetNameByAccessibilityId("FuelEditorFuelDetailBox"));
            Assert.Equal("Místo tankování", session.GetNameByAccessibilityId("FuelEditorStationBox"));

            session.ReplaceTextByAccessibilityId("FuelEditorDateBox", "20.10.2026");
            session.ClickByAccessibilityId("FuelEditorFuelTypeBox");
            session.ClickByName("Nafta");
            session.ReplaceTextByAccessibilityId("FuelEditorFuelDetailBox", "Shell FuelSave");
            session.ReplaceTextByAccessibilityId("FuelEditorStationBox", "Shell Brno Vídeňská");
            session.ReplaceTextByAccessibilityId("FuelEditorVolumeBox", "38,5");
            session.ReplaceTextByAccessibilityId("FuelEditorTotalCostBox", "1890");
            session.ReplaceTextByAccessibilityId("FuelEditorOdometerBox", "123789");
            session.ReplaceTextByAccessibilityId("FuelEditorNoteBox", "Appium tankování");
            session.ClickByAccessibilityId("SaveFuelButton");
            session.WaitForElementToDisappearByAccessibilityId("SaveFuelButton");
            var saved = Assert.Single(ReadPersistedData(session).FuelEntries, item => item.Note == "Appium tankování");
            Assert.Equal("123789", saved.Odometer);
            Assert.Equal(38.5m, decimal.Parse(saved.Liters, System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(1890m, decimal.Parse(saved.TotalCost, System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal("Shell Brno Vídeňská", saved.Station);
        }
    }

    [AppiumFact]
    public void Maintenance_editor_runs_in_standalone_window_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("MaintenanceTabButton");
            session.ClickByAccessibilityId("OpenMaintenanceWindowButton");
            session.ClickByAccessibilityId("CreateMaintenanceButton");
            session.WithinWindow("MaintenanceEditorWindow");

            Assert.Equal("Název servisního úkonu", session.GetNameByAccessibilityId("MaintenanceEditorTitleBox"));
            Assert.Equal("Interval údržby v km", session.GetNameByAccessibilityId("MaintenanceEditorIntervalDistanceBox"));

            session.ReplaceTextByAccessibilityId("MaintenanceEditorTitleBox", "Motorový olej");
            session.ReplaceTextByAccessibilityId("MaintenanceEditorIntervalDistanceBox", "15000");
            session.ReplaceTextByAccessibilityId("MaintenanceEditorIntervalMonthsBox", "12");
            session.ReplaceTextByAccessibilityId("MaintenanceEditorLastServiceDateBox", "01.04.2026");
            session.ReplaceTextByAccessibilityId("MaintenanceEditorLastServiceOdometerBox", "120000");
            session.ReplaceTextByAccessibilityId("MaintenanceEditorNoteBox", "Appium servisní plán");
            session.ClickByAccessibilityId("SaveMaintenanceButton");
            session.WaitForElementToDisappearByAccessibilityId("SaveMaintenanceButton");
            var saved = Assert.Single(ReadPersistedData(session).MaintenancePlans, item => item.Note == "Appium servisní plán");
            Assert.Equal("15000", saved.IntervalKm);
            Assert.Equal("12", saved.IntervalMonths);
            Assert.Equal("120000", saved.LastServiceOdometer);
        }
    }

    [AppiumFact]
    public void Vehicle_detail_editor_shift_tab_from_name_returns_focus_to_cancel_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("DetailTabButton");
            session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
            session.ClickByAccessibilityId("CreateVehicleButton");
            session.ClickByAccessibilityId("VehicleEditorNameBox");
            Assert.Equal("VehicleEditorNameBox", session.WaitForFocusedAutomationId(12, "VehicleEditorNameBox"));
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);

            Assert.Equal("CancelVehicleButton", session.GetFocusedAutomationId());
        }
    }

    [AppiumTheory]
    [InlineData("DetailTabButton", "CreateVehicleButton", "VehicleEditorWindow", "VehicleEditorNameBox", "VehicleEditorCategoryBox", "CancelVehicleButton")]
    [InlineData("HistoryTabButton", "CreateHistoryButton", "HistoryEditorWindow", "HistoryEditorDateBox", "HistoryEditorTypeBox", "CancelHistoryButton")]
    [InlineData("FuelTabButton", "CreateFuelButton", "FuelEditorWindow", "FuelEditorDateBox", "FuelEditorFuelTypeBox", "CancelFuelButton")]
    [InlineData("ReminderTabButton", "CreateReminderButton", "ReminderEditorWindow", "ReminderEditorTitleBox", "ReminderEditorDueDateBox", "CancelReminderButton")]
    [InlineData("MaintenanceTabButton", "CreateMaintenanceButton", "MaintenanceEditorWindow", "MaintenanceTemplateComboBox", "MaintenanceEditorTitleBox", "CancelMaintenanceButton")]
    [InlineData("RecordTabButton", "CreateRecordButton", "RecordEditorWindow", "RecordEditorTypeBox", "RecordEditorTitleBox", "CancelRecordButton")]
    public void Editor_dialog_shift_tab_wraps_only_from_first_field_when_appium_is_available(
        string tabButtonAutomationId,
        string createButtonAutomationId,
        string editorWindowAutomationId,
        string firstFieldAutomationId,
        string secondFieldAutomationId,
        string cancelButtonAutomationId)
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId(tabButtonAutomationId);
            // Some shell cards are read-only; every workflow exposes editing in its workspace window.
            var (openButton, workspaceWindow) = editorWindowAutomationId switch
            {
                "VehicleEditorWindow" => ("OpenVehicleDetailWindowButton", "VehicleDetailWindow"),
                "HistoryEditorWindow" => ("OpenHistoryWindowButton", "HistoryWindow"),
                "FuelEditorWindow" => ("OpenFuelWindowButton", "FuelWindow"),
                "ReminderEditorWindow" => ("OpenReminderWindowButton", "RemindersWindow"),
                "MaintenanceEditorWindow" => ("OpenMaintenanceWindowButton", "MaintenanceWindow"),
                "RecordEditorWindow" => ("OpenRecordWindowButton", "RecordsWindow"),
                _ => throw new ArgumentOutOfRangeException(nameof(editorWindowAutomationId))
            };
            session.ClickByAccessibilityId(openButton);
            session.WithinWindow(workspaceWindow);
            session.ClickByAccessibilityId(createButtonAutomationId);

            session.WithinWindow(editorWindowAutomationId);
            Assert.Equal(firstFieldAutomationId, session.WaitForFocusedAutomationId(12, firstFieldAutomationId));

            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal(cancelButtonAutomationId, session.WaitForFocusedAutomationId(12, cancelButtonAutomationId));

            // Tab from Cancel returns to the first field without opening a ComboBox popup.
            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal(firstFieldAutomationId, session.WaitForFocusedAutomationId(12, firstFieldAutomationId));

            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal(secondFieldAutomationId, session.WaitForFocusedAutomationId(12, secondFieldAutomationId));

            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal(firstFieldAutomationId, session.WaitForFocusedAutomationId(12, firstFieldAutomationId));

            session.SendKeysToActiveElement(Keys.Escape);
            session.WaitForElementToDisappearByAccessibilityId(cancelButtonAutomationId);
        }
    }

    [AppiumFact]
    public void Vehicle_detail_editor_keeps_standard_textbox_cursor_navigation_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("DetailTabButton");
            session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
            session.WithinWindow("VehicleDetailWindow");
            session.ClickByAccessibilityId("EditVehicleButton");
            session.WithinWindow("VehicleEditorWindow");
            session.ReplaceTextByAccessibilityId("VehicleEditorNameBox", "Abcd");
            session.ClickByAccessibilityId("VehicleEditorNameBox");
            Assert.Equal("VehicleEditorNameBox", session.WaitForFocusedAutomationId(12, "VehicleEditorNameBox"));

            session.SendKeysToActiveElement(Keys.ArrowLeft + Keys.ArrowLeft);
            session.WaitUntilCondition(
                () => session.GetNameByAccessibilityId("TextEditingLiveRegion", 1).Contains("pozice 2 z 4", StringComparison.CurrentCulture),
                "Textový live region neoznámil očekávanou pozici kurzoru.",
                timeoutSeconds: 6);

            session.SendKeysToActiveElement(Keys.Backspace + "X");

            Assert.Equal("AXcd", session.CopyTextByAccessibilityId("VehicleEditorNameBox"));
        }
    }

    [AppiumFact]
    public void Vehicle_detail_editor_opens_combobox_with_arrow_key_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("DetailTabButton");
            session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
            session.WithinWindow("VehicleDetailWindow");
            session.ClickByAccessibilityId("EditVehicleButton");
            session.WithinWindow("VehicleEditorWindow");
            Assert.Equal("VehicleEditorNameBox", session.WaitForFocusedAutomationId(12, "VehicleEditorNameBox"));
            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal("VehicleEditorCategoryBox", session.WaitForFocusedAutomationId(12, "VehicleEditorCategoryBox"));
            Assert.Equal("Collapsed", session.GetExpandCollapseStateByAccessibilityId("VehicleEditorCategoryBox"));

            session.SendKeysToActiveElement(Keys.ArrowDown);

            session.WaitUntilCondition(
                () => session.GetExpandCollapseStateByAccessibilityId("VehicleEditorCategoryBox") == "Expanded",
                "ArrowDown must expand the focused category without a mouse click or Alt.");
            Assert.NotNull(session.WaitForElementByName("Motocykly", 6));
        }
    }

    [AppiumFact]
    public void Vehicle_delete_confirmation_returns_to_the_detail_without_removing_data()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, requireIsolation: true))
            throw new InvalidOperationException(reason);

        using var session = startedSession!;
        session.ClickByAccessibilityId("DetailTabButton");
        session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
        session.WithinWindow("VehicleDetailWindow");
        var original = ReadPersistedData(session).Vehicles;
        Assert.NotEmpty(original);
        session.ClickByAccessibilityId("DeleteVehicleButton");
        session.WithinWindow("ConfirmationWindow");
        Assert.Equal("ConfirmationCancelButton", session.WaitForFocusedAutomationId(12, "ConfirmationCancelButton"));
        session.SendKeysToActiveElement(Keys.Tab);
        Assert.Equal("ConfirmationMessageBox", session.WaitForFocusedAutomationId(12, "ConfirmationMessageBox"));
        Assert.False(string.IsNullOrWhiteSpace(session.GetNameByAccessibilityId("ConfirmationMessageBox")));
        session.SendKeysToActiveElement(Keys.Escape);
        session.WaitForElementToDisappearByAccessibilityId("ConfirmationConfirmButton");
        session.WithinWindow("VehicleDetailWindow");
        Assert.Equal("DeleteVehicleButton", session.WaitForFocusedAutomationId(12, "DeleteVehicleButton"));
        Assert.Equal(original, ReadPersistedData(session).Vehicles);
    }

    [AppiumFact]
    public void Vehicle_editor_conflict_keeps_focus_and_draft_without_replacing_newer_data()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason, requireIsolation: true))
            throw new InvalidOperationException(reason);

        using var session = startedSession!;
        session.ClickByAccessibilityId("DetailTabButton");
        session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
        session.WithinWindow("VehicleDetailWindow");
        session.ClickByAccessibilityId("EditVehicleButton");
        session.WithinWindow("VehicleEditorWindow");
        const string draft = "Unsaved conflict test";
        session.ReplaceTextByAccessibilityId("VehicleEditorNameBox", draft);

        var current = ReadPersistedData(session);
        current.Settings.SetValue("test", "concurrent_edit", "newer");
        var dataPath = session.TemporaryDataPath!;
        var root = new VehimapDataRoot(Path.GetDirectoryName(dataPath)!, dataPath, true);
        new SqliteVehimapDataStore().SaveAsync(root, current).GetAwaiter().GetResult();
        session.ClickByAccessibilityId("SaveVehicleButton");

        Assert.Equal("VehicleEditorNameBox", session.WaitForFocusedAutomationId(12, "VehicleEditorNameBox"));
        Assert.Contains("Databáze se od načtení změnila", session.GetNameByAccessibilityId("VehicleEditorStatusText"));
        Assert.Equal(draft, session.CopyTextByAccessibilityId("VehicleEditorNameBox"));
        var persisted = ReadPersistedData(session);
        Assert.Equal("newer", persisted.Settings.GetValue("test", "concurrent_edit"));
        Assert.Equal(current.Vehicles, persisted.Vehicles);
        session.ClickByAccessibilityId("CancelVehicleButton");
        session.WaitForElementToDisappearByAccessibilityId("SaveVehicleButton");
        session.WithinWindow("VehicleDetailWindow");
        Assert.Equal("EditVehicleButton", session.WaitForFocusedAutomationId(12, "EditVehicleButton"));
    }

    [AppiumFact]
    public void Vehicle_detail_save_returns_focus_to_primary_action_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("DetailTabButton");
            session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
            session.WithinWindow("VehicleDetailWindow");
            session.ClickByAccessibilityId("EditVehicleButton");
            session.WithinWindow("VehicleEditorWindow");
            session.ReplaceTextByAccessibilityId("VehicleEditorNameBox", "Milena accessibility test");

            session.ReplaceTextByAccessibilityId("VehicleEditorNextTkBox", "31.02.2028");
            session.ClickByAccessibilityId("SaveVehicleButton");
            Assert.Equal("VehicleEditorNextTkBox", session.WaitForFocusedAutomationId(12, "VehicleEditorNextTkBox"));
            session.ReplaceTextByAccessibilityId("VehicleEditorLastTkBox", "29.2.2028");
            session.ReplaceTextByAccessibilityId("VehicleEditorNextTkBox", "3.7.2029");
            session.ReplaceTextByAccessibilityId("VehicleEditorGreenCardFromBox", "4.7.2028");
            session.ReplaceTextByAccessibilityId("VehicleEditorGreenCardToBox", "3.7.2029");

            session.ClickByAccessibilityId("SaveVehicleButton");
            session.WaitForElementToDisappearByAccessibilityId("SaveVehicleButton");
            session.WithinWindow("VehicleDetailWindow");

            Assert.Equal("EditVehicleButton", session.WaitForFocusedAutomationId(12, "EditVehicleButton"));

            var saved = Assert.Single(ReadPersistedData(session).Vehicles, item => item.Name == "Milena accessibility test");
            Assert.Equal("29.02.2028", saved.LastTk);
            Assert.Equal("03.07.2029", saved.NextTk);
            Assert.Equal("04.07.2028", saved.GreenCardFrom);
            Assert.Equal("03.07.2029", saved.GreenCardTo);

            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal("DeleteVehicleButton", session.WaitForFocusedAutomationId(12, "DeleteVehicleButton"));

            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal("EditVehicleButton", session.WaitForFocusedAutomationId(12, "EditVehicleButton"));
        }
    }

    [AppiumFact]
    public void Vehicle_detail_cancel_returns_focus_to_primary_action_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("DetailTabButton");
            session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
            session.WithinWindow("VehicleDetailWindow");
            session.ClickByAccessibilityId("EditVehicleButton");
            session.WithinWindow("VehicleEditorWindow");
            session.ReplaceTextByAccessibilityId("VehicleEditorNameBox", "Milena cancel accessibility test");

            session.ClickByAccessibilityId("CancelVehicleButton");
            session.WaitForElementToDisappearByAccessibilityId("CancelVehicleButton");
            session.WithinWindow("VehicleDetailWindow");

            Assert.Equal("EditVehicleButton", session.WaitForFocusedAutomationId(12, "EditVehicleButton"));

            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal("DeleteVehicleButton", session.WaitForFocusedAutomationId(12, "DeleteVehicleButton"));
        }
    }

    [AppiumFact]
    public void Cancelling_modal_editor_discards_changes_and_restores_workspace_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("ReminderTabButton");
            session.ClickByAccessibilityId("OpenReminderWindowButton");
            session.ClickByAccessibilityId("CreateReminderButton");
            session.SendKeysByAccessibilityId("ReminderEditorTitleBox", "Rozpracovaná připomínka");

            session.WithinWindow("ReminderEditorWindow");
            session.ClickByAccessibilityId("CancelReminderButton");
            session.WaitForElementToDisappearByAccessibilityId("CancelReminderButton");
            session.WithinWindow("RemindersWindow");
            Assert.True(session.IsEnabledByAccessibilityId("CloseRemindersWindowButton"));
            Assert.Contains(session.WaitForFocusedAutomationId(12, "VehicleRemindersListBox", "CreateReminderButton"), new[] { "VehicleRemindersListBox", "CreateReminderButton" });
        }
    }

    [AppiumFact]
    public void Main_menu_data_and_quick_actions_expose_expected_action_states_and_route_current_alert_when_appium_is_available()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            session.ClickByAccessibilityId("FileMenuRoot");
            Assert.NotNull(session.WaitForElementByAccessibilityId("CreateAutomaticBackupNowMenuItem"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenAutomaticBackupFolderMenuItem"));
            Assert.True(session.IsEnabledByAccessibilityId("CreateAutomaticBackupNowMenuItem"));
            Assert.True(session.IsEnabledByAccessibilityId("OpenAutomaticBackupFolderMenuItem"));
            Assert.True(session.IsEnabledByAccessibilityId("CheckDataStoreHealthMenuItem"));
            session.ClickByAccessibilityId("CheckDataStoreHealthMenuItem");
            Assert.NotNull(session.WaitForElementByAccessibilityId("DataStoreHealthWindow"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("CopyDataStoreHealthDetailsButton"));
            session.ClickByAccessibilityId("CloseDataStoreHealthButton");
            session.WaitForElementToDisappearByAccessibilityId("DataStoreHealthWindow");

            session.ClickByAccessibilityId("FileMenuRoot");
            session.SendKeysToActiveElement(Keys.Escape);

            session.ClickByAccessibilityId("QuickActionsMenuRoot");
            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenBackgroundNotificationMenuItem"));
            Assert.True(session.IsEnabledByAccessibilityId("OpenBackgroundNotificationMenuItem"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenNearestReminderMenuItem"));
            Assert.False(session.IsEnabledByAccessibilityId("OpenNearestTechnicalMenuItem"));
            Assert.True(session.IsEnabledByAccessibilityId("OpenNearestReminderMenuItem"));
            Assert.True(session.IsEnabledByAccessibilityId("ReviewRecordsMenuItem"));

            session.ClickByAccessibilityId("OpenBackgroundNotificationMenuItem");

            Assert.NotNull(session.WaitForElementByAccessibilityId("OpenReminderWindowButton"));
            Assert.NotNull(session.WaitForElementByAccessibilityId("ReminderListBox"));
        }
    }

    private static void OpenAndCloseWorkspaceWindow(
        DesktopAppiumTestSession session,
        string tabButtonAutomationId,
        string openButtonAutomationId,
        string closeButtonAutomationId)
    {
        session.ClickByAccessibilityId(tabButtonAutomationId);
        session.ClickByAccessibilityId(openButtonAutomationId);
        Assert.NotNull(session.WaitForElementByAccessibilityId(closeButtonAutomationId));
        session.ClickByAccessibilityId(closeButtonAutomationId);
        session.WaitForElementToDisappearByAccessibilityId(closeButtonAutomationId);
    }
}
