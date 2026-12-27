// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using Avalonia.Controls;
using Avalonia.Headless;
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Platform;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class DesktopAppShellControllerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reload_safety_keeps_the_same_root_and_reopens_only_after_manual_retry(bool removeFolder)
    {
        var folder = Directory.CreateTempSubdirectory("vehimap-reload-");
        try
        {
            var root = new VehimapDataRoot(folder.FullName, Path.Combine(folder.FullName, "data"), true);
            var other = root with { DataPath = Path.Combine(folder.FullName, "other") };
            var store = new SqliteVehimapDataStore();
            var data = CreateDataSet();
            data.Vehicles.Add(data.Vehicles.Single() with { Id = "veh_2", Name = "Zora" });
            await store.SaveAsync(root, data);
            var locator = new StubDataRootLocator(root);
            var vm = CreateViewModel(root, store, backupService: new SqliteBackupService(), locator: locator);
            vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_2");
            vm.SelectedVehicleTabIndex = DesktopTabIndexes.History;
            vm.GlobalSearchWorkspace.GlobalSearchText = "Zora";
            Assert.NotEmpty(vm.GlobalSearchWorkspace.GlobalSearchResults);
            var path = removeFolder ? root.DataPath : SqliteVehimapDataStore.GetDatabasePath(root);
            var parked = Path.Combine(folder.FullName, "parked");
            if (removeFolder) Directory.Move(path, parked);
            else File.Move(path, parked);
            locator.Root = other;
            vm.ReloadForBackgroundMonitoring();
            Assert.False(Path.Exists(path));
            Assert.False(Directory.Exists(other.DataPath));
            Assert.True(vm.IsRestoreSuspended);
            Assert.True(vm.HasLoadError);
            Assert.Contains(DesktopLocalization.GetString("Recovery.DatabaseMissing"), vm.LoadError);
            Assert.Contains(SqliteVehimapDataStore.GetDatabasePath(root), vm.LoadError);
            Assert.False(vm.CanUseDataActions);
            Assert.False(vm.CanRecoverDatabase);
            Assert.True(vm.CanReloadData);
            Assert.True(vm.BuildTrayActionsDialogModel().CanReloadData);
            Assert.Empty(vm.Vehicles);
            Assert.Empty(vm.GlobalSearchWorkspace.GlobalSearchResults);
            Assert.Empty(vm.CostWorkspace.VisibleCostVehicles);
            Assert.Empty(vm.AuditWorkspace.VisibleAuditItems);
            Assert.Empty(vm.SmartAdvisorWorkspace.VisibleSmartAdvisorItems);
            vm.ReloadCommand.Execute(null);
            Assert.False(Path.Exists(path));
            if (removeFolder) Directory.Move(parked, path);
            else File.Move(parked, path);
            vm.ReloadForBackgroundMonitoring();
            Assert.True(vm.HasLoadError);
            vm.ReloadCommand.Execute(null);
            Assert.False(vm.HasLoadError);
            Assert.True(vm.CanUseDataActions);
            Assert.Equal("veh_2", vm.SelectedVehicle?.Id);
            Assert.Equal(DesktopTabIndexes.History, vm.SelectedVehicleTabIndex);
            Assert.False(Directory.Exists(other.DataPath));
            Assert.Equal(2, (await store.LoadExistingAsync(root)).Vehicles.Count);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("rollback")]
    [InlineData("cleanup")]
    [InlineData("reload")]
    public async Task Emergency_restore_reports_the_actual_phase_and_does_not_repeat_replacement(string phase)
    {
        var folder = Directory.CreateTempSubdirectory("vehimap-recovery-pending-");
        try
        {
            var root = new VehimapDataRoot(folder.FullName, Path.Combine(folder.FullName, "data"), true);
            Directory.CreateDirectory(root.DataPath);
            await File.WriteAllTextAsync(SqliteVehimapDataStore.GetDatabasePath(root), "damaged");
            var service = new StubBackupService
            {
                RestoreError = phase == "rollback" ? new RestoreRollbackPendingException(new IOException("private details")) : null,
                Result = new BackupRestoreResult("safety-copy", 0, phase == "cleanup", phase == "reload")
            };
            var vm = CreateViewModel(root, new SqliteVehimapDataStore(),
                fileDialogService: new StubFileDialogService("backup.vehimapbak"), backupService: service);
            var dialogs = new StubAppShellDialogService();
            var controller = new DesktopAppShellController(dialogs, new StubUpdateInstallLauncher());
            Assert.True(vm.CanRecoverDatabase);
            await controller.RecoverDatabaseAsync(null!, vm);
            Assert.True(vm.IsRestoreSuspended);
            Assert.False(vm.CanRecoverDatabase);
            Assert.False(vm.CanUseDataActions);
            Assert.True(vm.CanReloadData);
            Assert.Equal(vm.ShellStatus, dialogs.RestoreNotice);
            Assert.DoesNotContain("private details", vm.ShellStatus);
            Assert.Contains(vm.ShellStatus, vm.LoadError);
            if (phase == "rollback")
                Assert.Equal(DesktopLocalization.Localizer.Format("Recovery.PendingRollback",
                    DesktopLocalization.GetString("Error.Detail.FileOperationFailed")), vm.ShellStatus);
            else
            {
                Assert.Contains("safety-copy", vm.ShellStatus);
                Assert.Contains(phase == "cleanup" ? DesktopLocalization.GetString("Recovery.PendingCleanup")
                    : DesktopLocalization.Localizer.Format("Recovery.ReloadRequired", "safety-copy"), vm.ShellStatus);
            }
            vm.ReloadForBackgroundMonitoring();
            await controller.RecoverDatabaseAsync(null!, vm);
            Assert.Equal(1, service.RecoveryCalls);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Emergency_restore_rechecks_originals_before_reading_the_selected_archive(bool changed)
    {
        var folder = Directory.CreateTempSubdirectory("vehimap-recovery-recheck-");
        try
        {
            var root = new VehimapDataRoot(folder.FullName, Path.Combine(folder.FullName, "data"), true);
            Directory.CreateDirectory(root.DataPath);
            var database = Path.Combine(root.DataPath, "vehimap.db");
            await File.WriteAllTextAsync(database, "broken");
            // A missing archive is retryable; a changed recovery target must take precedence over it.
            var vm = CreateViewModel(root, new SqliteVehimapDataStore(),
                fileDialogService: new StubFileDialogService(Path.Combine(folder.FullName, "missing.vehimapbak")),
                backupService: new SqliteBackupService());
            Assert.True(vm.CanRecoverDatabase);
            if (changed) await File.WriteAllTextAsync(database, "different");
            var dialogs = new StubAppShellDialogService { ConfirmBackupResult = true };
            var controller = new DesktopAppShellController(dialogs, new StubUpdateInstallLauncher());
            await controller.RecoverDatabaseAsync(null!, vm);

            Assert.Equal(vm.ShellStatus, dialogs.RestoreNotice);
            Assert.Equal(!changed, vm.CanRecoverDatabase);
            Assert.False(vm.CanUseDataActions);
            Assert.Contains(root.DataPath, vm.LoadError);
            var hint = DesktopLocalization.Localizer.GetString("Recovery.StartupHint");
            if (changed)
            {
                Assert.DoesNotContain(hint, vm.LoadError);
                Assert.Equal(DesktopLocalization.Localizer.GetString("Recovery.RecheckRequired"), vm.ShellStatus);
            }
            else
            {
                Assert.Contains(hint, vm.LoadError);
                var localizer = DesktopLocalization.Localizer;
                Assert.Equal(localizer.Format("Recovery.RetryableFailure",
                    localizer.GetString("Error.Detail.FileOrFolderUnavailable")), vm.ShellStatus);
            }
            Assert.Equal(changed ? "different" : "broken", await File.ReadAllTextAsync(database));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Emergency_restore_requires_confirmation_for_the_failed_root_and_reloads_the_shell()
    {
        var folder = Directory.CreateTempSubdirectory("vehimap-recovery-shell-");
        try
        {
            var root = new VehimapDataRoot(folder.FullName, Path.Combine(folder.FullName, "data"), true);
            Directory.CreateDirectory(root.DataPath);
            var database = Path.Combine(root.DataPath, "vehimap.db");
            await File.WriteAllTextAsync(database, "broken");
            var backup = Path.Combine(folder.FullName, "snapshot.vehimapbak");
            var service = new SqliteBackupService();
            await service.ExportAsync(backup, root, CreateDataSet());
            var vm = CreateViewModel(root, new SqliteVehimapDataStore(),
                fileDialogService: new StubFileDialogService(backup), backupService: service);
            Assert.False(vm.CanUseDataActions);
            Assert.False(vm.CanCreateVehicle);
            Assert.True(vm.CanRecoverDatabase);
            Assert.Contains(database, vm.LoadError);

            var dialogs = new StubAppShellDialogService { ConfirmBackupResult = false };
            var controller = new DesktopAppShellController(dialogs, new StubUpdateInstallLauncher());
            await controller.RecoverDatabaseAsync(null!, vm);
            Assert.Equal(root.DataPath, dialogs.ConfirmedDestinationFolder);
            Assert.True(dialogs.Emergency);
            Assert.Equal("broken", await File.ReadAllTextAsync(database));
            var originals = Path.Combine(root.DataPath, "import-backups");
            Assert.False(Directory.Exists(originals));

            dialogs.ConfirmBackupResult = true;
            await controller.RecoverDatabaseAsync(null!, vm);
            Assert.Empty(vm.LoadError);
            Assert.True(vm.CanUseDataActions);
            Assert.True(vm.CanCreateVehicle);
            Assert.False(vm.CanRecoverDatabase);
            Assert.Equal("Milena", vm.SelectedVehicle?.Name);
            var preserved = Assert.Single(Directory.GetDirectories(originals));
            Assert.Contains(preserved, vm.ShellStatus);
            Assert.Equal("broken", await File.ReadAllTextAsync(Path.Combine(preserved, "vehimap.db")));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData("cs-CZ", "Na disku", "chybí spravovaná příloha")]
    [InlineData("en-US", "disk space", "managed attachment is missing")]
    public void Recovery_errors_explain_missing_space_and_attachments(string culture, string space, string attachment)
    {
        var localizer = new ResourceAppLocalizer(System.Globalization.CultureInfo.GetCultureInfo(culture));
        var diskFull = new IOException("internal details", unchecked((int)0x80070070));
        Assert.Contains(space, UserFacingExceptionMessageService.Describe(diskFull, localizer));
        Assert.Contains(space, UserFacingExceptionMessageService.Describe(
            new RestoreRollbackPendingException(new DataStoreFullException(new InvalidOperationException())), localizer));
        Assert.Contains(attachment, UserFacingExceptionMessageService.Describe(new MissingRecoveryAttachmentException(), localizer));
    }

    [Fact]
    public async Task Open_settings_async_saves_snapshot_when_dialog_returns_value()
    {
        var dialogService = new StubAppShellDialogService
        {
            SettingsResult = new SettingsDialogResult(
                new DesktopSupportedSettingsSnapshot(45, 20, 10, 900, false, false, true, true, 2, 14),
                false)
        };
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var dataRoot = new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true);
        var dataStore = new StubLegacyDataStore(CreateDataSet());
        var viewModel = CreateViewModel(dataRoot, dataStore);

        await controller.OpenSettingsAsync(null!, viewModel);

        Assert.Equal("45", dataStore.CurrentDataSet.Settings.GetValue("notifications", "technical_reminder_days"));
        Assert.Equal("20", dataStore.CurrentDataSet.Settings.GetValue("notifications", "green_card_reminder_days"));
        Assert.Equal("1", dataStore.CurrentDataSet.Settings.GetValue("backups", "automatic_backups_enabled"));
        Assert.True(dialogService.ShowSettingsCalled);
    }

    [Fact]
    public async Task Open_settings_async_creates_automatic_backup_when_dialog_requests_it()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), "vehimap-settings-backup-test", Guid.NewGuid().ToString("N"));
        var dataRoot = new VehimapDataRoot(rootPath, Path.Combine(rootPath, "data"), true);
        var backupService = new StubBackupService();
        var dialogService = new StubAppShellDialogService
        {
            SettingsResult = new SettingsDialogResult(
                new DesktopSupportedSettingsSnapshot(45, 20, 10, 900, false, false, true, true, 2, 14),
                true)
        };
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var dataStore = new StubLegacyDataStore(CreateDataSet());
        var viewModel = CreateViewModel(dataRoot, dataStore, backupService: backupService);

        try
        {
            await controller.OpenSettingsAsync(null!, viewModel);

            Assert.True(dialogService.ShowSettingsCalled);
            Assert.NotNull(backupService.ExportedPath);
            Assert.StartsWith(Path.Combine(dataRoot.DataPath, "auto-backups"), backupService.ExportedPath, StringComparison.Ordinal);
            Assert.EndsWith(".vehimapbak", backupService.ExportedPath, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("1", dataStore.CurrentDataSet.Settings.GetValue("backups", "automatic_backups_enabled"));
            Assert.Equal("2", dataStore.CurrentDataSet.Settings.GetValue("backups", "automatic_backup_interval_days"));
            Assert.Equal("14", dataStore.CurrentDataSet.Settings.GetValue("backups", "automatic_backup_keep_count"));
            Assert.Equal(backupService.ExportedPath, dataStore.CurrentDataSet.Settings.GetValue("backups", "last_automatic_backup_path"));
            Assert.Contains("Automatick", viewModel.ShellStatus, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(rootPath))
            {
                Directory.Delete(rootPath, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Open_settings_async_reports_save_failure_without_throwing()
    {
        var dialogService = new StubAppShellDialogService
        {
            SettingsResult = new SettingsDialogResult(
                new DesktopSupportedSettingsSnapshot(45, 20, 10, 900, false, false, true, true, 2, 14),
                false)
        };
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var dataStore = new StubLegacyDataStore(CreateDataSet())
        {
            SaveException = new IOException("settings.ini nelze zapsat.")
        };
        var viewModel = CreateViewModel(new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true), dataStore);

        await controller.OpenSettingsAsync(null!, viewModel);

        Assert.Contains("Nastavení se nepodařilo dokončit", viewModel.ShellStatus);
        Assert.Contains("Souborovou operaci se nepodařilo dokončit", viewModel.ShellStatus);
        Assert.DoesNotContain("settings.ini", viewModel.ShellStatus, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Open_about_async_opens_release_notes_when_dialog_requests_it()
    {
        var dialogService = new StubAppShellDialogService
        {
            AboutResult = AboutDialogAction.OpenReleaseNotes
        };
        var fileLauncher = new StubFileLauncher();
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            fileLauncher: fileLauncher);

        await controller.OpenAboutAsync(null!, viewModel);

        Assert.Equal("https://example.com/release", fileLauncher.LastOpenedPath);
    }

    [Fact]
    public async Task Open_about_async_reports_release_notes_failure_without_throwing()
    {
        var dialogService = new StubAppShellDialogService
        {
            AboutResult = AboutDialogAction.OpenReleaseNotes
        };
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            fileLauncher: new FailingFileLauncher(new InvalidOperationException("Prohlížeč není dostupný.")));

        await controller.OpenAboutAsync(null!, viewModel);

        Assert.Contains("Externí odkaz se nepodařilo otevřít", viewModel.ShellStatus);
        Assert.Contains("Požadovanou operaci se nepodařilo dokončit", viewModel.ShellStatus);
        Assert.DoesNotContain("Prohlížeč není dostupný", viewModel.ShellStatus);
    }

    [Fact]
    public async Task Open_about_async_opens_author_support_when_dialog_requests_it()
    {
        var dialogService = new StubAppShellDialogService
        {
            AboutResult = AboutDialogAction.ThankAuthor
        };
        var fileLauncher = new StubFileLauncher();
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            fileLauncher: fileLauncher);

        await controller.OpenAboutAsync(null!, viewModel);

        Assert.Equal(AboutDialogViewModel.AuthorSupportUrl, fileLauncher.LastOpenedPath);
    }

    [Fact]
    public async Task Open_author_support_async_opens_thank_author_page()
    {
        var fileLauncher = new StubFileLauncher();
        var controller = new DesktopAppShellController(new StubAppShellDialogService(), new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            fileLauncher: fileLauncher);

        await controller.OpenAuthorSupportAsync(viewModel);

        Assert.Equal(AboutDialogViewModel.AuthorSupportUrl, fileLauncher.LastOpenedPath);
    }

    [Fact]
    public async Task Open_feedback_issue_async_opens_prefilled_github_issue()
    {
        var fileLauncher = new StubFileLauncher();
        var controller = new DesktopAppShellController(new StubAppShellDialogService(), new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            fileLauncher: fileLauncher);

        await controller.OpenFeedbackIssueAsync(viewModel);

        Assert.NotNull(fileLauncher.LastOpenedPath);
        Assert.StartsWith(FeedbackIssueUrlBuilder.IssueBaseUrl, fileLauncher.LastOpenedPath, StringComparison.Ordinal);
        Assert.Contains("title=", fileLauncher.LastOpenedPath, StringComparison.Ordinal);
        Assert.Contains("body=", fileLauncher.LastOpenedPath, StringComparison.Ordinal);
        Assert.Contains("Externí odkaz byl otevřen", viewModel.ShellStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_printable_report_async_creates_html_and_opens_it()
    {
        var controller = new DesktopAppShellController(new StubAppShellDialogService(), new StubUpdateInstallLauncher());
        var fileLauncher = new StubFileLauncher();
        var reportPath = Path.Combine(Path.GetTempPath(), $"vehimap-report-{Guid.NewGuid():N}.html");
        var textFileSaveService = new CapturingTextFileSaveService(reportPath);
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            fileLauncher: fileLauncher,
            textFileSaveService: textFileSaveService);

        await controller.OpenPrintableReportAsync(viewModel);

        Assert.Equal(reportPath, fileLauncher.LastOpenedPath);
        Assert.Equal("Uložit tiskový přehled vozidel", textFileSaveService.LastTitle);
        Assert.Equal("HTML soubor", textFileSaveService.LastFileTypeName);
        Assert.Equal("html", textFileSaveService.LastDefaultExtension);
        Assert.Contains("*.html", textFileSaveService.LastPatterns);
        Assert.Contains("vehimap-tiskovy-prehled-", textFileSaveService.LastSuggestedFileName);
        Assert.EndsWith(".html", textFileSaveService.LastSuggestedFileName, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Vehimap - Tiskový přehled vozidel", WebUtility.HtmlDecode(textFileSaveService.LastContent));
        Assert.Contains(reportPath, viewModel.ShellStatus);
    }

    [Fact]
    public async Task Printable_report_rejects_an_unexpected_launcher_target_even_if_the_picker_returns_it()
    {
        var launcher = new StubFileLauncher();
        var model = CreateViewModel(new VehimapDataRoot(Path.GetTempPath(), Path.GetTempPath(), true),
            new StubLegacyDataStore(CreateDataSet()), fileLauncher: launcher,
            textFileSaveService: new CapturingTextFileSaveService(Path.Combine(Path.GetTempPath(), "overview.html.cmd")));
        await model.OpenPrintableVehicleReportAsync();
        Assert.Null(launcher.LastOpenedPath);
        Assert.Contains(".html, .htm", model.ShellStatus);
    }

    [Fact]
    public async Task Printable_report_distinguishes_saved_file_from_failed_browser_launch()
    {
        var report = Path.Combine(Path.GetTempPath(), "overview.html");
        var model = CreateViewModel(new VehimapDataRoot(Path.GetTempPath(), Path.GetTempPath(), true),
            new StubLegacyDataStore(CreateDataSet()), fileLauncher: new FailingFileLauncher(new IOException("internal error")),
            textFileSaveService: new CapturingTextFileSaveService(report));
        await model.OpenPrintableVehicleReportAsync();
        Assert.Contains("byl uložen", model.ShellStatus);
        Assert.Contains(report, model.ShellStatus);
        Assert.DoesNotContain("internal error", model.ShellStatus);
    }

    [Fact]
    public async Task Service_book_shares_attachment_availability_without_disclosing_directories()
    {
        var folder = Directory.CreateTempSubdirectory("vehimap-private-");
        try
        {
            var data = CreateDataSet();
            var path = Path.Combine(folder.FullName, "invoice.pdf");
            await File.WriteAllTextAsync(path, "test");
            data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Faktura", "", "", "03/2026", "45",
                VehicleRecordAttachmentMode.External, path, "Owner note"));
            data.Records.Add(data.Records[0] with { Id = "missing", AttachmentMode = VehicleRecordAttachmentMode.Managed,
                FilePath = "attachments/private-vehicle/missing.pdf" });
            var save = new CapturingTextFileSaveService(Path.Combine(folder.FullName, "book.htm"));
            var shell = CreateViewModel(new VehimapDataRoot(folder.FullName, folder.FullName, true),
                new StubLegacyDataStore(data), fileLauncher: new StubFileLauncher(), textFileSaveService: save);
            var book = Assert.IsType<ServiceBookWindowViewModel>(shell.BuildSelectedVehicleServiceBookModel());
            await book.ExportHtmlCommand.ExecuteAsync(null);
            var html = WebUtility.HtmlDecode(save.LastContent);
            Assert.Contains("Owner note", html);
            Assert.Contains("Příloha je dostupná: invoice.pdf", html);
            Assert.Contains("Příloha není dostupná: missing.pdf", html);
            Assert.DoesNotContain(folder.Name, html);
            Assert.DoesNotContain("private-vehicle", html);
            Assert.Equal(path, data.Records[0].FilePath);
            Assert.Equal(shell.ShellStatus, book.StatusText);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task Open_printable_report_async_reports_cancelled_save()
    {
        var controller = new DesktopAppShellController(new StubAppShellDialogService(), new StubUpdateInstallLauncher());
        var fileLauncher = new StubFileLauncher();
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            fileLauncher: fileLauncher);

        await controller.OpenPrintableReportAsync(viewModel);

        Assert.Null(fileLauncher.LastOpenedPath);
        Assert.Equal("Uložení tiskového přehledu bylo zrušeno.", viewModel.ShellStatus);
    }

    [Fact]
    public async Task Export_backup_async_reports_cancelled_file_picker()
    {
        var controller = new DesktopAppShellController(new StubAppShellDialogService(), new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()));

        await controller.ExportBackupAsync(null!, viewModel);

        Assert.Equal("Export zálohy byl zrušen.", viewModel.ShellStatus);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Ordinary_restore_reviews_missing_files_before_replacement_and_keeps_confirmed_content(bool accept, bool conflict)
    {
        var folder = Directory.CreateTempSubdirectory("vehimap-restore-confirm-");
        try
        {
            var root = new VehimapDataRoot(folder.FullName, Path.Combine(folder.FullName, "data"), true);
            var store = new SqliteVehimapDataStore();
            var service = new SqliteBackupService();
            var backup = Path.Combine(folder.FullName, "selected.vehimapbak");
            var incoming = CreateDataSet();
            incoming.Vehicles[0] = incoming.Vehicles[0] with { Name = "Imported" };
            var record = new VehicleRecord("doc1", "veh_1", "Doklad", "Test", "", "", "", "",
                VehicleRecordAttachmentMode.Managed, "attachments/veh_1/report.pdf", "");
            incoming.Records.Add(record);
            incoming.Records.Add(record with { Id = "doc2", FilePath = @"data\attachments\veh_1\report.pdf" });
            incoming.Records.Add(record with { Id = "doc3", AttachmentMode = VehicleRecordAttachmentMode.External, FilePath = "outside.pdf" });
            await service.ExportAsync(backup, root, incoming);
            await store.SaveAsync(root, CreateDataSet());
            var original = Path.Combine(root.DataPath, "attachments", "veh_1", "report.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(original)!);
            File.WriteAllText(original, "original");

            var vm = CreateViewModel(root, store, fileDialogService: new StubFileDialogService(backup), backupService: service);
            var dialogs = new StubAppShellDialogService
            {
                ReviewIncomplete = async () =>
                {
                    Assert.False(vm.CanUseDataActions);
                    File.Delete(backup); // The decision applies to the already-read bundle.
                    if (conflict)
                    {
                        var edited = await store.LoadAsync(root);
                        edited.Vehicles[0] = edited.Vehicles[0] with { Name = "Concurrent" };
                        await store.SaveAsync(root, edited);
                    }
                    return accept;
                }
            };
            await new DesktopAppShellController(dialogs, new StubUpdateInstallLauncher()).ImportBackupAsync(null!, vm);
            Assert.Equal(1, dialogs.MissingFiles);
            Assert.False(File.Exists(backup));
            Assert.True(vm.CanUseDataActions);
            var actual = await store.LoadAsync(root);
            var copies = Path.Combine(root.DataPath, "import-backups");
            var localizer = DesktopLocalization.Localizer;
            if (accept && !conflict)
            {
                Assert.Equal("Imported", vm.SelectedVehicle?.Name);
                Assert.Equal("Imported", Assert.Single(actual.Vehicles).Name);
                Assert.False(File.Exists(original));
                var preserved = Assert.Single(Directory.GetDirectories(copies));
                Assert.Equal("original", File.ReadAllText(Path.Combine(preserved, record.FilePath)));
                Assert.Contains(preserved, vm.ShellStatus);
                Assert.Contains(localizer.Format("AppShell.ImportBackup.MissingCount", 1), vm.ShellStatus);
                Assert.Contains(localizer.GetString("DataStoreHealth.Report.SummaryWarning"), vm.ShellStatus);
                await vm.SaveSupportedSettingsAsync(vm.GetSupportedSettingsSnapshot());
                Assert.Equal("Imported", Assert.Single((await store.LoadAsync(root)).Vehicles).Name);
            }
            else
            {
                Assert.Equal("Milena", vm.SelectedVehicle?.Name);
                Assert.Equal(conflict ? "Concurrent" : "Milena", Assert.Single(actual.Vehicles).Name);
                Assert.Contains(localizer.GetString(conflict ? "Error.Detail.DataStoreConflict" : "AppShell.ImportBackup.IncompleteCancelled"), vm.ShellStatus);
                Assert.Equal("original", File.ReadAllText(original));
                Assert.False(Directory.Exists(copies));
            }
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("cs-CZ", "en-US", "Restart Vehimap")]
    [InlineData("en-US", "cs-CZ", "restartujte Vehimap")]
    public async Task Ordinary_restore_uses_the_restored_language_for_the_health_warning_and_restart_hint(
        string initial, string restored, string hint)
    {
        var folder = Directory.CreateTempSubdirectory("vehimap-restore-locale-");
        var previous = DesktopLocalization.CurrentCulture.Name;
        try
        {
            var root = new VehimapDataRoot(folder.FullName, Path.Combine(folder.FullName, "data"), true);
            var store = new SqliteVehimapDataStore();
            var service = new SqliteBackupService();
            var backup = Path.Combine(folder.FullName, "selected.vehimapbak");
            var data = CreateDataSet();
            data.Settings.SetValue("app", "language", initial);
            await store.SaveAsync(root, data);
            var incoming = CreateDataSet();
            incoming.Settings.SetValue("app", "language", restored);
            incoming.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Test", "", "", "", "",
                VehicleRecordAttachmentMode.Managed, "attachments/missing.pdf", ""));
            await service.ExportAsync(backup, root, incoming);
            var vm = CreateViewModel(root, store, backupService: service);
            Assert.Equal(initial, DesktopLocalization.CurrentCulture.Name);
            await vm.ImportBackupAsync(backup, confirmIncomplete: _ => Task.FromResult(true));
            Assert.Equal(restored, DesktopLocalization.CurrentCulture.Name);
            Assert.Contains(hint, vm.ShellStatus);
            Assert.Contains(DesktopLocalization.GetString("DataStoreHealth.Report.SummaryWarning"), vm.ShellStatus);
            Assert.DoesNotContain(DesktopLocalization.GetString("Settings.RestartRequiredStatus"), vm.ShellStatus);
        }
        finally
        {
            DesktopLocalization.Configure(new AppCulturePreferences(previous, "none", "comma"));
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task Cancelled_vehicle_package_picker_does_not_escape_the_controller()
    {
        var root = new VehimapDataRoot("test", "data", true);
        var vm = CreateViewModel(root, new StubLegacyDataStore(CreateDataSet()));
        var controller = new DesktopAppShellController(new StubAppShellDialogService(), new StubUpdateInstallLauncher());
        await controller.ImportVehiclePackageAsync(null!, vm, new CancellationToken(true));
        Assert.Equal(DesktopLocalization.GetString("AppShell.Controller.ImportVehiclePackageCancelled"), vm.ShellStatus);
        Assert.True(vm.CanImportVehiclePackage);
    }

    [Theory]
    [InlineData("before")]
    [InlineData("rollback")]
    [InlineData("cleanup")]
    [InlineData("reload")]
    public async Task Ordinary_restore_distinguishes_retryable_failure_pending_rollback_and_completed_restore(string phase)
    {
        var root = new VehimapDataRoot("app", "data", true);
        var full = new IOException("private details", unchecked((int)0x80070070));
        var service = new StubBackupService
        {
            RestoreError = phase switch
            {
                "before" => full,
                "rollback" => new RestoreRollbackPendingException(full),
                _ => null
            },
            Result = new BackupRestoreResult("safety-copy", 0, phase == "cleanup", phase == "reload")
        };
        var vm = CreateViewModel(root, new StubLegacyDataStore(CreateDataSet()),
            fileDialogService: new StubFileDialogService("backup.vehimapbak"), backupService: service);
        var dialogs = new StubAppShellDialogService();
        var controller = new DesktopAppShellController(dialogs, new StubUpdateInstallLauncher());
        Assert.NotNull(vm.SelectedVehicle);
        await controller.ImportBackupAsync(null!, vm);
        Assert.Equal(vm.ShellStatus, dialogs.RestoreNotice);
        Assert.DoesNotContain("private details", vm.ShellStatus);
        Assert.Equal(phase == "before", vm.CanUseDataActions);
        Assert.Equal(phase == "before", vm.CanUseWorkspaceNavigation);
        Assert.Equal(phase != "before", vm.IsRestoreSuspended);
        if (phase is "before" or "rollback")
            Assert.Contains(DesktopLocalization.GetString("Error.Detail.DiskFull"), vm.ShellStatus);
        else
        {
            Assert.Contains("safety-copy", vm.ShellStatus);
            Assert.Contains(phase == "cleanup" ? DesktopLocalization.GetString("Recovery.PendingCleanup")
                : DesktopLocalization.Localizer.Format("Recovery.ReloadRequired", "safety-copy"), vm.ShellStatus);
        }
        if (phase == "before") return;
        Assert.Null(vm.SelectedVehicle);
        Assert.Empty(vm.Vehicles);
        Assert.False(vm.CanCreateVehicle);
        Assert.False(vm.CanEditSelectedVehicle);
        Assert.False(vm.CanRecoverDatabase);
        Assert.Contains(vm.ShellStatus, vm.LoadError);
        vm.ReloadCommand.Execute(null);
        Assert.False(vm.IsRestoreSuspended);
        Assert.True(vm.CanUseWorkspaceNavigation);
        Assert.NotEqual(dialogs.RestoreNotice, vm.ShellStatus);
        Assert.True(vm.CanUseDataActions);
        Assert.Empty(vm.LoadError);
        Assert.NotNull(vm.SelectedVehicle);
    }

    [Fact]
    public async Task Ordinary_restore_confirms_the_active_destination_before_reading_the_backup()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var root = new VehimapDataRoot(directory, Path.Combine(directory, "data"), true);
        var dialogs = new StubAppShellDialogService { ConfirmBackupResult = false };
        var controller = new DesktopAppShellController(dialogs, new StubUpdateInstallLauncher());
        var vm = CreateViewModel(root, new StubLegacyDataStore(CreateDataSet()),
            fileDialogService: new StubFileDialogService(Path.Combine(directory, "test.vehimapbak")));
        await controller.ImportBackupAsync(null!, vm);
        Assert.True(dialogs.ConfirmBackupImportCalled);
        Assert.Equal(root.DataPath, dialogs.ConfirmedDestinationFolder);
        Assert.False(dialogs.Emergency);
    }

    [Fact]
    public async Task Import_backup_async_reports_cancelled_file_picker()
    {
        var dialogService = new StubAppShellDialogService();
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()));

        await controller.ImportBackupAsync(null!, viewModel);

        Assert.Equal("Obnova ze zálohy byla zrušena.", viewModel.ShellStatus);
        Assert.False(dialogService.ConfirmBackupImportCalled);
    }

    [Fact]
    public async Task Check_for_updates_async_launches_installer_and_requests_close_when_install_is_ready()
    {
        var dialogService = new StubAppShellDialogService
        {
            UpdateResult = UpdateDialogAction.PrimaryAction,
            ConfirmDiscardResult = true
        };
        var launcher = new StubUpdateInstallLauncher();
        var updateService = new StubUpdateService();
        var controller = new DesktopAppShellController(dialogService, launcher);
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            updateService: updateService);

        var shouldClose = await controller.CheckForUpdatesAsync(null!, viewModel);

        Assert.True(shouldClose);
        Assert.True(dialogService.ShowUpdateInstallProgressCalled);
        Assert.NotNull(updateService.LastProgress);
        Assert.NotNull(launcher.LastPlan);
        Assert.Equal("1.0.9", launcher.LastPlan!.ExpectedVersion);
    }

    [Fact]
    public async Task Check_for_updates_async_can_cancel_download_without_launching_installer()
    {
        var dialogService = new StubAppShellDialogService
        {
            UpdateResult = UpdateDialogAction.PrimaryAction,
            ConfirmDiscardResult = true,
            ProgressResult = new UpdateInstallResult(false, "Stahování aktualizace bylo zrušeno.", null, WasCancelled: true)
        };
        var launcher = new StubUpdateInstallLauncher();
        var controller = new DesktopAppShellController(dialogService, launcher);
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            updateService: new StubUpdateService());

        var shouldClose = await controller.CheckForUpdatesAsync(null!, viewModel);

        Assert.False(shouldClose);
        Assert.True(dialogService.ShowUpdateInstallProgressCalled);
        Assert.Null(launcher.LastPlan);
        Assert.Equal(1, dialogService.UpdateDialogCount);
        Assert.Contains("zrušeno", viewModel.ShellStatus, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Installer_update_launcher_uses_interactive_inno_close_arguments()
    {
        var installerPath = Path.Combine(Path.GetTempPath(), "vehimap-update-setup.exe");
        var plan = new UpdateInstallPlan(
            installerPath,
            Path.GetTempPath(),
            AppContext.BaseDirectory,
            Path.Combine(AppContext.BaseDirectory, "Vehimap.Desktop.exe"),
            1234,
            "1.0.9",
            "installer",
            installerPath);

        var startInfo = ProcessUpdateInstallLauncher.BuildStartInfo(plan);

        Assert.Equal(installerPath, startInfo.FileName);
        Assert.True(startInfo.UseShellExecute);
        Assert.Equal(["/CLOSEAPPLICATIONS", "/NORESTARTAPPLICATIONS"], startInfo.ArgumentList);
    }

    [Fact]
    public async Task Check_for_updates_async_shows_failure_result_when_check_throws()
    {
        var dialogService = new StubAppShellDialogService();
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            updateService: new FailingUpdateService(checkException: new InvalidOperationException("Manifest nejde načíst.")));

        var shouldClose = await controller.CheckForUpdatesAsync(null!, viewModel);

        Assert.False(shouldClose);
        Assert.NotNull(dialogService.LastUpdateModel);
        Assert.Equal("Kontrola aktualizací se nepodařila", dialogService.LastUpdateModel!.Heading);
        Assert.Contains("Požadovanou operaci se nepodařilo dokončit", dialogService.LastUpdateModel.Summary);
        Assert.DoesNotContain("Manifest nejde načíst", dialogService.LastUpdateModel.Summary);
        Assert.Equal(dialogService.LastUpdateModel.Summary, viewModel.ShellStatus);
    }

    [Fact]
    public async Task Check_for_updates_async_reports_launcher_failure_without_throwing()
    {
        var dialogService = new StubAppShellDialogService
        {
            UpdateResult = UpdateDialogAction.PrimaryAction,
            ConfirmDiscardResult = true
        };
        var launcher = new FailingUpdateInstallLauncher(new InvalidOperationException("Updater nelze spustit."));
        var controller = new DesktopAppShellController(dialogService, launcher);
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            updateService: new StubUpdateService());

        var shouldClose = await controller.CheckForUpdatesAsync(null!, viewModel);

        Assert.False(shouldClose);
        Assert.Contains("Kontrolu aktualizací se nepodařilo dokončit", viewModel.ShellStatus);
        Assert.Contains("Požadovanou operaci se nepodařilo dokončit", viewModel.ShellStatus);
        Assert.DoesNotContain("Updater nelze spustit", viewModel.ShellStatus);
    }

    [Fact]
    public async Task Import_backup_and_package_preserve_the_editor_without_offering_to_discard_its_changes()
    {
        var dialogService = new StubAppShellDialogService
        {
            ConfirmDiscardResult = false
        };
        var controller = new DesktopAppShellController(dialogService, new StubUpdateInstallLauncher());
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()));

        viewModel.CreateReminderCommand.Execute(null);

        await controller.ImportBackupAsync(null!, viewModel);

        await controller.ImportVehiclePackageAsync(null!, viewModel);
        Assert.True(viewModel.HasPendingEdits);
        Assert.False(dialogService.ConfirmDiscardPendingChangesCalled);
        Assert.False(dialogService.ConfirmBackupImportCalled);
        Assert.Null(dialogService.RestoreNotice);
    }

    [Fact]
    public async Task Update_keeps_pending_edits_and_never_starts_download_while_editing()
    {
        var dialogService = new StubAppShellDialogService
        {
            UpdateResult = UpdateDialogAction.PrimaryAction,
            ConfirmDiscardResult = false
        };
        var launcher = new StubUpdateInstallLauncher();
        var controller = new DesktopAppShellController(dialogService, launcher);
        var viewModel = CreateViewModel(
            new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()),
            updateService: new StubUpdateService());

        viewModel.CreateReminderCommand.Execute(null);

        var shouldClose = await controller.CheckForUpdatesAsync(null!, viewModel);

        Assert.False(shouldClose);
        Assert.False(dialogService.ConfirmDiscardPendingChangesCalled);
        Assert.False(dialogService.ShowUpdateInstallProgressCalled);
        Assert.Equal(0, dialogService.UpdateDialogCount);
        Assert.True(viewModel.HasPendingEdits);
        Assert.Null(launcher.LastPlan);
    }

    [Fact]
    public async Task Cancelled_update_check_does_not_launch_or_block_a_fresh_check()
    {
        var dialogs = new StubAppShellDialogService { UpdateResult = UpdateDialogAction.PrimaryAction };
        var service = new StubUpdateService { WaitForCheck = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var launcher = new StubUpdateInstallLauncher();
        var controller = new DesktopAppShellController(dialogs, launcher);
        var shell = CreateViewModel(new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()), updateService: service);
        using var cancellation = new CancellationTokenSource();
        var first = controller.CheckForUpdatesAsync(null!, shell, cancellation.Token);
        cancellation.Cancel();
        Assert.False(await first.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Equal(DesktopLocalization.Localizer.GetString("UpdateCheck.Status.Cancelled"), shell.ShellStatus);
        Assert.Null(launcher.LastPlan);
        Assert.False(dialogs.ShowUpdateInstallProgressCalled);
        service.WaitForCheck.SetResult();
        dialogs.UpdateResult = UpdateDialogAction.Close;
        Assert.False(await controller.CheckForUpdatesAsync(null!, shell));
        Assert.Equal(2, service.CheckCount);
        Assert.Equal(1, dialogs.UpdateDialogCount);
        Assert.Equal(dialogs.LastUpdateModel!.Summary, shell.ShellStatus);
    }

    [Fact]
    public async Task Concurrent_update_checks_share_one_prompt_and_allow_a_later_retry()
    {
        var dialogs = new StubAppShellDialogService();
        var service = new StubUpdateService { WaitForCheck = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var controller = new DesktopAppShellController(dialogs, new StubUpdateInstallLauncher());
        var shell = CreateViewModel(new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()), updateService: service);
        var first = controller.CheckForUpdatesAsync(null!, shell);
        Assert.False(first.IsCompleted);
        Assert.False(await controller.CheckForUpdatesAsync(null!, shell).WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(1, service.CheckCount);
        service.WaitForCheck.SetResult();
        Assert.False(await first);
        Assert.Equal(1, dialogs.UpdateDialogCount);
        Assert.False(await controller.CheckForUpdatesAsync(null!, shell));
        Assert.Equal(2, dialogs.UpdateDialogCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Install_aborts_if_the_host_is_hidden_or_has_another_modal_dialog(bool hidden)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var shell = CreateViewModel(new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
                new StubLegacyDataStore(CreateDataSet()), updateService: new StubUpdateService());
            var owner = new Window();
            owner.Show();
            var other = new Window();
            var discarded = 0;
            var launcher = new StubUpdateInstallLauncher();
            var dialogs = new StubAppShellDialogService
            {
                UpdateResult = UpdateDialogAction.PrimaryAction,
                ProgressResult = new UpdateInstallResult(true, "Ready", new UpdateInstallPlan(
                    "test", "test", "test", "test", 0, "1.0.9") { DiscardStagedFiles = () => discarded++ }),
                OnPrepare = () =>
                {
                    if (hidden) owner.Hide();
                    else _ = other.ShowDialog(owner);
                }
            };
            try
            {
                var controller = new DesktopAppShellController(dialogs, launcher);
                Assert.False(await controller.CheckForUpdatesAsync(owner, shell));
                Assert.Equal(1, discarded);
                Assert.Null(launcher.LastPlan);
                Assert.Equal(!hidden, other.IsVisible);
                Assert.Equal(DesktopLocalization.Localizer.GetString("UpdateInstall.CancelledResult"), shell.ShellStatus);
            }
            finally
            {
                if (other.IsVisible) other.Close();
                owner.Close();
            }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task Edits_started_during_preparation_prevent_launch_and_preserve_the_editor()
    {
        var discarded = false;
        var dialogs = new StubAppShellDialogService
        {
            UpdateResult = UpdateDialogAction.PrimaryAction,
            ProgressResult = new UpdateInstallResult(true, "Ready", new UpdateInstallPlan(
                "test", "test", "test", "test", 0, "1.0.9") { DiscardStagedFiles = () => discarded = true })
        };
        var launcher = new StubUpdateInstallLauncher();
        var controller = new DesktopAppShellController(dialogs, launcher);
        var shell = CreateViewModel(new VehimapDataRoot(@"C:\vehimap-test", @"C:\vehimap-test\data", true),
            new StubLegacyDataStore(CreateDataSet()), updateService: new StubUpdateService());
        dialogs.OnPrepare = () => shell.CreateReminderCommand.Execute(null);
        Assert.False(await controller.CheckForUpdatesAsync(null!, shell));
        Assert.True(shell.HasPendingEdits);
        Assert.Null(launcher.LastPlan);
        Assert.True(discarded);
    }

    private static MainWindowViewModel CreateViewModel(
        VehimapDataRoot dataRoot,
        IVehimapDataStore dataStore,
        IFileLauncher? fileLauncher = null,
        ITextFileSaveService? textFileSaveService = null,
        IUpdateService? updateService = null,
        IFileDialogService? fileDialogService = null,
        IBackupService? backupService = null,
        IDataRootLocator? locator = null)
    {
        var bootstrapper = new LegacyVehimapBootstrapper(locator ?? new StubDataRootLocator(dataRoot), dataStore);
        return new MainWindowViewModel(
            dataStore,
            bootstrapper,
            new ManagedAttachmentPathService(),
            fileLauncher ?? new StubFileLauncher(),
            new StubFilePickerService(),
            new LegacyGlobalSearchService(new ManagedAttachmentPathService()),
            new LegacyTimelineService(),
            new LegacyCalendarExportService(),
            textFileSaveService ?? new StubTextFileSaveService(),
            backupService ?? new StubBackupService(),
            fileDialogService ?? new StubFileDialogService(),
            new DesktopSupportedSettingsService(),
            new StubBuildInfoProvider(),
            new StubAutostartService(),
            updateService,
            new DesktopProjectionService(),
            new DesktopNavigationCoordinator(),
            new DesktopPrintableVehicleReportService(),
            new StubAppShellDialogService(),
            new StubUpdateInstallLauncher());
    }

    private static VehimapDataSet CreateDataSet()
    {
        var dataSet = new VehimapDataSet
        {
            Settings = new VehimapSettings(),
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "Rodinné auto", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "05/2025", "06/2026")
            ]
        };
        dataSet.Settings.SetValue("notifications", "technical_reminder_days", "30");
        dataSet.Settings.SetValue("notifications", "green_card_reminder_days", "15");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_days", "7");
        dataSet.Settings.SetValue("notifications", "maintenance_reminder_km", "500");
        dataSet.Settings.SetValue("app", "show_dashboard_on_launch", "0");
        return dataSet;
    }

    private sealed class StubLegacyDataStore : ILegacyDataStore
    {
        public StubLegacyDataStore(VehimapDataSet dataSet)
        {
            CurrentDataSet = dataSet;
        }

        public VehimapDataSet CurrentDataSet { get; set; }

        public Exception? SaveException { get; set; }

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

    private sealed class StubDataRootLocator : IDataRootLocator
    {
        public VehimapDataRoot Root { get; set; }

        public StubDataRootLocator(VehimapDataRoot dataRoot)
        {
            Root = dataRoot;
        }

        public VehimapDataRoot Resolve(string appBasePath) => Root;
    }

    private sealed class StubFileLauncher : IFileLauncher
    {
        public string? LastOpenedPath { get; private set; }

        public Task OpenAsync(string path, CancellationToken cancellationToken = default)
        {
            LastOpenedPath = path;
            return Task.CompletedTask;
        }

        public Task OpenFolderAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FailingFileLauncher : IFileLauncher
    {
        private readonly Exception _exception;

        public FailingFileLauncher(Exception exception)
        {
            _exception = exception;
        }

        public Task OpenAsync(string path, CancellationToken cancellationToken = default)
            => Task.FromException(_exception);

        public Task OpenFolderAsync(string path, CancellationToken cancellationToken = default)
            => Task.FromException(_exception);
    }

    private sealed class StubFilePickerService : IFilePickerService
    {
        public Task<string?> PickFileAsync(string title, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }

    private sealed class StubTextFileSaveService : ITextFileSaveService
    {
        public Task<string?> SaveTextAsync(string title, string suggestedFileName, string content, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }

    private sealed class CapturingTextFileSaveService : ITextFileSaveService
    {
        private readonly string _savedPath;

        public CapturingTextFileSaveService(string savedPath)
        {
            _savedPath = savedPath;
        }

        public string LastTitle { get; private set; } = string.Empty;

        public string LastSuggestedFileName { get; private set; } = string.Empty;

        public string LastContent { get; private set; } = string.Empty;

        public string LastFileTypeName { get; private set; } = string.Empty;

        public string LastDefaultExtension { get; private set; } = string.Empty;

        public IReadOnlyList<string> LastPatterns { get; private set; } = [];

        public Task<string?> SaveTextAsync(string title, string suggestedFileName, string content, CancellationToken cancellationToken = default)
        {
            LastTitle = title;
            LastSuggestedFileName = suggestedFileName;
            LastContent = content;
            return Task.FromResult<string?>(_savedPath);
        }

        public Task<string?> SaveTextAsync(
            string title,
            string suggestedFileName,
            string content,
            string fileTypeName,
            string defaultExtension,
            IReadOnlyList<string> patterns,
            CancellationToken cancellationToken = default)
        {
            LastTitle = title;
            LastSuggestedFileName = suggestedFileName;
            LastContent = content;
            LastFileTypeName = fileTypeName;
            LastDefaultExtension = defaultExtension;
            LastPatterns = patterns;
            return Task.FromResult<string?>(_savedPath);
        }
    }

    private sealed class StubFileDialogService(string? openedPath = null) : IFileDialogService
    {
        public Task<string?> PickOpenFileAsync(string title, string fileTypeName, string defaultExtension, CancellationToken cancellationToken = default)
            => cancellationToken.IsCancellationRequested ? Task.FromCanceled<string?>(cancellationToken) : Task.FromResult(openedPath);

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
            @"C:\vehimap\Vehimap.Desktop.exe",
            "Windows",
            ".NET 10",
            "https://example.com/latest.ini",
            "https://example.com/release",
            @"C:\vehimap\Vehimap.Updater.exe",
            true);
    }

    private sealed class StubBackupService : IBackupService, IDamagedDatabaseRecovery
    {
        public int RecoveryCalls { get; private set; }
        public Task<DatabaseRecoveryTarget?> InspectAsync(VehimapDataRoot root, CancellationToken cancellationToken = default)
            => Task.FromResult<DatabaseRecoveryTarget?>(new(root, "unchanged"));

        public Task<BackupRestoreResult> RecoverAsync(DatabaseRecoveryTarget target, VehimapBackupBundle backup,
            CancellationToken cancellationToken = default)
        {
            RecoveryCalls++;
            return RestoreAsync(target.Root, backup, cancellationToken);
        }

        public Exception? RestoreError { get; init; }
        public BackupRestoreResult Result { get; init; } = new(null, 0);
        public string? ExportedPath { get; private set; }

        public Task<BackupExportResult> ExportAsync(string backupPath, VehimapDataRoot dataRoot, VehimapDataSet dataSet, CancellationToken cancellationToken = default)
        {
            ExportedPath = backupPath;
            return Task.FromResult(new BackupExportResult(backupPath, 0, 0));
        }

        public Task<VehimapBackupBundle> ImportAsync(string backupPath, CancellationToken cancellationToken = default)
            => Task.FromResult(new VehimapBackupBundle(new VehimapDataSet(), []));

        public Task<BackupRestoreResult> RestoreAsync(VehimapDataRoot dataRoot, VehimapBackupBundle backupBundle, CancellationToken cancellationToken = default)
            => RestoreError is null ? Task.FromResult(Result) : Task.FromException<BackupRestoreResult>(RestoreError);
    }

    private sealed class StubUpdateService : IUpdateService
    {
        public TaskCompletionSource? WaitForCheck { get; init; }
        public int CheckCount { get; private set; }
        public async Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken cancellationToken = default)
        {
            CheckCount++;
            if (WaitForCheck is not null) await WaitForCheck.Task.WaitAsync(cancellationToken);
            return new UpdateCheckResult(
                currentVersion,
                "1.0.9",
                true,
                "2026-04-02",
                "https://example.com/release",
                "https://example.com/vehimap.zip",
                new string('a', 64),
                2048,
                true,
                "Je dostupná novější verze.");
        }

        public IProgress<UpdateInstallProgress>? LastProgress { get; private set; }

        public Task<UpdateInstallResult> PrepareInstallAsync(
            UpdateCheckResult update,
            IProgress<UpdateInstallProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            LastProgress = progress;
            progress?.Report(new UpdateInstallProgress("Stahuji testovací aktualizaci.", 2048, 2048));
            return Task.FromResult(new UpdateInstallResult(
                true,
                "Aktualizace je připravená k instalaci.",
                new UpdateInstallPlan(
                    @"C:\vehimap\Vehimap.Updater.exe",
                    @"C:\vehimap\update-src",
                    @"C:\vehimap",
                    @"C:\vehimap\Vehimap.Desktop.exe",
                    1234,
                    update.LatestVersion)));
        }
    }

    private sealed class FailingUpdateService : IUpdateService
    {
        private readonly Exception? _checkException;
        private readonly Exception? _prepareException;

        public FailingUpdateService(Exception? checkException = null, Exception? prepareException = null)
        {
            _checkException = checkException;
            _prepareException = prepareException;
        }

        public Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken cancellationToken = default)
            => _checkException is not null
                ? Task.FromException<UpdateCheckResult>(_checkException)
                : Task.FromResult(new UpdateCheckResult(
                    currentVersion,
                    "1.0.9",
                    true,
                    "2026-04-02",
                    "https://example.com/release",
                    "https://example.com/vehimap.zip",
                    new string('a', 64),
                    2048,
                    true,
                    "Je dostupná novější verze."));

        public Task<UpdateInstallResult> PrepareInstallAsync(
            UpdateCheckResult update,
            IProgress<UpdateInstallProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => _prepareException is not null
                ? Task.FromException<UpdateInstallResult>(_prepareException)
                : Task.FromResult(new UpdateInstallResult(false, "Testovací aktualizace není připravená.", null));
    }

    private sealed class StubAppShellDialogService : IAppShellDialogService
    {
        public string? RestoreNotice { get; private set; }

        public Task ShowRestoreNoticeAsync(Window owner, string message)
        {
            RestoreNotice = message;
            return Task.CompletedTask;
        }

        public SettingsDialogResult? SettingsResult { get; set; }
        public AboutDialogAction AboutResult { get; set; }
        public UpdateDialogAction UpdateResult { get; set; }
        public bool ConfirmDiscardResult { get; set; } = true;
        public bool ShowSettingsCalled { get; private set; }
        public bool ConfirmBackupImportCalled { get; private set; }
        public bool ConfirmBackupResult { get; set; } = true;
        public string? ConfirmedDestinationFolder { get; private set; }
        public bool Emergency { get; private set; }
        public bool ConfirmDiscardPendingChangesCalled { get; private set; }
        public bool ShowUpdateInstallProgressCalled { get; private set; }
        public bool ShowDataStoreHealthCalled { get; private set; }
        public UpdateDialogViewModel? LastUpdateModel { get; private set; }
        public UpdateInstallResult? ProgressResult { get; set; }

        public Task<SettingsDialogResult?> ShowSettingsAsync(Window owner, DesktopSupportedSettingsSnapshot snapshot, string automaticBackupStatus)
        {
            ShowSettingsCalled = true;
            return Task.FromResult(SettingsResult);
        }

        public Func<Task<bool>>? ReviewIncomplete { get; init; }
        public int MissingFiles { get; private set; }

        public Task<bool> ConfirmIncompleteRestoreAsync(Window owner, string backupPath, string destinationFolder, int missing)
        {
            MissingFiles = missing;
            return ReviewIncomplete?.Invoke() ?? Task.FromResult(false);
        }

        public Task<bool> ConfirmBackupImportAsync(Window owner, string backupPath, string destinationFolder, bool emergency)
        {
            ConfirmBackupImportCalled = true;
            ConfirmedDestinationFolder = destinationFolder;
            Emergency = emergency;
            return Task.FromResult(ConfirmBackupResult);
        }

        public Task<bool> ConfirmDiscardPendingChangesAsync(Window owner, string pendingEditLabel, string actionDescription)
        {
            ConfirmDiscardPendingChangesCalled = true;
            return Task.FromResult(ConfirmDiscardResult);
        }

        public Task<AboutDialogAction> ShowAboutAsync(Window owner, AboutDialogViewModel model) => Task.FromResult(AboutResult);

        public Task<DataStoreHealthDialogAction> ShowDataStoreHealthAsync(Window owner, DataStoreHealthDialogViewModel model)
        {
            ShowDataStoreHealthCalled = true;
            return Task.FromResult(DataStoreHealthDialogAction.None);
        }

        public int UpdateDialogCount { get; private set; }

        public async Task<(UpdateDialogAction Action, UpdateCheckResult? Result)> ShowUpdateCheckAsync(
            Window owner, Func<CancellationToken, Task<UpdateDialogViewModel>> check, CancellationToken cancellationToken)
        {
            var model = await check(cancellationToken);
            return (await ShowUpdateAsync(owner, model), model.Result);
        }
        public Action? OnPrepare { get; set; }

        public Task<UpdateDialogAction> ShowUpdateAsync(Window owner, UpdateDialogViewModel model)
        {
            UpdateDialogCount++;
            LastUpdateModel = model;
            return Task.FromResult(UpdateResult);
        }

        public async Task<UpdateInstallResult> ShowUpdateInstallProgressAsync(
            Window owner,
            UpdateInstallProgressDialogViewModel model,
            Func<IProgress<UpdateInstallProgress>, CancellationToken, Task<UpdateInstallResult>> prepareInstallAsync)
        {
            ShowUpdateInstallProgressCalled = true;
            OnPrepare?.Invoke();
            if (ProgressResult is not null)
            {
                return ProgressResult;
            }

            return await prepareInstallAsync(new Progress<UpdateInstallProgress>(model.ApplyProgress), CancellationToken.None);
        }

        public Task<TrayActionsDialogAction> ShowTrayActionsAsync(Window? owner, TrayActionsDialogViewModel model)
            => Task.FromResult(TrayActionsDialogAction.None);
    }

    private sealed class StubUpdateInstallLauncher : IUpdateInstallLauncher
    {
        public UpdateInstallPlan? LastPlan { get; private set; }

        public void Launch(UpdateInstallPlan plan)
        {
            LastPlan = plan;
        }
    }

    private sealed class FailingUpdateInstallLauncher : IUpdateInstallLauncher
    {
        private readonly Exception _exception;

        public FailingUpdateInstallLauncher(Exception exception)
        {
            _exception = exception;
        }

        public void Launch(UpdateInstallPlan plan)
        {
            throw _exception;
        }
    }

    private sealed class StubAutostartService : IAutostartService
    {
        public Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
