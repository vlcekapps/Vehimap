// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Vehimap.Application;
using Vehimap.Application.Models;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;

namespace Vehimap.Desktop.Services;

internal sealed class AvaloniaAppShellDialogService : IAppShellDialogService
{
    public async Task<SettingsDialogResult?> ShowSettingsAsync(Window owner, DesktopSupportedSettingsSnapshot snapshot, string automaticBackupStatus)
    {
        var dialog = new SettingsWindow
        {
            DataContext = SettingsDialogViewModel.FromSnapshot(snapshot, automaticBackupStatus, DesktopLocalization.Localizer)
        };

        return await dialog.ShowDialog<SettingsDialogResult?>(owner);
    }

    public async Task<bool> ConfirmBackupImportAsync(Window owner, string backupPath, string destinationFolder, bool emergency)
    {
        var localizer = DesktopLocalization.Localizer;
        var confirmation = new ConfirmationWindow
        {
            DataContext = new ConfirmationDialogViewModel(
                localizer.GetString(emergency ? "Recovery.Title" : "AppShell.ImportBackup.ConfirmTitle"),
                localizer.Format(emergency ? "Recovery.ConfirmMessage" : "AppShell.ImportBackup.ConfirmMessage",
                    Environment.NewLine, backupPath, destinationFolder),
                localizer.GetString(emergency ? "Recovery.ConfirmAction" : "AppShell.ImportBackup.ConfirmAction"),
                localizer.GetString("Common.Cancel"))
        };

        return await confirmation.ShowDialog<bool>(owner);
    }

    public Task<bool> ConfirmIncompleteRestoreAsync(Window owner, string backupPath, string destinationFolder, int missing)
    {
        var localizer = DesktopLocalization.Localizer;
        var confirmation = new ConfirmationWindow
        {
            DataContext = new ConfirmationDialogViewModel(
                localizer.GetString("AppShell.ImportBackup.IncompleteTitle"),
                localizer.Format("AppShell.ImportBackup.IncompleteMessage", Environment.NewLine, backupPath, destinationFolder, missing),
                localizer.GetString("AppShell.ImportBackup.IncompleteAction"),
                localizer.GetString("Common.Cancel"))
        };
        return confirmation.ShowDialog<bool>(owner);
    }

    public Task ShowRestoreNoticeAsync(Window owner, string message)
    {
        var localizer = DesktopLocalization.Localizer;
        var window = new ConfirmationWindow
        {
            DataContext = new ConfirmationDialogViewModel(localizer.GetString("Recovery.NoticeTitle"),
                message, null, localizer.GetString("Common.Close"))
        };
        return window.ShowDialog<bool>(owner);
    }

    public async Task<bool> ConfirmDiscardPendingChangesAsync(Window owner, string pendingEditLabel, string actionDescription)
    {
        var localizer = DesktopLocalization.Localizer;
        var subject = string.IsNullOrWhiteSpace(pendingEditLabel)
            ? localizer.GetString("PendingEdits.Confirmation.SubjectFallback")
            : pendingEditLabel.Trim();
        var actionText = string.IsNullOrWhiteSpace(actionDescription)
            ? localizer.GetString("PendingEdits.Confirmation.ActionFallback")
            : actionDescription.Trim();
        var message = string.Join(
            Environment.NewLine + Environment.NewLine,
            localizer.Format("PendingEdits.Confirmation.MessageLead", subject),
            localizer.Format("PendingEdits.Confirmation.MessageDiscard", actionText),
            localizer.GetString("PendingEdits.Confirmation.MessageQuestion"));

        var confirmation = new ConfirmationWindow
        {
            DataContext = new ConfirmationDialogViewModel(
                localizer.GetString("PendingEdits.Confirmation.Title"),
                message,
                localizer.GetString("PendingEdits.Confirmation.Confirm"),
                localizer.GetString("PendingEdits.Confirmation.Cancel"))
        };

        return await confirmation.ShowDialog<bool>(owner);
    }

    public async Task<DataStoreHealthDialogAction> ShowDataStoreHealthAsync(Window owner, DataStoreHealthDialogViewModel model)
    {
        var dialog = new DataStoreHealthWindow
        {
            DataContext = model
        };

        return await dialog.ShowDialog<DataStoreHealthDialogAction>(owner);
    }

    public async Task<AboutDialogAction> ShowAboutAsync(Window owner, AboutDialogViewModel model)
    {
        var dialog = new AboutWindow
        {
            DataContext = model
        };

        return await dialog.ShowDialog<AboutDialogAction>(owner);
    }

    public async Task<UpdateDialogAction> ShowUpdateAsync(Window owner, UpdateDialogViewModel model)
    {
        var dialog = new UpdateCheckWindow
        {
            DataContext = model
        };

        return await dialog.ShowDialog<UpdateDialogAction>(owner);
    }

    public async Task<(UpdateDialogAction Action, UpdateCheckResult? Result)> ShowUpdateCheckAsync(
        Window owner, Func<CancellationToken, Task<UpdateDialogViewModel>> check, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var dialog = new UpdateCheckWindow
        {
            DataContext = new UpdateDialogViewModel(null, DesktopLocalization.Localizer)
        };
        void CancelPendingCheck(object? sender, EventArgs e) => request.Cancel();
        dialog.Closed += CancelPendingCheck;
        try
        {
            var action = dialog.ShowDialog<UpdateDialogAction>(owner);
            request.Token.ThrowIfCancellationRequested();
            // A cancelled read must not hold the UI open, even if the transport finishes late.
            var model = await check(request.Token).WaitAsync(request.Token);
            request.Token.ThrowIfCancellationRequested();
            dialog.Closed -= CancelPendingCheck;
            dialog.ShowResult(model);
            return (await action.WaitAsync(cancellationToken), model.Result);
        }
        finally
        {
            dialog.Closed -= CancelPendingCheck;
            if (dialog.IsVisible) dialog.Close(UpdateDialogAction.Close);
        }
    }

    public async Task<UpdateInstallResult> ShowUpdateInstallProgressAsync(
        Window owner,
        UpdateInstallProgressDialogViewModel model,
        Func<IProgress<UpdateInstallProgress>, CancellationToken, Task<UpdateInstallResult>> prepareInstallAsync)
    {
        var dialog = new UpdateInstallProgressWindow
        {
            DataContext = model,
            PrepareInstallAsync = prepareInstallAsync
        };

        return await dialog.ShowDialog<UpdateInstallResult>(owner);
    }

    public async Task<TrayActionsDialogAction> ShowTrayActionsAsync(Window? owner, TrayActionsDialogViewModel model)
    {
        var dialog = new TrayActionsWindow
        {
            DataContext = model
        };

        if (owner is not null && owner.IsVisible)
        {
            await dialog.ShowDialog(owner);
            return dialog.Result;
        }

        var completion = new TaskCompletionSource<TrayActionsDialogAction>();
        void OnClosed(object? sender, EventArgs e)
        {
            dialog.Closed -= OnClosed;
            completion.TrySetResult(dialog.Result);
        }

        dialog.Closed += OnClosed;
        dialog.Show();
        return await completion.Task.ConfigureAwait(true);
    }
}
