// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;

namespace Vehimap.Desktop.Services;

internal sealed class DesktopAppRuntimeController : IAsyncDisposable
{
    private static readonly TimeSpan DueCheckInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan BackupCheckInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan InitialBackgroundDelay = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan ResumeBackgroundDelay = TimeSpan.FromMilliseconds(1500);

    private readonly IClassicDesktopStyleApplicationLifetime _desktopLifetime;
    private readonly MainWindow _mainWindow;
    private readonly MainWindowViewModel _shell;
    private readonly ITrayService _trayService;
    private readonly INotificationService _notificationService;
    private readonly ISystemResumeService _systemResumeService;
    private readonly IAppShellDialogService _dialogService;
    private readonly DispatcherTimer _dueTimer;
    private readonly DispatcherTimer _backupTimer;
    private bool _allowClose;
    private bool _initialized;
    private bool _closeConfirmationInProgress;
    private bool _resumeRefreshScheduled;
    private readonly TimeProvider _clock;
    private (DateOnly Day, string Key)? _lastNotification;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _refreshRunning;
    private bool _refreshPending;
    private bool _backupPending;
    private bool _reloadPending;
    private bool _disposed;
    private WindowState _restoreState;

    public DesktopAppRuntimeController(
        IClassicDesktopStyleApplicationLifetime desktopLifetime,
        MainWindow mainWindow,
        MainWindowViewModel shell,
        ITrayService trayService,
        INotificationService notificationService,
        ISystemResumeService systemResumeService,
        IAppShellDialogService dialogService,
        TimeProvider? clock = null)
    {
        _desktopLifetime = desktopLifetime;
        _mainWindow = mainWindow;
        _shell = shell;
        _trayService = trayService;
        _notificationService = notificationService;
        _systemResumeService = systemResumeService;
        _dialogService = dialogService;
        _clock = clock ?? TimeProvider.System;
        _restoreState = mainWindow.WindowState;
        _dueTimer = new DispatcherTimer { Interval = DueCheckInterval };
        _backupTimer = new DispatcherTimer { Interval = BackupCheckInterval };
        _dueTimer.Tick += OnDueTimerTick;
        _backupTimer.Tick += OnBackupTimerTick;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized || _disposed)
        {
            return;
        }

        _initialized = true;
        _mainWindow.Closing += OnMainWindowClosing;
        _mainWindow.PropertyChanged += OnWindowPropertyChanged;
        _shell.BackgroundRefreshRequested += OnShellBackgroundRefreshRequested;
        _systemResumeService.Resumed += OnSystemResumed;
        try
        {
            await _systemResumeService.InitializeAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _shell.ShellStatus = DesktopLocalization.Localizer.GetString("AppShell.Background.ResumeUnavailable");
        }
        if (_disposed) return;
        try
        {
            await _trayService.InitializeAsync(
                new TrayServiceConfiguration(
                    _shell.BuildBackgroundSnapshot().ToolTipText,
                    OpenTrayActionsAsync,
                    ShowMainWindowAsync,
                    ShowDashboardAsync,
                    ExitApplicationAsync),
                cancellationToken);
            _shell.IsMinimizeToTrayAvailable = _trayService.IsSupported;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _shell.IsMinimizeToTrayAvailable = false;
        }
        if (_disposed) return;
        if (!_shell.IsMinimizeToTrayAvailable)
            _shell.ShellStatus = DesktopLocalization.Localizer.GetString("AppShell.Background.TrayUnavailable");

        if (!DesktopBackgroundRuntimePolicy.CanHideOnLaunch(_shell.IsMinimizeToTrayAvailable, _shell.ShouldHideOnLaunch())
            || !string.IsNullOrEmpty(_shell.LoadError))
        {
            ActivateWindow(_mainWindow);
        }

        _dueTimer.Start();
        _backupTimer.Start();

