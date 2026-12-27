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
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var buildInfoProvider = new AssemblyAppBuildInfoProvider(() => DesktopLocalization.Localizer);
            var mainWindowViewModel = new MainWindowViewModel();
            var supportedSettings = mainWindowViewModel.GetSupportedSettingsSnapshot();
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

            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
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
            desktop.Exit += OnDesktopExit;
            // The classic lifetime shows an already assigned MainWindow before the
            // dispatcher starts. Wait until we know whether hiding is actually safe.
            Dispatcher.UIThread.Post(async () =>
            {
                if (_runtimeController is null) return;
                desktop.MainWindow = mainWindow;
                await _runtimeController.InitializeAsync();
                if (_runtimeController is not null)
                    SingleInstanceCoordinator?.SetActivationHandler(_runtimeController.RequestShowMainWindowAsync);
            }, DispatcherPriority.Loaded);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private async void OnDesktopExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        SingleInstanceCoordinator?.ClearActivationHandler();
        SingleInstanceCoordinator?.Dispose();
        SingleInstanceCoordinator = null;

        if (_runtimeController is { } controller)
        {
            _runtimeController = null;
            await controller.DisposeAsync();
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit -= OnDesktopExit;
        }
    }
}
