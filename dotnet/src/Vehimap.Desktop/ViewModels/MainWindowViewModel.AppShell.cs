// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.Services;

namespace Vehimap.Desktop.ViewModels;

internal sealed record RestoreOutcome(string Message, bool RequiresAttention = false);

public sealed partial class MainWindowViewModel
{
    internal async Task<string?> PickBackupExportPathAsync(CancellationToken cancellationToken = default)
    {
        var suggestedFileName = $"vehimap-{DateTime.Today:yyyy-MM-dd}.vehimapbak";
        return await _fileDialogService
            .PickSaveFileAsync(
                LO("AppShell.FileDialog.BackupExportTitle"),
                suggestedFileName,
                LO("AppShell.FileDialog.BackupFileType"),
                "vehimapbak",
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<string?> PickBackupImportPathAsync(CancellationToken cancellationToken = default)
    {
        return await _fileDialogService
            .PickOpenFileAsync(
                LO("AppShell.FileDialog.BackupImportTitle"),
                LO("AppShell.FileDialog.BackupFileType"),
                "vehimapbak",
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<string?> PickVehiclePackageExportPathAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedVehicle is null)
        {
            return null;
        }

        var suggestedFileName = $"{LO("AppShell.FileName.VehiclePackagePrefix")}-{BuildSafeFileName(SelectedVehicle.Name)}.vehimapvehicle";
        return await _fileDialogService
            .PickSaveFileAsync(
                LO("AppShell.FileDialog.VehiclePackageExportTitle"),
                suggestedFileName,
                LO("AppShell.FileDialog.VehiclePackageFileType"),
                "vehimapvehicle",
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<string?> PickVehiclePackageImportPathAsync(CancellationToken cancellationToken = default)
    {
        return await _fileDialogService
            .PickOpenFileAsync(
                LO("AppShell.FileDialog.VehiclePackageImportTitle"),
                LO("AppShell.FileDialog.VehiclePackageFileType"),
                "vehimapvehicle",
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<string> ExportBackupAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        if (!_session.IsLoaded)
        {
            return LO("AppShell.ExportBackup.NotLoaded");
        }

        try
        {
            var result = await _session.ExportBackupAsync(backupPath, cancellationToken).ConfigureAwait(true);
            ShellStatus = LFO("AppShell.ExportBackup.Success", backupPath);
            if (result.IncludedManagedAttachmentCount > 0)
            {
                ShellStatus += " " + FormatPlural(
                    "AppShell.ExportBackup.IncludedManagedAttachments",
                    result.IncludedManagedAttachmentCount,
                    result.IncludedManagedAttachmentCount);
            }

            if (result.MissingManagedAttachmentCount > 0)
            {
                ShellStatus += " " + FormatPlural(
                    "AppShell.ExportBackup.MissingManagedAttachments",
                    result.MissingManagedAttachmentCount,
                    result.MissingManagedAttachmentCount);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShellStatus = LFO("AppShell.ExportBackup.Failed", UserFacingError(ex));
        }

        return ShellStatus;
    }

    internal async Task<RestoreOutcome> ImportBackupAsync(string backupPath, CancellationToken cancellationToken = default,
        Func<int, Task<bool>>? confirmIncomplete = null)
    {
        if (!_session.IsLoaded)
        {
            return new(ShellStatus = LO("AppShell.ImportBackup.NotLoaded"), true);
        }

        if (BlockDataActionIfEditing(LO("AppShell.Controller.ImportBackupAction"))) return new(ShellStatus);
        _isRestoringBackup = true;
        NotifyPendingEditStateChanged();
        ShellStatus = ImportStatus;
        BackupRestoreResult? restoreResult = null;
        try
        {
            var (bundle, missing) = await _session.ReadBackupAsync(backupPath, cancellationToken).ConfigureAwait(true);
            if (missing > 0 && (confirmIncomplete is null || !await confirmIncomplete(missing).ConfigureAwait(true)))
            {
                ShellStatus = LO("AppShell.ImportBackup.IncompleteCancelled");
                return new(ShellStatus);
            }

            var previousLanguage = _session.CurrentSupportedSettings.Language;
            restoreResult = await _session.RestoreBackupAsync(bundle, cancellationToken).ConfigureAwait(true);
            if (restoreResult.CleanupPending || restoreResult.ReloadRequired)
                return SuspendRestoredSession(restoreResult);
            _isRestoringBackup = false;
            _packageRecoveryPending = false;
            RefreshShellFromSessionState(applyLaunchTabPreference: false);
            NotifyEditorUnitMetadataChanged();
            ShellStatus = LFO("AppShell.ImportBackup.Success", backupPath);
            if (!string.IsNullOrWhiteSpace(restoreResult.PreRestoreBackupPath))
            {
                ShellStatus += " " + LFO("AppShell.ImportBackup.PreRestoreBackup", restoreResult.PreRestoreBackupPath);
            }

            if (restoreResult.RestoredAttachmentCount > 0)
            {
                ShellStatus += " " + FormatPlural(
                    "AppShell.ImportBackup.RestoredManagedAttachments",
                    restoreResult.RestoredAttachmentCount,
                    restoreResult.RestoredAttachmentCount);
            }

            if (missing > 0)
                ShellStatus += " " + LFO("AppShell.ImportBackup.MissingCount", missing);
            if (!string.Equals(previousLanguage, _session.CurrentSupportedSettings.Language, StringComparison.OrdinalIgnoreCase))
                ShellStatus += " " + LO("AppShell.ImportBackup.LanguageChanged");
            ApplyDataStoreHealthStatusToShell();
            RequestBackgroundRefresh();
            return new(ShellStatus, _session.LastDataStoreHealthReport?.HasWarningsOrErrors == true);
        }
        catch (Exception ex) when (restoreResult is not null && ex is not OutOfMemoryException)
        {
            return SuspendRestoredSession(restoreResult);
        }
        catch (RestoreRollbackPendingException ex)
        {
            return SuspendSession(LFO("Recovery.PendingRollback", UserFacingError(ex)));
        }
        catch (OperationCanceledException)
        {
            return new(ShellStatus = LO("AppShell.Controller.ImportBackupCancelled"));
        }
        catch (Exception ex)
        {
            return new(ShellStatus = LFO("AppShell.ImportBackup.Failed", UserFacingError(ex)), true);
        }
        finally
        {
            _isRestoringBackup = false;
            NotifyPendingEditStateChanged();
        }

    }

    private RestoreOutcome SuspendRestoredSession(BackupRestoreResult result) =>
        SuspendSession(result.CleanupPending
            ? LO("Recovery.PendingCleanup") + " " + LFO("AppShell.ImportBackup.PreRestoreBackup", result.PreRestoreBackupPath)
            : LFO("Recovery.ReloadRequired", result.PreRestoreBackupPath));

    private RestoreOutcome SuspendSession(string message)
    {
        // The on-disk state must be reloaded before the old projections can be used again.
        IsRestoreSuspended = true;
        _session.SuspendUntilReload();
        _isRestoringBackup = false;
        SelectedVehicle = null;
        RefreshVehicleList();
        AuditItems.Clear();
        DashboardAuditItems.Clear();
        DashboardUpcomingTimeline.Clear();
        AuditWorkspace.SelectedDashboardAuditItem = null;
        CostWorkspace.SelectedDashboardCostVehicle = null;
        DashboardWorkspace.SelectedDashboardTimelineItem = null;
        CostVehicles.Clear();
        _currentCostSummary = null;
        VehicleCount = HistoryCount = FuelCount = RecordsCount = RemindersCount = MaintenanceCount = AuditCount = 0;
        AuditWorkspace.SetAuditSummary(string.Empty);
        AuditWorkspace.RefreshVisibleAuditItems(preserveSelection: false);
        CostWorkspace.CostSummary = CostWorkspace.CostComparison = string.Empty;
        CostWorkspace.RefreshVisibleCostVehicles(preserveSelection: false);
        DashboardWorkspace.NotifyDashboardSummariesChanged();
        RefreshFleetOverviews();
        RefreshGlobalSearch();
        SmartAdvisorWorkspace.ApplyProjection(new DesktopSmartAdvisorProjection(string.Empty, []), preserveSelection: false);
        NotifyQuickActionAvailabilityChanged();
        LoadError = message + Environment.NewLine + LFO("Shell.LoadError.DataFolder", _session.AttemptedRoot?.DataPath ?? DataPath);
        ShellStatus = message;
        return new(message, true);
    }

    internal async Task<RestoreOutcome> RecoverDatabaseAsync(string backupPath, DatabaseRecoveryTarget target, CancellationToken cancellationToken)
    {
        if (!CanRecoverDatabase || target != RecoveryTarget) return new(ShellStatus);
        _isRestoringBackup = true;
        NotifyPendingEditStateChanged();
        ShellStatus = ImportStatus;
        BackupRestoreResult? result = null;
        try
        {
            result = await Task.Run(() => _session.RecoverDatabaseAsync(backupPath, target, cancellationToken),
                cancellationToken).ConfigureAwait(true);
            if (result.CleanupPending || result.ReloadRequired)
                return SuspendRestoredSession(result);
            _isRestoringBackup = false;
            Load(applyLaunchTabPreference: true, recoveryRoot: target.Root);
            if (!string.IsNullOrEmpty(LoadError)) return SuspendRestoredSession(result);
            ShellStatus = LFO("Recovery.Success", result.PreRestoreBackupPath);
            ApplyDataStoreHealthStatusToShell();
            RequestBackgroundRefresh();
            return new(ShellStatus, _session.LastDataStoreHealthReport?.HasWarningsOrErrors == true);
        }
        catch (Exception ex) when (result is not null && ex is not OutOfMemoryException)
        {
            return SuspendRestoredSession(result);
        }
        catch (RestoreRollbackPendingException ex)
        {
            return SuspendSession(LFO("Recovery.PendingRollback", UserFacingError(ex)));
        }
        catch (OperationCanceledException) when (RecoveryTarget is not null)
        {
            return new(ShellStatus = LO("AppShell.Controller.ImportBackupCancelled"));
        }
        catch (Exception ex)
        {
            if (RecoveryTarget is null)
            {
                ShellStatus = UserFacingExceptionMessageService.IsStorageFull(ex)
                    ? UserFacingError(ex) + " " + LO("Recovery.RecheckRequired")
                    : LO("Recovery.RecheckRequired");
                LoadError = ShellStatus + Environment.NewLine + LFO("Shell.LoadError.DataFolder", target.Root.DataPath);
            }
            else
            {
                ShellStatus = LFO("Recovery.RetryableFailure", UserFacingError(ex));
            }
            return new(ShellStatus, true);
        }
        finally
        {
            _isRestoringBackup = false;
            NotifyPendingEditStateChanged();
        }
    }

    internal async Task<DataStoreHealthReport> CheckDataStoreHealthAsync(CancellationToken cancellationToken = default)
    {
        if (BlockDataActionIfEditing(LO("AppShell.DataStoreHealth.Action")))
        {
            return new DataStoreHealthReport(
                DataStoreHealthStatus.Warning,
                LO("AppShell.DataStoreHealth.DeferredByPendingEdits"),
                [ShellStatus],
                _dataRoot is null ? string.Empty : Path.Combine(_dataRoot.DataPath, "vehimap.db"),
                _dataRoot?.DataPath ?? string.Empty,
                _session.GetPreMigrationBackupPath());
        }

        var report = await _session.CheckDataStoreHealthAsync(cancellationToken).ConfigureAwait(true);
        ShellStatus = BuildDataStoreHealthShellMessage(report, manual: true);
        return report;
    }

    internal async Task<string> ExportSelectedVehiclePackageAsync(string packagePath, CancellationToken cancellationToken = default)
    {
        if (SelectedVehicle is null)
        {
            ShellStatus = LO("AppShell.VehiclePackage.ExportNoVehicle");
            return ShellStatus;
        }

        if (_dataRoot is null)
        {
            ShellStatus = LO("AppShell.VehiclePackage.ExportNotLoaded");
            return ShellStatus;
        }

        if (BlockDataActionIfEditing(LO("AppShell.VehiclePackage.ExportAction")))
        {
            return ShellStatus;
        }

        try
        {
            var result = await _vehiclePackageService
                .ExportVehicleAsync(packagePath, _dataRoot, _dataSet, SelectedVehicle.Id, cancellationToken)
                .ConfigureAwait(true);
            ShellStatus = LFO("AppShell.VehiclePackage.ExportSuccess", result.VehicleName, result.PackagePath);
            if (result.IncludedAttachmentCount > 0)
            {
                ShellStatus += " " + FormatPlural(
                    "AppShell.VehiclePackage.IncludedAttachments",
                    result.IncludedAttachmentCount,
                    result.IncludedAttachmentCount);
            }

            if (result.MissingAttachmentCount > 0)
            {
                ShellStatus += " " + FormatPlural(
                    "AppShell.VehiclePackage.MissingAttachments",
                    result.MissingAttachmentCount,
                    result.MissingAttachmentCount);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShellStatus = LFO("AppShell.VehiclePackage.ExportFailed", UserFacingError(ex));
        }

        return ShellStatus;
    }

    private bool _packageRecoveryPending;

    internal async Task<string> ImportVehiclePackageAsync(string packagePath, CancellationToken cancellationToken = default)
    {
        if (_packageRecoveryPending)
        {
            ShellStatus = LO("AppShell.VehiclePackage.CleanupPending");
            return ShellStatus;
        }

        if (_dataRoot is null)
        {
            ShellStatus = LO("AppShell.VehiclePackage.ImportNotLoaded");
            return ShellStatus;
        }

        if (BlockDataActionIfEditing(LO("AppShell.VehiclePackage.ImportAction")))
        {
            return ShellStatus;
        }

        _isImportingVehiclePackage = true;
        NotifyPendingEditStateChanged();
        ShellStatus = LO("AppShell.VehiclePackage.ImportInProgress");
        try
        {
            var result = await Task.Run(() => _vehiclePackageService
                .ImportVehicleAsync(packagePath, _dataRoot, _dataSet, cancellationToken), cancellationToken)
                .ConfigureAwait(true);
            _session.RestoreDataSet(result.DataSet);
            _packageRecoveryPending = result.RecoveryPending;
            _isImportingVehiclePackage = false;
            RefreshShellFromSessionState(result.ImportedVehicleId, DetailTabIndex, applyLaunchTabPreference: false);
            ShellStatus = LFO("AppShell.VehiclePackage.ImportSuccess", result.ImportedVehicleName);
            if (RevealCommittedVehicle(result.ImportedVehicleId))
                ShellStatus += " " + LO("VehicleList.Status.SavedOutsideFilters");
            if (result.RestoredAttachmentCount > 0)
            {
                ShellStatus += " " + FormatPlural(
                    "AppShell.VehiclePackage.RestoredAttachments",
                    result.RestoredAttachmentCount,
                    result.RestoredAttachmentCount);
            }

            if (result.RecoveryPending)
                ShellStatus += " " + LO("AppShell.VehiclePackage.CleanupPending");
            else
                RequestBackgroundRefresh();
        }
        catch (OperationCanceledException)
        {
            ShellStatus = LO("AppShell.Controller.ImportVehiclePackageCancelled");
            throw;
        }
        catch (Exception ex)
        {
            ShellStatus = LFO("AppShell.VehiclePackage.ImportFailed", UserFacingError(ex));
        }
        finally
        {
            _isImportingVehiclePackage = false;
            NotifyPendingEditStateChanged();
        }

        return ShellStatus;
    }

    internal DesktopSupportedSettingsSnapshot GetSupportedSettingsSnapshot() =>
        _session.ReadSupportedSettings();

    internal string GetAutomaticBackupStatusText() =>
        _session.BuildAutomaticBackupStatusText();

    internal bool ShouldHideOnLaunch() =>
        !HasLoadError && _session.ReadSupportedSettings().HideOnLaunch;

    internal async Task SaveSupportedSettingsAsync(DesktopSupportedSettingsSnapshot snapshot)
    {
        if (BlockActionDuringWrite()) return;
        if (!_session.IsLoaded)
        {
            return;
        }

        var previous = _session.ReadSupportedSettings();
        _isApplyingSettings = true;
        try
        {
            await _session.ApplySupportedSettingsAsync(snapshot).ConfigureAwait(true);
        }
        finally
        {
            _isApplyingSettings = false;
        }
        Load(SelectedVehicle?.Id, SelectedVehicleTabIndex, applyLaunchTabPreference: false);
        if (HasLoadError) return;
        NotifyEditorUnitMetadataChanged();
        ShellStatus = string.Equals(previous.Language, snapshot.Language, StringComparison.OrdinalIgnoreCase)
            ? DesktopLocalization.Localizer.GetString("Shell.SettingsSaved")
            : DesktopLocalization.Localizer.GetString("Settings.RestartRequiredStatus");
        RequestBackgroundRefresh();
    }

    internal async Task SetDashboardShowOnLaunchAsync(bool showDashboardOnLaunch)
    {
        if (BlockActionDuringWrite()) return;
        if (!_session.IsLoaded)
        {
            DashboardWorkspace.SyncShowDashboardOnLaunch(showDashboardOnLaunch);
            return;
        }

        var current = _session.ReadSupportedSettings();
        if (current.ShowDashboardOnLaunch == showDashboardOnLaunch)
        {
            DashboardWorkspace.SyncShowDashboardOnLaunch(showDashboardOnLaunch);
            return;
        }

        try
        {
            await SaveSupportedSettingsAsync(current with { ShowDashboardOnLaunch = showDashboardOnLaunch }).ConfigureAwait(true);
            if (HasLoadError) return;
            ShellStatus = showDashboardOnLaunch
                ? LO("AppShell.Dashboard.ShowOnLaunchEnabled")
                : LO("AppShell.Dashboard.ShowOnLaunchDisabled");
            DashboardWorkspace.SyncShowDashboardOnLaunch(showDashboardOnLaunch);
        }
        catch
        {
            DashboardWorkspace.SyncShowDashboardOnLaunch(current.ShowDashboardOnLaunch);
            ShellStatus = LO("AppShell.Dashboard.ShowOnLaunchFailed");
        }
    }

    internal async Task<string> CreateAutomaticBackupNowAsync(CancellationToken cancellationToken = default)
    {
        if (!_session.IsLoaded)
        {
            return LO("AppShell.AutomaticBackup.NotLoaded");
        }

        if (BlockDataActionIfEditing(LO("AppShell.AutomaticBackup.CreateAction")))
        {
            return ShellStatus;
        }

        var result = await _session.CreateAutomaticBackupAsync(cancellationToken).ConfigureAwait(true);
        ShellStatus = result.Message;
        RequestBackgroundRefresh();
        return result.Message;
    }

    internal async Task<AutomaticBackupResult> RunAutomaticBackupCheckAsync(CancellationToken cancellationToken = default)
    {
        if (IsWritingData)
            return new AutomaticBackupResult(false, false, string.Empty, WriteStatus);
        if (!_session.IsLoaded)
        {
            return new AutomaticBackupResult(false, true, string.Empty, LO("AppShell.AutomaticBackup.NotLoaded"));
        }

        var result = await _session.RunAutomaticBackupCheckAsync(false, cancellationToken).ConfigureAwait(true);
        if (result.Created || result.IsError)
        {
            ShellStatus = result.Message;
        }

        return result;
    }

    internal bool IsDueNotificationNew(string key, DateOnly day) =>
        !HasPendingEdits && string.IsNullOrEmpty(LoadError) && _session.IsDueNotificationNew(key, day);

    internal Task<bool> RememberDueNotificationAsync(string key, DateOnly day, CancellationToken cancellationToken = default) =>
        IsDueNotificationNew(key, day)
            ? _session.RememberDueNotificationAsync(key, day, cancellationToken)
            : Task.FromResult(false);

    internal void ReloadForBackgroundMonitoring()
    {
        if (!CanUseDataActions || HasLoadError) return;
        Load(SelectedVehicle?.Id, SelectedVehicleTabIndex, applyLaunchTabPreference: false);
    }

    private Task OpenSavedReportAsync(string path, CancellationToken cancellationToken = default)
    {
        ExportFilePolicy.CheckDestination(path, "html");
        return _fileLauncher.OpenAsync(path, cancellationToken);
    }

    internal async Task<string> OpenPrintableVehicleReportAsync(CancellationToken cancellationToken = default)
    {
        if (!_session.IsLoaded)
        {
            ShellStatus = LO("AppShell.PrintableReport.NotLoaded");
            return ShellStatus;
        }

        try
        {
            var now = DateTime.Now;
            var html = _printableVehicleReportService.BuildHtml(
                _dataSet,
                _metaByVehicleId,
                _timelineService,
                DateOnly.FromDateTime(now),
                now);
            var fileName = _printableVehicleReportService.BuildFileName(now);
            var reportPath = await _fileSaveService
                .SaveTextAsync(
                    LO("AppShell.FileDialog.PrintableReportTitle"),
                    fileName,
                    html,
                    LO("AppShell.FileDialog.HtmlFileType"),
                    "html",
                    ["*.html", "*.htm"],
                    cancellationToken)
                .ConfigureAwait(true);

            if (string.IsNullOrWhiteSpace(reportPath))
            {
                ShellStatus = LO("AppShell.PrintableReport.SaveCancelled");
                return ShellStatus;
            }

            try
            {
                await OpenSavedReportAsync(reportPath, cancellationToken).ConfigureAwait(true);
                ShellStatus = LFO("AppShell.PrintableReport.SavedAndOpened", reportPath);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ShellStatus = LFO("AppShell.PrintableReport.SavedOpenFailed", reportPath, UserFacingError(ex));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShellStatus = LFO("AppShell.PrintableReport.Failed", UserFacingError(ex));
        }

        return ShellStatus;
    }

    // Repair reminders belong in the audit/dashboard, never in desktop notifications or their activation targets.
    private IEnumerable<AuditItemViewModel> NotificationAuditItems =>
        AuditItems.Where(item => item.EntityKind != ApplicationEntityKinds.Repair);

    internal DesktopBackgroundSnapshot BuildBackgroundSnapshot()
    {
        var attentionTimelineItems = BuildBackgroundAttentionItems();
        var appName = _session.GetAppInfo().ApplicationName;

        var tooltipSummary = LFO(
            "AppShell.Background.TooltipSummary",
            FormatPlural("AppShell.Background.VehicleCount", VehicleCount, VehicleCount),
            FormatPlural("AppShell.Background.ReviewCount", AuditCount, AuditCount),
            FormatPlural("AppShell.Background.DueDateCount", DashboardUpcomingTimeline.Count, DashboardUpcomingTimeline.Count));
        var toolTipLines = new List<string>
        {
            appName,
            tooltipSummary
        };

        var firstAttention = attentionTimelineItems.FirstOrDefault();
        if (firstAttention is not null)
        {
            toolTipLines.Add(LFO("AppShell.Background.NearestAttention", firstAttention.VehicleName, firstAttention.Title, firstAttention.Date, firstAttention.Status));
        }
        else if (DashboardUpcomingTimeline.FirstOrDefault() is { } firstUpcoming)
        {
            toolTipLines.Add(LFO("AppShell.Background.NearestUpcoming", firstUpcoming.VehicleName, firstUpcoming.Title, firstUpcoming.Date));
        }

        if (firstAttention is not null)
        {
            return new DesktopBackgroundSnapshot(
                string.Join(Environment.NewLine, toolTipLines),
                FormattableString.Invariant($"timeline|{attentionTimelineItems.Count}|{firstAttention.VehicleId}|{firstAttention.Kind}|{firstAttention.EntryId}|{firstAttention.SortDate:yyyy-MM-dd}"),
                FormatPlural("AppShell.Background.NotificationTimelineTitle", attentionTimelineItems.Count, attentionTimelineItems.Count),
                LFO("AppShell.Background.NotificationTimelineMessage", firstAttention.VehicleName, firstAttention.Title, firstAttention.Date, firstAttention.Status),
                true);
        }

        var notificationAuditItems = NotificationAuditItems.ToList();
        if (notificationAuditItems.Count > 0)
        {
            var firstAudit = notificationAuditItems[0];
            return new DesktopBackgroundSnapshot(
                string.Join(Environment.NewLine, toolTipLines),
                $"audit|{notificationAuditItems.Count}|{firstAudit.VehicleId}|{firstAudit.EntityKind}|{firstAudit.EntityId}",
                FormatPlural("AppShell.Background.NotificationAuditTitle", notificationAuditItems.Count, notificationAuditItems.Count),
                LFO("AppShell.Background.NotificationAuditMessage", firstAudit.VehicleName, firstAudit.Title, firstAudit.Message),
                true);
        }

        return new DesktopBackgroundSnapshot(
            string.Join(Environment.NewLine, toolTipLines),
            "none",
            string.Empty,
            string.Empty,
            false);
    }

    private List<VehicleTimelineItemViewModel> BuildBackgroundAttentionItems()
    {
        return _timelineService.BuildFleetDeadlines(_dataSet, DateOnly.FromDateTime(DateTime.Today))
            .Values.SelectMany(items => items)
            .Where(item => item.Attention != DeadlineAttention.None)
            .OrderBy(item => item.IsFuture ? 1 : 0)
            .ThenBy(item => item.IsFuture ? item.Date.DayNumber : -item.Date.DayNumber)
            .ThenBy(item => item.VehicleName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.KindLabel, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(CreateTimelineItemViewModel)
            .ToList();
    }

    internal void ShowDashboardFromTray()
    {
        if (BlockWorkspaceNavigationIfEditing())
        {
            return;
        }

        SelectedVehicleTabIndex = DesktopTabIndexes.Dashboard;
        RequestFocus(DesktopFocusTarget.SelectedVehicleTabHeader);
    }

    internal AboutDialogViewModel BuildAboutDialogModel()
    {
        var appInfo = _session.GetAppInfo();
        var dataMode = _dataRoot?.IsPortable == true ? LO("AppShell.About.DataModePortable") : LO("AppShell.About.DataModeSystem");
        var dataPath = _dataRoot?.DataPath ?? LO("AppShell.About.DataPathNotLoaded");

        return new AboutDialogViewModel(
            appInfo.ApplicationName,
            appInfo.AppVersion,
            appInfo.FileVersion,
            appInfo.RuntimeMode,
            dataPath,
            dataMode,
            appInfo.PlatformDescription,
            appInfo.FrameworkDescription,
            appInfo.ApplicationPath,
            appInfo.ReleaseNotesUrl,
            appInfo.ReleaseChannel,
            DesktopLocalization.Localizer);
    }

    internal string BuildFeedbackIssueUrl()
    {
        var appInfo = _session.GetAppInfo();
        return FeedbackIssueUrlBuilder.Build(appInfo, DataMode, VehicleCount, AuditCount, DesktopLocalization.Localizer);
    }

    internal async Task<string> OpenExternalAsync(string path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            ShellStatus = LO("AppShell.External.Empty");
            return ShellStatus;
        }

        try
        {
            await _fileLauncher.OpenAsync(path, cancellationToken).ConfigureAwait(false);
            ShellStatus = LFO("AppShell.External.Opened", path);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShellStatus = LFO("AppShell.External.Failed", UserFacingError(ex));
        }

        return ShellStatus;
    }

    internal async Task<string> OpenDataFolderAsync(CancellationToken cancellationToken = default)
    {
        var dataPath = _dataRoot?.DataPath;
        if (string.IsNullOrWhiteSpace(dataPath))
        {
            ShellStatus = LO("AppShell.DataFolder.NotLoaded");
            return ShellStatus;
        }

        try
        {
            if (BlockDataActionIfEditing(LO("AppShell.DataFolder.Action")))
            {
                return ShellStatus;
            }

            Directory.CreateDirectory(dataPath);
            await _fileLauncher.OpenFolderAsync(dataPath, cancellationToken).ConfigureAwait(false);
            ShellStatus = LFO("AppShell.DataFolder.Opened", dataPath);
        }
        catch (Exception ex)
        {
            ShellStatus = LFO("AppShell.DataFolder.Failed", UserFacingError(ex));
        }

        return ShellStatus;
    }

    internal async Task<string> OpenAutomaticBackupFolderAsync(CancellationToken cancellationToken = default)
    {
        var backupDirectory = _session.GetAutomaticBackupDirectoryPath();
        if (string.IsNullOrWhiteSpace(backupDirectory))
        {
            ShellStatus = LO("AppShell.AutomaticBackupFolder.NotLoaded");
            return ShellStatus;
        }

        if (BlockDataActionIfEditing(LO("AppShell.AutomaticBackupFolder.Action")))
        {
            return ShellStatus;
        }

        try
        {
            Directory.CreateDirectory(backupDirectory);
            await _fileLauncher.OpenFolderAsync(backupDirectory, cancellationToken).ConfigureAwait(false);
            ShellStatus = LFO("AppShell.AutomaticBackupFolder.Opened", backupDirectory);
        }
        catch (Exception ex)
        {
            ShellStatus = LFO("AppShell.AutomaticBackupFolder.Failed", UserFacingError(ex));
        }

        return ShellStatus;
    }

    internal async Task<string> OpenPreMigrationBackupFolderAsync(CancellationToken cancellationToken = default)
    {
        var backupDirectory = _session.GetPreMigrationBackupPath();
        if (string.IsNullOrWhiteSpace(backupDirectory) || !Directory.Exists(backupDirectory))
        {
            ShellStatus = LO("AppShell.PreMigrationBackupFolder.NotAvailable");
            return ShellStatus;
        }

        if (BlockDataActionIfEditing(LO("AppShell.PreMigrationBackupFolder.Action")))
        {
            return ShellStatus;
        }

        try
        {
            await _fileLauncher.OpenFolderAsync(backupDirectory, cancellationToken).ConfigureAwait(false);
            ShellStatus = LFO("AppShell.PreMigrationBackupFolder.Opened", backupDirectory);
        }
        catch (Exception ex)
        {
            ShellStatus = LFO("AppShell.PreMigrationBackupFolder.Failed", UserFacingError(ex));
        }

        return ShellStatus;
    }

    private static string BuildDataStoreHealthShellMessage(DataStoreHealthReport report, bool manual)
    {
        return report.Status switch
        {
            DataStoreHealthStatus.Healthy when manual => LO("AppShell.DataStoreHealth.HealthyManual"),
            DataStoreHealthStatus.Healthy => LO("AppShell.DataStoreHealth.Healthy"),
            _ => LFO("AppShell.DataStoreHealth.Summary", report.Summary)
        };
    }

    internal async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var appInfo = _session.GetAppInfo();
        try
        {
            var result = await _session.CheckForUpdatesAsync(cancellationToken).ConfigureAwait(true);
            ShellStatus = result.Message;
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShellStatus = LFO("AppShell.Update.CheckFailed", UserFacingError(ex));
            return new UpdateCheckResult(
                appInfo.AppVersion,
                string.Empty,
                false,
                null,
                appInfo.ReleaseNotesUrl,
                null,
                null,
                null,
                false,
                ShellStatus,
                ShellStatus);
        }
    }

    internal async Task<UpdateInstallResult> PrepareUpdateInstallAsync(
        UpdateCheckResult result,
        IProgress<UpdateInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var installResult = await _session.PrepareInstallAsync(result, progress, cancellationToken).ConfigureAwait(true);
            ShellStatus = installResult.Message;
            return installResult;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShellStatus = LFO("AppShell.Update.PrepareInstallFailed", UserFacingError(ex));
            return new UpdateInstallResult(false, ShellStatus, null);
        }
    }

    private static string BuildSafeFileName(string value)
    {
        var safeName = string.Join("_", value.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
        return string.IsNullOrWhiteSpace(safeName)
            ? LO("AppShell.FileName.VehicleFallback")
            : safeName;
    }
}
