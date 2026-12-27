// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Vehimap.Application.Models;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;

namespace Vehimap.Desktop.Services;

internal interface IAppShellDialogService
{
    Task<SettingsDialogResult?> ShowSettingsAsync(Window owner, DesktopSupportedSettingsSnapshot snapshot, string automaticBackupStatus);

    Task<bool> ConfirmBackupImportAsync(Window owner, string backupPath, string destinationFolder, bool emergency);

    Task<bool> ConfirmIncompleteRestoreAsync(Window owner, string backupPath, string destinationFolder, int missing);

    Task ShowRestoreNoticeAsync(Window owner, string message);

    Task<bool> ConfirmDiscardPendingChangesAsync(Window owner, string pendingEditLabel, string actionDescription);

    Task<DataStoreHealthDialogAction> ShowDataStoreHealthAsync(Window owner, DataStoreHealthDialogViewModel model);

    Task<AboutDialogAction> ShowAboutAsync(Window owner, AboutDialogViewModel model);

    Task<UpdateDialogAction> ShowUpdateAsync(Window owner, UpdateDialogViewModel model);

    Task<UpdateInstallResult> ShowUpdateInstallProgressAsync(
        Window owner,
        UpdateInstallProgressDialogViewModel model,
        Func<IProgress<UpdateInstallProgress>, CancellationToken, Task<UpdateInstallResult>> prepareInstallAsync);

    Task<TrayActionsDialogAction> ShowTrayActionsAsync(Window? owner, TrayActionsDialogViewModel model);
}
