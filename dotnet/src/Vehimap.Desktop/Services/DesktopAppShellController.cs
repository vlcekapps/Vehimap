// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Vehimap.Application;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;

namespace Vehimap.Desktop.Services;

internal sealed class DesktopAppShellController
{
    private readonly IAppShellDialogService _dialogService;
    private readonly IUpdateInstallLauncher _updateInstallLauncher;
    private bool _updateInProgress;

    public DesktopAppShellController(
        IAppShellDialogService dialogService,
        IUpdateInstallLauncher updateInstallLauncher)
    {
        _dialogService = dialogService;
        _updateInstallLauncher = updateInstallLauncher;
    }

    public async Task OpenSettingsAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        if (shell.BlockActionDuringWrite()) return;
        try
        {
            var result = await _dialogService
                .ShowSettingsAsync(owner, shell.GetSupportedSettingsSnapshot(), shell.GetAutomaticBackupStatusText())
                .ConfigureAwait(true);
            if (result is null)
            {
                shell.ShellStatus = DesktopLocalization.Localizer.GetString("Shell.SettingsCanceled");
                return;
            }

            await shell.SaveSupportedSettingsAsync(result.Snapshot).ConfigureAwait(true);
            if (result.CreateBackupNow && shell.CanCreateAutomaticBackupNow && !shell.HasLoadError)
            {
                await shell.CreateAutomaticBackupNowAsync(cancellationToken).ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            shell.ShellStatus = DesktopLocalization.Localizer.Format("Shell.SettingsFailed", UserFacingError(ex));
        }
    }

    public async Task ExportBackupAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        try
        {
            var backupPath = await shell.PickBackupExportPathAsync(cancellationToken).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(backupPath))
            {
                shell.ShellStatus = L("AppShell.Controller.ExportBackupCancelled");
                return;
            }

