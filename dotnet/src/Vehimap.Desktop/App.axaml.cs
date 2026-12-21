// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Vehimap.Application.Models;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.ViewModels;
using Vehimap.Platform;
using Vehimap.Desktop.Views;

namespace Vehimap.Desktop;

public partial class App : Avalonia.Application
{
    private static DesktopSingleInstanceCoordinator? SingleInstanceCoordinator;
    private DesktopAppRuntimeController? _runtimeController;

    internal static void SetSingleInstanceCoordinator(DesktopSingleInstanceCoordinator? coordinator)
    {
        SingleInstanceCoordinator = coordinator;
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        InitializeDesktopColors();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        MainWindow? mainWindowToShow = null;
        var showMainWindowOnStartup = true;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var buildInfoProvider = new AssemblyAppBuildInfoProvider(() => DesktopLocalization.Localizer);
            var mainWindowViewModel = new MainWindowViewModel();
            var supportedSettings = mainWindowViewModel.GetSupportedSettingsSnapshot();
            showMainWindowOnStartup = !supportedSettings.HideOnLaunch;
            DesktopLocalization.Configure(new AppCulturePreferences(
                supportedSettings.Language,
                supportedSettings.ThousandsSeparator,
                supportedSettings.DecimalSeparator));
            var mainWindow = new MainWindow
            {
                DataContext = mainWindowViewModel
            };
            var notificationService = new DesktopNotificationService(buildInfoProvider);
            notificationService.BindHostWindow(mainWindow);

            desktop.MainWindow = mainWindow;
            var dialogService = new AvaloniaAppShellDialogService();
            _runtimeController = new DesktopAppRuntimeController(
                desktop,
                mainWindow,
                mainWindowViewModel,
                new AvaloniaTrayService(buildInfoProvider),
                notificationService,
                new SystemEventsResumeService(),
                dialogService);
            mainWindow.ExitApplicationRequested = _runtimeController.RequestExitAsync;
            mainWindow.MinimizeToTrayRequested = _runtimeController.RequestMinimizeToTrayAsync;
            mainWindow.OpenTrayActionsRequested = _runtimeController.RequestOpenTrayActionsAsync;
            SingleInstanceCoordinator?.SetActivationHandler(_runtimeController.RequestShowMainWindowAsync);
            desktop.Exit += OnDesktopExit;
            _ = _runtimeController.InitializeAsync();
            mainWindowToShow = mainWindow;
        }

        base.OnFrameworkInitializationCompleted();

        if (showMainWindowOnStartup && mainWindowToShow is not null)
        {
            Dispatcher.UIThread.Post(
                () => ShowMainWindowOnStartup(mainWindowToShow),
                DispatcherPriority.Loaded);
        }
    }

    private static void ShowMainWindowOnStartup(MainWindow mainWindow)
    {
        if (!mainWindow.IsVisible)
        {
            mainWindow.Show();
        }

        mainWindow.Activate();
    }

    private async void OnDesktopExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        if (_runtimeController is not null)
        {
            await _runtimeController.DisposeAsync().ConfigureAwait(false);
            _runtimeController = null;
        }

        SingleInstanceCoordinator?.ClearActivationHandler();
        SingleInstanceCoordinator?.Dispose();
        SingleInstanceCoordinator = null;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit -= OnDesktopExit;
        }
    }
}
