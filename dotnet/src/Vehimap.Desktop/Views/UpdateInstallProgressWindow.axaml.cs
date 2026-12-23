// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Vehimap.Application.Models;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;

namespace Vehimap.Desktop.Views;

public partial class UpdateInstallProgressWindow : Window
{
    private readonly CancellationTokenSource _cancellation = new();
    private bool _started;
    private bool _operationFinished;

    public UpdateInstallProgressWindow()
    {
        AvaloniaXamlLoader.Load(this);
        KeyboardAccessibilityHelper.RegisterWindow(this);
        DialogLayout.EnableKeyboardScrolling(this.FindControl<ScrollViewer>("ProgressScrollViewer")!);
        AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Opened += OnOpened;
        Closing += (_, e) =>
        {
            if (_operationFinished) return;
            e.Cancel = true;
            RequestCancellation();
        };
    }

    public Func<IProgress<UpdateInstallProgress>, CancellationToken, Task<UpdateInstallResult>>? PrepareInstallAsync { get; set; }

    public UpdateInstallResult Result { get; private set; } =
        new(false, DesktopLocalization.Localizer.GetString("UpdateInstall.NotStartedResult"), null);

    private void OnOpened(object? sender, EventArgs e)
    {
        DialogLayout.FitWorkingArea(this);
        this.FindControl<Button>("CancelButton")?.Focus();
        if (_started)
        {
            return;
        }

        _started = true;
        Dispatcher.UIThread.Post(async () => await RunPrepareInstallAsync().ConfigureAwait(true), DispatcherPriority.Background);
    }

    private async Task RunPrepareInstallAsync()
    {
        var model = DataContext as UpdateInstallProgressDialogViewModel;
        try
        {
            _cancellation.Token.ThrowIfCancellationRequested();
            if (model is not null && PrepareInstallAsync is not null)
            {
                var progress = new Progress<UpdateInstallProgress>(model.ApplyProgress);
                Result = await PrepareInstallAsync(progress, _cancellation.Token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
        {
            // Handle both cooperative cancellation and a late success in the same place below.
        }
        catch (Exception)
        {
            Result = new UpdateInstallResult(
                false, DesktopLocalization.Localizer.GetString("UpdateService.Install.PrepareFailed"), null);
        }

        _operationFinished = true;
        if (_cancellation.IsCancellationRequested)
        {
            Result.InstallPlan?.DiscardStagedFiles?.Invoke();
            Result = new UpdateInstallResult(false, DesktopLocalization.Localizer.GetString("UpdateInstall.CancelledResult"),
                null, WasCancelled: true);
        }
        _cancellation.Dispose();
        if (Result.IsReady) model?.MarkCompleted(Result.Message);
        else model?.MarkStopped(Result.Message);
        Close(Result);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => RequestCancellation();

    private void RequestCancellation()
    {
        if (_operationFinished || _cancellation.IsCancellationRequested) return;
        (DataContext as UpdateInstallProgressDialogViewModel)?.MarkCancelling();
        _cancellation.Cancel();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (KeyboardAccessibilityHelper.ShouldSkipGlobalShortcut(e))
        {
            return;
        }

        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        e.Handled = true;
        OnCancelClick(sender, e);
    }
}