            await shell.ExportBackupAsync(backupPath, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            shell.ShellStatus = LF("AppShell.Controller.ExportBackupStartFailed", UserFacingError(ex));
        }
    }

    public Task OpenPrintableReportAsync(MainWindowViewModel shell, CancellationToken cancellationToken = default) =>
        shell.OpenPrintableVehicleReportAsync(cancellationToken);

    public async Task ExportVehiclePackageAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        try
        {
            var packagePath = await shell.PickVehiclePackageExportPathAsync(cancellationToken).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(packagePath))
            {
                shell.ShellStatus = L("AppShell.Controller.ExportVehiclePackageCancelled");
                return;
            }

            await shell.ExportSelectedVehiclePackageAsync(packagePath, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            shell.ShellStatus = LF("AppShell.Controller.ExportVehiclePackageStartFailed", UserFacingError(ex));
        }
    }

    public async Task ImportVehiclePackageAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        try
        {
            if (shell.BlockDataActionIfEditing(L("AppShell.Controller.ImportVehiclePackageAction")) || !shell.CanImportVehiclePackage) return;

            var packagePath = await shell.PickVehiclePackageImportPathAsync(cancellationToken).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(packagePath))
            {
                shell.ShellStatus = L("AppShell.Controller.ImportVehiclePackageCancelled");
                return;
            }

            await shell.ImportVehiclePackageAsync(packagePath, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            shell.ShellStatus = L("AppShell.Controller.ImportVehiclePackageCancelled");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            shell.ShellStatus = LF("AppShell.Controller.ImportVehiclePackageStartFailed", UserFacingError(ex));
        }
    }

    public async Task ImportBackupAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        RestoreOutcome outcome;
        try
        {
            if (shell.BlockDataActionIfEditing(L("AppShell.Controller.ImportBackupAction")) || !shell.CanUseDataActions) return;

            var backupPath = await shell.PickBackupImportPathAsync(cancellationToken).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(backupPath))
            {
                shell.ShellStatus = L("AppShell.Controller.ImportBackupCancelled");
                return;
            }

            var confirmed = await _dialogService.ConfirmBackupImportAsync(owner, backupPath, shell.DataPath, emergency: false).ConfigureAwait(true);
            if (!confirmed)
            {
                shell.ShellStatus = L("AppShell.Controller.ImportBackupNotConfirmed");
                return;
            }

            outcome = await shell.ImportBackupAsync(backupPath, cancellationToken,
                missing => _dialogService.ConfirmIncompleteRestoreAsync(owner, backupPath, shell.DataPath, missing)).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            shell.ShellStatus = L("AppShell.Controller.ImportBackupCancelled");
            return;
        }
        catch (Exception ex)
        {
            shell.ShellStatus = LF("AppShell.Controller.ImportBackupStartFailed", UserFacingError(ex));
            outcome = new(shell.ShellStatus, true);
        }
        await ShowRestoreNoticeIfNeededAsync(owner, outcome);
    }

    public async Task RecoverDatabaseAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        if (!shell.CanRecoverDatabase || shell.RecoveryTarget is not { } target) return;
        RestoreOutcome outcome;
        try
        {
            var path = await shell.PickBackupImportPathAsync(cancellationToken).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(path) ||
                !await _dialogService.ConfirmBackupImportAsync(owner, path, target.Root.DataPath, emergency: true).ConfigureAwait(true))
            {
                shell.ShellStatus = L("AppShell.Controller.ImportBackupCancelled");
                return;
            }
            outcome = await shell.RecoverDatabaseAsync(path, target, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            shell.ShellStatus = L("AppShell.Controller.ImportBackupCancelled");
            return;
        }
        catch (Exception ex)
        {
            shell.ShellStatus = LF("Recovery.Failed", UserFacingError(ex));
            outcome = new(shell.ShellStatus, true);
        }
        await ShowRestoreNoticeIfNeededAsync(owner, outcome);
    }

    private async Task ShowRestoreNoticeIfNeededAsync(Window owner, RestoreOutcome outcome)
    {
        if (!outcome.RequiresAttention) return;
        try { await _dialogService.ShowRestoreNoticeAsync(owner, outcome.Message); }
        catch (InvalidOperationException)
        {
            // The owner may already be closing. Keep the original result in the shell.
        }
    }

    public async Task OpenDataStoreHealthAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        try
        {
            var report = await shell.CheckDataStoreHealthAsync(cancellationToken).ConfigureAwait(true);
            var action = await _dialogService
                .ShowDataStoreHealthAsync(owner, new DataStoreHealthDialogViewModel(report))
                .ConfigureAwait(true);
            switch (action)
            {
                case DataStoreHealthDialogAction.OpenDataFolder:
                    await shell.OpenDataFolderAsync(cancellationToken).ConfigureAwait(true);
                    break;
                case DataStoreHealthDialogAction.OpenPreMigrationBackupFolder:
                    await shell.OpenPreMigrationBackupFolderAsync(cancellationToken).ConfigureAwait(true);
                    break;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            shell.ShellStatus = LF("AppShell.Controller.DataStoreHealthFailed", UserFacingError(ex));
        }
    }

    public async Task OpenAboutAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        try
        {
            var aboutModel = shell.BuildAboutDialogModel();
            var action = await _dialogService
                .ShowAboutAsync(owner, aboutModel)
                .ConfigureAwait(true);
            switch (action)
            {
                case AboutDialogAction.OpenReleaseNotes when !string.IsNullOrWhiteSpace(aboutModel.ReleaseNotesUrl):
                    await shell.OpenExternalAsync(aboutModel.ReleaseNotesUrl, cancellationToken).ConfigureAwait(true);
                    break;
                case AboutDialogAction.ThankAuthor:
                    await OpenAuthorSupportAsync(shell, cancellationToken).ConfigureAwait(true);
                    break;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            shell.ShellStatus = LF("AppShell.Controller.AboutFailed", UserFacingError(ex));
        }
    }

    public Task OpenAuthorSupportAsync(MainWindowViewModel shell, CancellationToken cancellationToken = default) =>
        shell.OpenExternalAsync(AboutDialogViewModel.AuthorSupportUrl, cancellationToken);

    public Task OpenFeedbackIssueAsync(MainWindowViewModel shell, CancellationToken cancellationToken = default) =>
        shell.OpenExternalAsync(shell.BuildFeedbackIssueUrl(), cancellationToken);

    public async Task<bool> CheckForUpdatesAsync(Window owner, MainWindowViewModel shell, CancellationToken cancellationToken = default)
    {
        if (_updateInProgress || shell.BlockDataActionIfEditing(L("UpdateCheck.Title"))) return false;
        if (OwnerUnavailable()) return false;
        _updateInProgress = true;
        var downloading = false;
        try
        {
            shell.ShellStatus = L("UpdateCheck.Status.Checking");
            var (action, result) = await _dialogService.ShowUpdateCheckAsync(owner, async token =>
            {
                var response = await shell.CheckForUpdatesAsync(token);
                token.ThrowIfCancellationRequested();
                return new UpdateDialogViewModel(response, DesktopLocalization.Localizer, shell.CurrentCulturePreferences);
            }, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (shell.BlockDataActionIfEditing(L("UpdateCheck.Title"))) return false;
            if (result is null || OwnerUnavailable())
            {
                shell.ShellStatus = L("UpdateCheck.Status.Cancelled");
                return false;
            }
            shell.ShellStatus = result.Message;

            switch (action)
            {
                case UpdateDialogAction.PrimaryAction when result.IsUpdateAvailable:
                    if (result.CanInstallAutomatically)
                    {
                        var installAction = L("AppShell.Controller.InstallUpdateAction");
                        if (shell.BlockDataActionIfEditing(installAction)) return false;
                        downloading = true;
                        var installResult = await _dialogService.ShowUpdateInstallProgressAsync(
                                owner,
                                new UpdateInstallProgressDialogViewModel(DesktopLocalization.Localizer, shell.CurrentCulturePreferences),
                                async (progress, progressCancellationToken) =>
                                {
                                    using var download = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, progressCancellationToken);
                                    return await shell.PrepareUpdateInstallAsync(result, progress, download.Token);
                                })
                            .ConfigureAwait(true);
                        if (installResult.WasCancelled || cancellationToken.IsCancellationRequested || OwnerUnavailable())
                        {
                            installResult.InstallPlan?.DiscardStagedFiles?.Invoke();
                            shell.ShellStatus = L("UpdateInstall.CancelledResult");
                            return false;
                        }
                        if (installResult.IsReady && installResult.InstallPlan is not null)
                        {
                            if (shell.BlockDataActionIfEditing(installAction))
                            {
                                installResult.InstallPlan.DiscardStagedFiles?.Invoke();
                                return false;
                            }
                            try
                            {
                                _updateInstallLauncher.Launch(installResult.InstallPlan);
                            }
                            catch
                            {
                                installResult.InstallPlan.DiscardStagedFiles?.Invoke();
                                throw;
                            }
                            shell.ShellStatus = L("AppShell.Controller.UpdateInstallerLaunched");
                            return true;
                        }

                        shell.ShellStatus = installResult.Message;

                        await _dialogService.ShowUpdateAsync(
                                owner,
                                new UpdateDialogViewModel(new UpdateCheckResult(
                                    result.CurrentVersion,
                                    result.LatestVersion,
                                    false,
                                    result.PublishedAt,
                                    result.NotesUrl,
                                    result.AssetUrl,
                                    result.Sha256,
                                    result.AssetSize,
                                    false,
                                    installResult.Message,
                                    installResult.Message),
                                    DesktopLocalization.Localizer,
                                    shell.CurrentCulturePreferences, preparationFailed: true))
                            .ConfigureAwait(true);
                        return false;
                    }

                    if (LegacyUpdateManifestParser.IsWebLink(result.NotesUrl))
                    {
                        await shell.OpenExternalAsync(result.NotesUrl!, cancellationToken).ConfigureAwait(true);
                    }
                    else if (LegacyUpdateManifestParser.IsWebLink(result.AssetUrl))
                    {
                        await shell.OpenExternalAsync(result.AssetUrl!, cancellationToken).ConfigureAwait(true);
                    }

                    return false;
                case UpdateDialogAction.OpenAsset when result.IsUpdateAvailable:
                    if (LegacyUpdateManifestParser.IsWebLink(result.AssetUrl))
                    {
                        await shell.OpenExternalAsync(result.AssetUrl!, cancellationToken).ConfigureAwait(true);
                    }

                    return false;
                default:
                    return false;
            }
        }
        catch (OperationCanceledException)
        {
            shell.ShellStatus = L(downloading ? "UpdateInstall.CancelledResult" : "UpdateCheck.Status.Cancelled");
            return false;
        }
        catch (Exception ex)
        {
            shell.ShellStatus = LF("AppShell.Controller.UpdateCheckFailed", UserFacingError(ex));
            return false;
        }
        finally
        {
            _updateInProgress = false;
        }

        bool OwnerUnavailable() => owner is not null &&
            (!owner.IsVisible || owner.OwnedWindows.Any(child => child.IsDialog && child.IsVisible));
    }

    public async Task<bool> ConfirmDiscardPendingChangesAsync(Window owner, MainWindowViewModel shell, string actionDescription)
    {
        if (shell.BlockActionDuringWrite()) return false;
        if (!shell.HasPendingEdits)
        {
            return true;
        }

        return await _dialogService
            .ConfirmDiscardPendingChangesAsync(owner, shell.GetPendingEditLabel(), actionDescription)
            .ConfigureAwait(true);
    }

    private static string L(string key) => DesktopLocalization.Localizer.GetString(key);

    private static string LF(string key, params object?[] args) => DesktopLocalization.Localizer.Format(key, args);

    private static string UserFacingError(Exception exception) =>
        UserFacingExceptionMessageService.Describe(exception, DesktopLocalization.Localizer);
}
