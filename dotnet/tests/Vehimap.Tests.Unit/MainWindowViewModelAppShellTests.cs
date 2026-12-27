// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.ViewModels;
using Vehimap.Domain.Models;
using Vehimap.Platform;
using Vehimap.Storage.Legacy;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class MainWindowViewModelAppShellTests
{
    [Fact]
    public void Load_error_does_not_recommend_replacement_when_disk_is_full()
    {
        var root = new VehimapDataRoot("app", "data", true);
        var error = new IOException("private details", new DataStoreFullException(new InvalidOperationException()));
        var vm = CreateViewModel(root, new FailingLegacyDataStore(error));
        Assert.Contains(DesktopLocalization.GetString("Error.Detail.DiskFull"), vm.LoadError);
        Assert.Contains(DesktopLocalization.GetString("Recovery.SpaceAdvice"), vm.LoadError);
        Assert.DoesNotContain(DesktopLocalization.GetString("Shell.LoadError.CorruptDatabaseAdvice"), vm.LoadError);
        Assert.DoesNotContain("private details", vm.LoadError);
        Assert.False(vm.CanRecoverDatabase);
    }

    [Fact]
    public void Load_error_hides_raw_legacy_parser_details_and_keeps_recovery_message_visible()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var loadException = new LegacyDataLoadException(
            "vehicles.tsv",
            @"C:\vehimap-test\data\vehicles.tsv",
            "Soubor vozidel (vehicles.tsv) se nepodařilo načíst.\nZkontrolujte soubor: C:\\vehimap-test\\data\\vehicles.tsv\nDetail: Řádek vozidel 2 musí obsahovat 12 polí.",
            new FormatException("Řádek vozidel 2 musí obsahovat 12 polí."));

        var viewModel = CreateViewModel(dataRoot, new FailingLegacyDataStore(loadException));

        Assert.Contains("Vybraná data jsou neplatná nebo poškozená", viewModel.LoadError, StringComparison.Ordinal);
        Assert.Contains("Vehimap poškozenou databázi automaticky nemaže", viewModel.LoadError, StringComparison.Ordinal);
        Assert.DoesNotContain("vehicles.tsv", viewModel.LoadError, StringComparison.Ordinal);
        Assert.DoesNotContain("Řádek vozidel", viewModel.LoadError, StringComparison.Ordinal);
    }

    [Fact]
    public void Minimize_to_tray_menu_state_is_exposed_by_view_model()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

        Assert.False(viewModel.IsMinimizeToTrayAvailable);

        viewModel.IsMinimizeToTrayAvailable = true;

        Assert.True(viewModel.IsMinimizeToTrayAvailable);
    }

    [Fact]
    public void Show_dashboard_on_launch_opens_dashboard_tab_after_load()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("app", "show_dashboard_on_launch", "1");

        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

        Assert.True(viewModel.IsDashboardTabSelected);
    }

    [Fact]
    public void Hide_on_launch_suppresses_dashboard_auto_open()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("app", "show_dashboard_on_launch", "1");
        dataSet.Settings.SetValue("app", "hide_on_launch", "1");

        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

        Assert.False(viewModel.IsDashboardTabSelected);
        Assert.True(viewModel.IsDetailTabSelected);
    }

    [Fact]
    public void Dashboard_workspace_syncs_show_on_launch_from_settings()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("app", "show_dashboard_on_launch", "1");

        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

        Assert.True(viewModel.DashboardWorkspace.ShowDashboardOnLaunch);
    }

    [Fact]
    public async Task Dashboard_workspace_show_on_launch_toggle_persists_supported_setting()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("app", "show_dashboard_on_launch", "0");
        dataSet.Settings.SetValue("app", "hide_on_launch", "1");
        var dataStore = new StubLegacyDataStore(dataSet);
        var viewModel = CreateViewModel(dataRoot, dataStore);

        await viewModel.SetDashboardShowOnLaunchAsync(true);

        Assert.True(viewModel.DashboardWorkspace.ShowDashboardOnLaunch);
        Assert.Equal("1", dataStore.CurrentDataSet.Settings.GetValue("app", "show_dashboard_on_launch"));
        Assert.Equal("1", dataStore.CurrentDataSet.Settings.GetValue("app", "hide_on_launch"));
        Assert.Contains("Dashboard se bude zobrazovat", viewModel.ShellStatus);
    }

    [Fact]
    public async Task Dashboard_workspace_show_on_launch_failure_restores_state_without_raw_exception_status()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("app", "show_dashboard_on_launch", "0");
        var dataStore = new StubLegacyDataStore(dataSet)
        {
            SaveException = new IOException("settings.ini nelze zapsat.")
        };
        var viewModel = CreateViewModel(dataRoot, dataStore);

        await viewModel.SetDashboardShowOnLaunchAsync(true);

        Assert.False(viewModel.DashboardWorkspace.ShowDashboardOnLaunch);
        Assert.Contains("Volbu dashboardu při startu se nepodařilo uložit", viewModel.ShellStatus);
        Assert.DoesNotContain("settings.ini", viewModel.ShellStatus, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("nelze zapsat", viewModel.ShellStatus, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Saving_supported_settings_persists_values_and_keeps_other_keys()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("app", "hide_on_launch", "1");
        var dataStore = new StubLegacyDataStore(dataSet);
        var viewModel = CreateViewModel(dataRoot, dataStore);
        var backgroundRefreshCount = 0;
        viewModel.BackgroundRefreshRequested += () => backgroundRefreshCount++;

        await viewModel.SaveSupportedSettingsAsync(new DesktopSupportedSettingsSnapshot(60, 25, 14, 1500, false, true, true, false, 1, 30));

        Assert.Equal(1, backgroundRefreshCount);
        Assert.Equal("60", dataStore.CurrentDataSet.Settings.GetValue("notifications", "technical_reminder_days"));
        Assert.Equal("25", dataStore.CurrentDataSet.Settings.GetValue("notifications", "green_card_reminder_days"));
        Assert.Equal("14", dataStore.CurrentDataSet.Settings.GetValue("notifications", "maintenance_reminder_days"));
        Assert.Equal("1500", dataStore.CurrentDataSet.Settings.GetValue("notifications", "maintenance_reminder_km"));
        Assert.Equal("1", dataStore.CurrentDataSet.Settings.GetValue("app", "show_dashboard_on_launch"));
        Assert.Equal("1", dataStore.CurrentDataSet.Settings.GetValue("app", "hide_on_launch"));
    }

    [Fact]
    public async Task Export_backup_uses_backup_service_and_reports_status()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        var backupService = new StubBackupService
        {
            ExportResult = new BackupExportResult(string.Empty, 2, 1)
        };
        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet), backupService: backupService);

        var status = await viewModel.ExportBackupAsync(@"C:\backups\vehimap.vehimapbak");

        Assert.Equal(@"C:\backups\vehimap.vehimapbak", backupService.ExportedPath);
        Assert.Contains("Záloha byla uložena", status);
        Assert.Contains("Záloha obsahuje 2 spravované přílohy", status);
        Assert.Contains("Byla přeskočena 1 chybějící spravovaná příloha", status);
        Assert.Equal(status, viewModel.ShellStatus);
    }

    [Fact]
    public async Task Export_backup_failure_reports_status_without_crashing_shell()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        var backupService = new StubBackupService
        {
            ExportException = new IOException("Disk je plný.")
        };
        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet), backupService: backupService);

        var status = await viewModel.ExportBackupAsync(@"C:\backups\vehimap.vehimapbak");

        Assert.Contains("Export zálohy se nepodařil", status);
        Assert.Contains("Souborovou operaci se nepodařilo dokončit", status);
        Assert.DoesNotContain("Disk je plný", status);
        Assert.Equal(status, viewModel.ShellStatus);
    }

    [Fact]
    public async Task Import_backup_restores_bundle_and_reports_status()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        var importedData = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_9", "Božena", "Osobní vozidla", "Srazové", "Škoda 100", "2AB3456", "1973", "35", "", "09/2026", "", "10/2026")
            ]
        };
        var dataStore = new StubLegacyDataStore(dataSet);
        var backupService = new StubBackupService
        {
            ImportBundle = new VehimapBackupBundle(importedData, []),
            RestoreResult = new BackupRestoreResult(@"C:\vehimap-test\data\import-backups\2026-04-02_10-00-00", 2)
        };
        var viewModel = CreateViewModel(dataRoot, dataStore, backupService: backupService);
        var backgroundRefreshCount = 0;
        viewModel.BackgroundRefreshRequested += () => backgroundRefreshCount++;

        var outcome = await viewModel.ImportBackupAsync(@"C:\backups\vehimap.vehimapbak");
        var status = outcome.Message;

        Assert.Equal(1, backgroundRefreshCount);
        Assert.Equal(@"C:\backups\vehimap.vehimapbak", backupService.ImportedPath);
        Assert.Equal(@"C:\backups\vehimap.vehimapbak", backupService.RestoredFromPath);
        Assert.Same(dataSet, dataStore.CurrentDataSet);
        Assert.Equal("Božena", viewModel.SelectedVehicle?.Name);
        Assert.Contains("Data byla obnovena ze zálohy", status);
        Assert.Contains(@"C:\vehimap-test\data\import-backups\2026-04-02_10-00-00", status);
        Assert.Contains("Byly obnoveny 2 spravované přílohy", status);
        Assert.Equal(status, viewModel.ShellStatus);
    }

    [Fact]
    public async Task Import_backup_failure_reports_status_without_crashing_shell()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        var backupPath = @"C:\backups\broken.vehimapbak";
        var backupService = new StubBackupService
        {
            ImportException = new LegacyBackupException(
                backupPath,
                $"Zálohu se nepodařilo načíst: {backupPath}. Detail: Soubor není ve formátu zálohy Vehimap.",
                new FormatException("Soubor není ve formátu zálohy Vehimap."))
        };
        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet), backupService: backupService);

        var outcome = await viewModel.ImportBackupAsync(backupPath);
        Assert.True(outcome.RequiresAttention);
        var status = outcome.Message;

        Assert.Contains("Obnova ze zálohy se nepodařila", status);
        Assert.Contains("Vybraná data jsou neplatná nebo poškozená", status);
        Assert.DoesNotContain(backupPath, status);
        Assert.DoesNotContain("formátu zálohy Vehimap", status);
        Assert.Equal(status, viewModel.ShellStatus);
    }

    [Fact]
    public async Task Open_data_folder_uses_current_data_root_and_reports_status()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), "vehimap-open-data-folder-test", Guid.NewGuid().ToString("N"));
        var dataPath = Path.Combine(rootPath, "data");
        var dataRoot = new VehimapDataRoot(rootPath, dataPath, true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        var fileLauncher = new StubFileLauncher();
        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet), fileLauncher: fileLauncher);

        Assert.True(viewModel.CanOpenDataFolder);

        var status = await viewModel.OpenDataFolderAsync();

        Assert.Equal(dataPath, fileLauncher.LastOpenedFolderPath);
        Assert.True(Directory.Exists(dataPath));
        Assert.Contains("Datová složka byla otevřena", status);
        Assert.Contains(dataPath, status);
        Assert.Equal(status, viewModel.ShellStatus);
    }

    [Fact]
    public async Task Open_automatic_backup_folder_uses_data_auto_backups_directory_and_reports_status()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), "vehimap-open-auto-backup-folder-test", Guid.NewGuid().ToString("N"));
        var dataPath = Path.Combine(rootPath, "data");
        var backupDirectory = Path.Combine(dataPath, "auto-backups");
        var dataRoot = new VehimapDataRoot(rootPath, dataPath, true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        var fileLauncher = new StubFileLauncher();
        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet), fileLauncher: fileLauncher);

        Assert.True(viewModel.CanOpenAutomaticBackupFolder);

        var status = await viewModel.OpenAutomaticBackupFolderAsync();

        Assert.Equal(backupDirectory, fileLauncher.LastOpenedFolderPath);
        Assert.True(Directory.Exists(backupDirectory));
        Assert.Contains("Složka automatických záloh byla otevřena", status);
        Assert.Contains(backupDirectory, status);
        Assert.Equal(status, viewModel.ShellStatus);
    }

    [Fact]
    public async Task Create_automatic_backup_now_uses_data_auto_backups_directory_and_reports_status()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), "vehimap-create-auto-backup-test", Guid.NewGuid().ToString("N"));
        var dataPath = Path.Combine(rootPath, "data");
        var backupDirectory = Path.Combine(dataPath, "auto-backups");
        var dataRoot = new VehimapDataRoot(rootPath, dataPath, true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        var dataStore = new StubLegacyDataStore(dataSet);
        var backupService = new StubBackupService
        {
            ExportResult = new BackupExportResult(string.Empty, 1, 0)
        };
        var viewModel = CreateViewModel(dataRoot, dataStore, backupService: backupService);
        var backgroundRefreshCount = 0;
        viewModel.BackgroundRefreshRequested += () => backgroundRefreshCount++;

        Assert.True(viewModel.CanCreateAutomaticBackupNow);

        var status = await viewModel.CreateAutomaticBackupNowAsync();

        Assert.Equal(1, backgroundRefreshCount);
        Assert.NotNull(backupService.ExportedPath);
        Assert.StartsWith(backupDirectory, backupService.ExportedPath, StringComparison.Ordinal);
        Assert.EndsWith(".vehimapbak", backupService.ExportedPath, StringComparison.Ordinal);
        Assert.True(Directory.Exists(backupDirectory));
        Assert.Contains("Automatická záloha byla vytvořena", status);
        Assert.Contains("Záloha obsahuje 1 spravovanou přílohu", status);
        Assert.Equal(backupService.ExportedPath, dataStore.CurrentDataSet.Settings.GetValue("backups", "last_automatic_backup_path"));
        Assert.Equal(status, viewModel.ShellStatus);
    }

    [Fact]
    public void Background_snapshot_reports_overdue_technical_control_even_without_future_dashboard_items()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "03/2026", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("notifications", "technical_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "green_card_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_days", "31");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_km", "1000");

        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

        var snapshot = viewModel.BuildBackgroundSnapshot();

        Assert.True(snapshot.HasNotification);
        Assert.StartsWith("timeline|", snapshot.NotificationKey, StringComparison.Ordinal);
        Assert.Contains("Milena", snapshot.NotificationMessage, StringComparison.Ordinal);
        Assert.Contains("Po termínu", snapshot.NotificationMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Background_snapshot_prioritizes_due_timeline_before_general_audit_items()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "", "1988", "43", "", "01/2000", "05/2025", "12/2099")
            ]
        };
        dataSet.Settings.SetValue("notifications", "technical_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "green_card_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_days", "31");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_km", "1000");

        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

        var snapshot = viewModel.BuildBackgroundSnapshot();

        Assert.True(snapshot.HasNotification);
        Assert.StartsWith("timeline|", snapshot.NotificationKey, StringComparison.Ordinal);
        Assert.Equal("Vehimap: 1 termín k řešení", snapshot.NotificationTitle);
        Assert.Contains("Milena", snapshot.NotificationMessage, StringComparison.Ordinal);
        Assert.Contains("Po termínu", snapshot.NotificationMessage, StringComparison.Ordinal);
        Assert.Contains("Nejbližší k řešení", snapshot.ToolTipText, StringComparison.Ordinal);
        Assert.Contains("Po termínu", snapshot.ToolTipText, StringComparison.Ordinal);
        Assert.StartsWith("Vehimap" + Environment.NewLine, snapshot.ToolTipText, StringComparison.Ordinal);
        Assert.DoesNotContain("Vehimap Desktop", snapshot.ToolTipText, StringComparison.Ordinal);
    }

    [Fact]
    public void Background_snapshot_uses_saved_czech_language_even_when_starting_from_english_culture()
    {
        DesktopLocalization.Configure(new AppCulturePreferences(
            AppCultureService.EnglishLanguage,
            AppCultureService.CommaSeparator,
            AppCultureService.DotSeparator));

        try
        {
            var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
            var dataSet = BuildLocalizedBackgroundDataSet(AppCultureService.CzechLanguage);

            var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

            var snapshot = viewModel.BuildBackgroundSnapshot();

            Assert.True(snapshot.HasNotification);
            Assert.Equal("Vehimap: 1 termín k řešení", snapshot.NotificationTitle);
            Assert.Contains("Konec zelené karty", snapshot.NotificationMessage, StringComparison.Ordinal);
            Assert.Contains("Po termínu", snapshot.NotificationMessage, StringComparison.Ordinal);
            Assert.Contains("1 vozidlo", snapshot.ToolTipText, StringComparison.Ordinal);
            Assert.DoesNotContain("Due dates", snapshot.ToolTipText, StringComparison.Ordinal);
            Assert.DoesNotContain("due date to review", snapshot.NotificationTitle, StringComparison.Ordinal);
        }
        finally
        {
            ResetCzechDesktopLocalization();
        }
    }

    [Fact]
    public void Background_snapshot_uses_saved_english_language_even_when_starting_from_czech_culture()
    {
        ResetCzechDesktopLocalization();

        try
        {
            var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
            var dataSet = BuildLocalizedBackgroundDataSet(AppCultureService.EnglishLanguage);

            var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

            var snapshot = viewModel.BuildBackgroundSnapshot();

            Assert.True(snapshot.HasNotification);
            Assert.Equal("Vehimap: 1 due date to review", snapshot.NotificationTitle);
            Assert.Contains("Vehicle insurance expiry", snapshot.NotificationMessage, StringComparison.Ordinal);
            Assert.Contains("Overdue", snapshot.NotificationMessage, StringComparison.Ordinal);
            Assert.Contains("1 vehicle", snapshot.ToolTipText, StringComparison.Ordinal);
            Assert.DoesNotContain("Termíny", snapshot.ToolTipText, StringComparison.Ordinal);
            Assert.DoesNotContain("termín k řešení", snapshot.NotificationTitle, StringComparison.Ordinal);
        }
        finally
        {
            ResetCzechDesktopLocalization();
        }
    }

    [Fact]
    public void Background_snapshot_uses_audit_notification_when_no_due_timeline_item_exists()
    {
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "", "1988", "43", "", "31.12.2099", "01.05.2025", "31.12.2099")
            ]
        };
        dataSet.Settings.SetValue("notifications", "technical_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "green_card_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_days", "31");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_km", "1000");

        var viewModel = CreateViewModel(dataRoot, new StubLegacyDataStore(dataSet));

        var snapshot = viewModel.BuildBackgroundSnapshot();

        Assert.True(snapshot.HasNotification);
        Assert.StartsWith("audit|", snapshot.NotificationKey, StringComparison.Ordinal);
        Assert.Equal("Vehimap: 1 položka k řešení", snapshot.NotificationTitle);
        Assert.Contains("Chybí SPZ", snapshot.NotificationMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cs-CZ")]
    [InlineData("en-US")]
    public void Background_snapshot_counts_deadlines_not_fuel_or_history_prices(string language)
    {
        try
        {
            var root = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
            var data = BuildLocalizedBackgroundDataSet(language);
            data.Vehicles[0] = data.Vehicles[0] with
            {
                NextTk = "2099-12-31", GreenCardFrom = "2024-01-01", GreenCardTo = "2099-12-31"
            };
            data.HistoryEntries.Add(new("h", "veh_1", "2025-01-01", "Servis", "12000", "1000", ""));
            data.FuelEntries.Add(new("f", "veh_1", "2025-01-02", "12100", "20", "700", true, "Benzin", ""));
            var vm = CreateViewModel(root, new StubLegacyDataStore(data));
            Assert.False(vm.BuildBackgroundSnapshot().HasNotification);

            data.Vehicles[0] = data.Vehicles[0] with { GreenCardTo = "2024-12-31" };
            var overdue = CreateViewModel(root, new StubLegacyDataStore(data)).BuildBackgroundSnapshot();
            Assert.True(overdue.HasNotification);
            Assert.StartsWith("timeline|1|veh_1|green|", overdue.NotificationKey);
        }
        finally
        {
            ResetCzechDesktopLocalization();
        }
    }

    private static MainWindowViewModel CreateViewModel(
        VehimapDataRoot dataRoot,
        ILegacyDataStore dataStore,
        IBackupService? backupService = null,
        IFileLauncher? fileLauncher = null)
    {
        var bootstrapper = new LegacyVehimapBootstrapper(new StubDataRootLocator(dataRoot), dataStore);
        return new MainWindowViewModel(
            dataStore,
            bootstrapper,
            new ManagedAttachmentPathService(),
            fileLauncher ?? new StubFileLauncher(),
            new StubFilePickerService(),
            new LegacyGlobalSearchService(
                new ManagedAttachmentPathService(),
                new LegacyTimelineService(DesktopLocalization.LiveLocalizer),
                DesktopLocalization.LiveLocalizer),
            new LegacyTimelineService(DesktopLocalization.LiveLocalizer),
            new LegacyCalendarExportService(
                new LegacyTimelineService(DesktopLocalization.LiveLocalizer),
                DesktopLocalization.LiveLocalizer),
            new StubTextFileSaveService(),
            backupService ?? new StubBackupService(),
            new StubFileDialogService(),
            new DesktopSupportedSettingsService(),
            new StubBuildInfoProvider(),
            new StubAutostartService());
    }

    private static VehimapDataSet BuildLocalizedBackgroundDataSet(string language)
    {
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "12/2099", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("app", "language", language);
        dataSet.Settings.SetValue("notifications", "technical_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "green_card_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_days", "31");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_km", "1000");
        return dataSet;
    }

    private static void ResetCzechDesktopLocalization()
    {
        DesktopLocalization.Configure(new AppCulturePreferences(
            AppCultureService.CzechLanguage,
            AppCultureService.NoSeparator,
            AppCultureService.CommaSeparator));
    }

    private sealed class StubDataRootLocator : IDataRootLocator
    {
        private readonly VehimapDataRoot _dataRoot;

        public StubDataRootLocator(VehimapDataRoot dataRoot)
        {
            _dataRoot = dataRoot;
        }

        public VehimapDataRoot Resolve(string appBasePath) => _dataRoot;
    }

    private sealed class StubLegacyDataStore : ILegacyDataStore
    {
        public StubLegacyDataStore(VehimapDataSet dataSet)
        {
            CurrentDataSet = dataSet;
        }

        public VehimapDataSet CurrentDataSet { get; set; }

        public Exception? SaveException { get; init; }

        public Task<VehimapDataSet> LoadAsync(VehimapDataRoot dataRoot, CancellationToken cancellationToken = default)
            => Task.FromResult(CurrentDataSet);

        public Task SaveAsync(VehimapDataRoot dataRoot, VehimapDataSet dataSet, CancellationToken cancellationToken = default)
        {
            if (SaveException is not null)
            {
                throw SaveException;
            }

            CurrentDataSet = dataSet;
            return Task.CompletedTask;
        }
    }

    private sealed class FailingLegacyDataStore : ILegacyDataStore
    {
        private readonly Exception _exception;

        public FailingLegacyDataStore(Exception exception)
        {
            _exception = exception;
        }

        public Task<VehimapDataSet> LoadAsync(VehimapDataRoot dataRoot, CancellationToken cancellationToken = default)
            => Task.FromException<VehimapDataSet>(_exception);

        public Task SaveAsync(VehimapDataRoot dataRoot, VehimapDataSet dataSet, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class StubFileLauncher : IFileLauncher
    {
        public string? LastOpenedFolderPath { get; private set; }

        public Task OpenAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task OpenFolderAsync(string path, CancellationToken cancellationToken = default)
        {
            LastOpenedFolderPath = path;
            return Task.CompletedTask;
        }
    }

    private sealed class StubTextFileSaveService : ITextFileSaveService
    {
        public Task<string?> SaveTextAsync(string title, string suggestedFileName, string content, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }

    private sealed class StubFilePickerService : IFilePickerService
    {
        public Task<string?> PickFileAsync(string title, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }

    private sealed class StubFileDialogService : IFileDialogService
    {
        public Task<string?> PickOpenFileAsync(string title, string fileTypeName, string defaultExtension, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);

        public Task<string?> PickSaveFileAsync(string title, string suggestedFileName, string fileTypeName, string defaultExtension, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }

    private sealed class StubBuildInfoProvider : IAppBuildInfoProvider
    {
        public AppBuildInfo GetCurrent() => new(
            "Vehimap",
            "1.0.2",
            "1.0.2.0",
            "vývojový Avalonia shell",
            @"C:\vehimap\Vehimap.exe",
            "Windows",
            ".NET 10",
            "https://example.com/latest.ini",
            "https://example.com/release",
            @"C:\vehimap\Vehimap.Updater.exe",
            false);
    }

    private sealed class StubAutostartService : IAutostartService
    {
        public Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubBackupService : IBackupService
    {
        public string? ExportedPath { get; private set; }
        public string? ImportedPath { get; private set; }
        public string? RestoredFromPath { get; private set; }
        public VehimapBackupBundle ImportBundle { get; set; } = new(new VehimapDataSet(), []);
        public BackupRestoreResult RestoreResult { get; set; } = new(null, 0);
        public Action<VehimapBackupBundle>? RestoreCallback { get; set; }
        public Exception? ExportException { get; set; }
        public Exception? ImportException { get; set; }
        public Exception? RestoreException { get; set; }

        public BackupExportResult ExportResult { get; set; } = new(string.Empty, 0, 0);

        public Task<BackupExportResult> ExportAsync(string backupPath, VehimapDataRoot dataRoot, VehimapDataSet dataSet, CancellationToken cancellationToken = default)
        {
            ExportedPath = backupPath;
            if (ExportException is not null)
            {
                return Task.FromException<BackupExportResult>(ExportException);
            }

            return Task.FromResult(ExportResult with { BackupPath = backupPath });
        }

        public Task<VehimapBackupBundle> ImportAsync(string backupPath, CancellationToken cancellationToken = default)
        {
            ImportedPath = backupPath;
            if (ImportException is not null)
            {
                return Task.FromException<VehimapBackupBundle>(ImportException);
            }

            return Task.FromResult(ImportBundle);
        }

        public Task<BackupRestoreResult> RestoreAsync(VehimapDataRoot dataRoot, VehimapBackupBundle backupBundle, CancellationToken cancellationToken = default)
        {
            RestoredFromPath = ImportedPath;
            if (RestoreException is not null)
            {
                return Task.FromException<BackupRestoreResult>(RestoreException);
            }

            RestoreCallback?.Invoke(backupBundle);
            return Task.FromResult(RestoreResult);
        }
    }
}