        // The shell already loaded at startup. Do not reset focus or hide an early activation.
        DispatcherTimer.RunOnce(() => _ = RefreshBackgroundStateAsync(runAutomaticBackup: true, reloadData: false),
            InitialBackgroundDelay);
    }

    public Task RequestExitAsync()
    {
        return Dispatcher.UIThread.CheckAccess() ? ExitApplicationCoreAsync() : ExitApplicationAsync();
    }

    public Task RequestMinimizeToTrayAsync()
    {
        if (!_shell.IsMinimizeToTrayAvailable)
        {
            return Task.CompletedTask;
        }

        return Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!_disposed && !ActivateExistingDialog()) HideMainWindow();
        }).GetTask();
    }

    public Task RequestOpenTrayActionsAsync() => OpenTrayActionsAsync();

    public Task RequestShowMainWindowAsync() => ShowMainWindowAsync();

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
        _dueTimer.Stop();
        _backupTimer.Stop();
        _mainWindow.Closing -= OnMainWindowClosing;
        _mainWindow.PropertyChanged -= OnWindowPropertyChanged;
        _shell.BackgroundRefreshRequested -= OnShellBackgroundRefreshRequested;
        _systemResumeService.Resumed -= OnSystemResumed;
        await _trayService.DisposeAsync();
        await _systemResumeService.DisposeAsync();
    }

    private async void OnDueTimerTick(object? sender, EventArgs e)
    {
        await RefreshBackgroundStateAsync(runAutomaticBackup: false);
    }

    private async void OnBackupTimerTick(object? sender, EventArgs e)
    {
        await RefreshBackgroundStateAsync(runAutomaticBackup: true);
    }

    private void OnShellBackgroundRefreshRequested()
    {
        Dispatcher.UIThread.Post(async () =>
        {
            await RefreshBackgroundStateAsync(runAutomaticBackup: false, reloadData: false);
        }, DispatcherPriority.Background);
    }

    private void OnSystemResumed(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || _resumeRefreshScheduled)
            {
                return;
            }

            _resumeRefreshScheduled = true;
            DispatcherTimer.RunOnce(async () =>
            {
                _resumeRefreshScheduled = false;
                await RefreshBackgroundStateAsync(runAutomaticBackup: true);
            }, ResumeBackgroundDelay);
        }, DispatcherPriority.Background);
    }

    private void OnMainWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.Cancel) return;
        if (!_allowClose && e.CloseReason == WindowCloseReason.WindowClosing && ActivateExistingDialog())
        {
            e.Cancel = true;
            return;
        }
        if (_shell.BlockActionDuringWrite())
        {
            e.Cancel = true;
            return;
        }
        if (_allowClose)
        {
            return;
        }

        if (_shell.IsMinimizeToTrayAvailable && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            HideMainWindow();
            return;
        }

        if (_closeConfirmationInProgress)
        {
            e.Cancel = true;
            return;
        }

        if (!_shell.HasPendingEdits)
        {
            return;
        }

        e.Cancel = true;
        _ = ConfirmAndCloseMainWindowAsync();
    }

    internal async Task RefreshBackgroundStateAsync(bool runAutomaticBackup, bool reloadData = true)
    {
        if (_disposed) return;
        // Timer, resume and post-save requests share one UI-thread pump. Coalesce
        // bursts, retaining a pending backup even if the last request is only a save.
        _refreshPending = true;
        _backupPending |= runAutomaticBackup;
        _reloadPending |= reloadData;
        if (_refreshRunning) return;

        _refreshRunning = true;
        try
        {
            while (!_disposed && _refreshPending)
            {
                var backup = _backupPending;
                var reload = _reloadPending;
                _refreshPending = _backupPending = _reloadPending = false;
                try
                {
                    await RefreshOnceAsync(backup, reload, _lifetime.Token);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    if (!_disposed)
                        _shell.ShellStatus = DesktopLocalization.Localizer.GetString("AppShell.Background.RefreshFailed");
                }
            }
        }
        finally
        {
            _refreshRunning = false;
        }
    }

    private async Task RefreshOnceAsync(bool runAutomaticBackup, bool reloadData, CancellationToken token)
    {
        var hasPendingEdits = _shell.HasPendingEdits || FindDialog() is not null;
        if (reloadData && DesktopBackgroundRuntimePolicy.CanReloadInBackground(hasPendingEdits))
        {
            _shell.ReloadForBackgroundMonitoring();
        }

        // Never back up a suspended session or notify about outdated records.
        if (!string.IsNullOrEmpty(_shell.LoadError)) return;

        if (_shell.IsMinimizeToTrayAvailable)
        {
            try
            {
                await _trayService.UpdateToolTipAsync(_shell.BuildBackgroundSnapshot().ToolTipText, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (_disposed) return;
                _shell.IsMinimizeToTrayAvailable = false;
                _shell.ShellStatus = DesktopLocalization.Localizer.GetString("AppShell.Background.TrayUnavailable");
                if (!_mainWindow.IsVisible) ActivateWindow(_mainWindow);
            }
        }

        token.ThrowIfCancellationRequested();
        if (DesktopBackgroundRuntimePolicy.CanRunAutomaticBackup(runAutomaticBackup, _shell.HasPendingEdits))
        {
            var result = await _shell.RunAutomaticBackupCheckAsync(token);
            token.ThrowIfCancellationRequested();
            if (DesktopBackgroundRuntimePolicy.CanShowAutomaticBackupNotification(!_mainWindow.IsVisible, result.Created, result.IsError))
            {
                await _notificationService.ShowAsync(DesktopLocalization.Localizer.GetString("Notification.AutoBackupTitle"), result.Message, token);
            }
        }

        token.ThrowIfCancellationRequested();
        if (_shell.HasPendingEdits || _refreshPending) return;
        var background = _shell.BuildBackgroundSnapshot();
        var day = DateOnly.FromDateTime(_clock.GetLocalNow().Date);
        var key = background.NotificationKey;
        if (!DesktopBackgroundRuntimePolicy.CanShowDueNotification(background.HasNotification, key, day, _lastNotification)
            || !_shell.IsDueNotificationNew(key, day))
            return;

        await _notificationService.ShowAsync(background.NotificationTitle, background.NotificationMessage, token);
        token.ThrowIfCancellationRequested();
        _lastNotification = (day, key);
        if (!_shell.HasPendingEdits && _shell.BuildBackgroundSnapshot().NotificationKey == key)
            await _shell.RememberDueNotificationAsync(key, day, token);
    }

    private void OnWindowPropertyChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty && _mainWindow.WindowState != WindowState.Minimized)
            _restoreState = _mainWindow.WindowState;
    }

    private Window? FindDialog()
    {
        // A tray action window can be unowned when the shell is hidden.
        Window current = _desktopLifetime.Windows.OfType<TrayActionsWindow>()
            .FirstOrDefault(window => window.IsVisible) ?? (Window)_mainWindow;
        while (current.OwnedWindows.LastOrDefault(window => window.IsVisible && window.IsDialog) is { } child)
            current = child;
        return ReferenceEquals(current, _mainWindow) ? null : current;
    }

    private bool ActivateExistingDialog()
    {
        if (FindDialog() is not { } dialog) return false;
        ActivateWindow(dialog);
        return true;
    }

    private void ActivateWindow(Window window)
    {
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = ReferenceEquals(window, _mainWindow) ? _restoreState : WindowState.Normal;
        window.Activate();
    }

    private Task ShowMainWindowAsync() => ActivateShellAsync();

    private Task ShowDashboardAsync() => ActivateShellAsync(_shell.ShowDashboardFromTray);

    private Task ShowUpcomingOverviewAsync() => ActivateShellAsync(() =>
    {
        _shell.SelectedVehicleTabIndex = DesktopTabIndexes.UpcomingOverview;
        _shell.RequestWorkspaceFocus(DesktopFocusTarget.UpcomingOverviewSearch);
    });

    private Task ShowOverdueOverviewAsync() => ActivateShellAsync(() =>
    {
        _shell.SelectedVehicleTabIndex = DesktopTabIndexes.OverdueOverview;
        _shell.RequestWorkspaceFocus(DesktopFocusTarget.OverdueOverviewSearch);
    });

    private Task ActivateShellAsync(Action? action = null) =>
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_disposed || ActivateExistingDialog()) return;
            ActivateWindow(_mainWindow);
            if (action is not null) action();
            else if (_mainWindow.FocusManager?.GetFocusedElement() is not Control { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } focused
                     || ReferenceEquals(focused, _mainWindow))
                _shell.RequestWorkspaceFocus(DesktopFocusTarget.VehicleList);
        }).GetTask();

    private async Task ExecuteShellQuickActionAsync(Func<Task> executeAsync)
    {
        if (_disposed || ActivateExistingDialog()) return;
        ActivateWindow(_mainWindow);
        await executeAsync();
    }

    private async Task OpenTrayActionsAsync()
    {
        if (_disposed || ActivateExistingDialog()) return;
        var action = await _dialogService
            .ShowTrayActionsAsync(_mainWindow.IsVisible ? _mainWindow : null, _shell.BuildTrayActionsDialogModel())
            .ConfigureAwait(true);

        if (_disposed) return;
        switch (action)
        {
            case TrayActionsDialogAction.ShowMainWindow:
                await ShowMainWindowAsync().ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ShowDashboard:
                await ShowDashboardAsync().ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenBackgroundStatus:
                await ExecuteShellQuickActionAsync(() => _shell.OpenBackgroundNotificationAsync()).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ShowUpcomingOverview:
                await ShowUpcomingOverviewAsync().ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ShowOverdueOverview:
                await ShowOverdueOverviewAsync().ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenNearestTechnical:
                await ExecuteShellQuickActionAsync(() => _shell.OpenNearestTechnicalCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenNearestGreenCard:
                await ExecuteShellQuickActionAsync(() => _shell.OpenNearestGreenCardCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenNearestReminder:
                await ExecuteShellQuickActionAsync(() => _shell.OpenNearestReminderCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenNearestMaintenance:
                await ExecuteShellQuickActionAsync(() => _shell.OpenNearestMaintenanceCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenNearestRecord:
                await ExecuteShellQuickActionAsync(() => _shell.OpenNearestRecordCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ReviewTechnical:
                await ExecuteShellQuickActionAsync(() => _shell.ReviewTechnicalCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ReviewGreenCards:
                await ExecuteShellQuickActionAsync(() => _shell.ReviewGreenCardsCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ReviewReminders:
                await ExecuteShellQuickActionAsync(() => _shell.ReviewRemindersCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ReviewMaintenance:
                await ExecuteShellQuickActionAsync(() => _shell.ReviewMaintenanceCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ReviewRecords:
                await ExecuteShellQuickActionAsync(() => _shell.ReviewRecordsCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenPrintableReport:
                await ExecuteShellQuickActionAsync(() => _shell.AppShellController.OpenPrintableReportAsync(_shell)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ExportBackup:
                await ExecuteShellQuickActionAsync(() => _shell.AppShellController.ExportBackupAsync(_mainWindow, _shell)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ImportBackup:
                await ExecuteShellQuickActionAsync(() => _shell.AppShellController.ImportBackupAsync(_mainWindow, _shell)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.CreateAutomaticBackupNow:
                await ExecuteShellQuickActionAsync(() => _shell.CreateAutomaticBackupNowAsync()).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenAutomaticBackupFolder:
                await ExecuteShellQuickActionAsync(() => _shell.OpenAutomaticBackupFolderAsync()).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenSettings:
                await ExecuteShellQuickActionAsync(() => _shell.AppShellController.OpenSettingsAsync(_mainWindow, _shell)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ExportCalendar:
                await ExecuteShellQuickActionAsync(() => _shell.ExportCalendarCommand.ExecuteAsync(null)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ReloadData:
                await ExecuteShellQuickActionAsync(() =>
                {
                    _shell.ReloadCommand.Execute(null);
                    return Task.CompletedTask;
                }).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenDataFolder:
                await ExecuteShellQuickActionAsync(() => _shell.OpenDataFolderAsync()).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.OpenAbout:
                await ExecuteShellQuickActionAsync(() => _shell.AppShellController.OpenAboutAsync(_mainWindow, _shell)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ThankAuthor:
                await ExecuteShellQuickActionAsync(() => _shell.AppShellController.OpenAuthorSupportAsync(_shell)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.ReportFeedback:
                await ExecuteShellQuickActionAsync(() => _shell.AppShellController.OpenFeedbackIssueAsync(_shell)).ConfigureAwait(true);
                break;
            case TrayActionsDialogAction.CheckForUpdates:
                var shouldExit = false;
                await ExecuteShellQuickActionAsync(async () =>
                {
                    shouldExit = await _shell.AppShellController.CheckForUpdatesAsync(_mainWindow, _shell).ConfigureAwait(true);
                }).ConfigureAwait(true);
                if (shouldExit)
                {
                    await RequestExitAsync().ConfigureAwait(true);
                }

                break;
            case TrayActionsDialogAction.ExitApplication:
                await ExitApplicationAsync().ConfigureAwait(true);
                break;
        }
    }

    private Task ExitApplicationAsync()
    {
        var completion = new TaskCompletionSource();
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                await ExitApplicationCoreAsync().ConfigureAwait(true);
                completion.SetResult();
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });

        return completion.Task;
    }

    private void HideMainWindow()
    {
        _mainWindow.Hide();
    }

    private async Task ConfirmAndCloseMainWindowAsync()
    {
        if (_shell.BlockActionDuringWrite()) return;
        _closeConfirmationInProgress = true;
        try
        {
            var confirmed = await _dialogService
                .ConfirmDiscardPendingChangesAsync(_mainWindow, _shell.GetPendingEditLabel(), DesktopLocalization.Localizer.GetString("PendingEdits.Action.ExitApplication"))
                .ConfigureAwait(true);
            if (!confirmed)
            {
                _shell.RequestWorkspaceFocus(_shell.GetPendingEditFocusTarget());
                return;
            }

            if (_shell.BlockActionDuringWrite()) return;
            _shell.DiscardPendingEdits();
            ShutdownApplication();
        }
        finally
        {
            _closeConfirmationInProgress = false;
        }
    }

    private async Task ExitApplicationCoreAsync()
    {
        if (_disposed || _allowClose || _closeConfirmationInProgress || ActivateExistingDialog()) return;
        if (_shell.BlockActionDuringWrite()) return;
        if (_shell.HasPendingEdits)
        {
            ActivateWindow(_mainWindow);
            await ConfirmAndCloseMainWindowAsync();
            return;
        }

        ShutdownApplication();
    }

    private void ShutdownApplication()
    {
        _allowClose = true;
        // A window that has never been shown does not belong to lifetime.Windows.
        // Otherwise OnMainWindowClose already takes care of ending the lifetime.
        if (_desktopLifetime.Windows.Contains(_mainWindow))
        {
            _mainWindow.Close();
            if (_mainWindow.IsVisible) _allowClose = false;
        }
        else
            _desktopLifetime.Shutdown();
    }
}
