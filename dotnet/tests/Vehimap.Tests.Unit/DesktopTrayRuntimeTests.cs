// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.Views;
using Vehimap.Platform;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Tray_startup_and_early_activation_never_lose_the_working_window(bool supported, bool throws)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await session.Dispatch(async () =>
        {
            var data = BuildBaseDataSet();
            data.Settings.SetValue("app", "hide_on_launch", "1");
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var vm = CreateViewModel(root, new MutableStubLegacyDataStore(data, cloneOnLoad: true));
            var window = new MainWindow { DataContext = vm };
            using var lifetime = new ClassicDesktopStyleApplicationLifetime { MainWindow = window };
            var tray = new TestTray(supported, throws);
            var runtime = new DesktopAppRuntimeController(lifetime, window, vm, tray, new NoOpNotificationService(),
                new NoOpSystemResumeService(), new AvaloniaAppShellDialogService());
            try
            {
                await runtime.InitializeAsync();
                Assert.Equal(!supported, window.IsVisible);
                Assert.Equal(supported, vm.IsMinimizeToTrayAvailable);
                await runtime.RequestShowMainWindowAsync();
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.True(window.IsVisible);
                Assert.Equal(WindowState.Maximized, window.WindowState);
                var search = window.FindControl<TextBox>("VehicleSearchBox")!;
                Assert.True(search.Focus(NavigationMethod.Tab));
                await runtime.RequestShowMainWindowAsync();
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.True(search.IsFocused);
                if (!supported) return true;

                // Allow the delayed startup refresh to run after an explicit activation.
                await Task.Delay(TimeSpan.FromSeconds(1.8), timeout.Token);
                Assert.True(window.IsVisible);
                Assert.True(search.IsFocused);
                var tab = vm.SelectedVehicleTabIndex;
                var workspace = new Window();
                var field = new TextBox { Text = "draft" };
                var editor = new Window { Content = field };
                var workspaceClosed = workspace.ShowDialog(window);
                var editorClosed = editor.ShowDialog(workspace);
                Assert.True(field.Focus(NavigationMethod.Tab));
                await runtime.RequestShowMainWindowAsync();
                await tray.Configuration!.ShowDashboardAsync();
                await runtime.RequestMinimizeToTrayAsync();
                await runtime.RequestExitAsync();
                Assert.True(editor.IsVisible && window.IsVisible);
                Assert.True(field.IsFocused);
                Assert.Equal(tab, vm.SelectedVehicleTabIndex);
                editor.Close();
                await editorClosed;
                workspace.Close();
                await workspaceClosed;

                await runtime.RequestMinimizeToTrayAsync();
                Assert.False(window.IsVisible);
                tray.FailUpdate = true;
                await runtime.RefreshBackgroundStateAsync(false, reloadData: false);
                Assert.True(window.IsVisible);
                Assert.False(vm.IsMinimizeToTrayAvailable);
                Assert.DoesNotContain("private error", vm.ShellStatus);
                return true;
            }
            finally
            {
                await runtime.DisposeAsync();
                window.Close();
            }
        }, timeout.Token);
    }

    [Fact]
    public async Task Background_delivery_retries_after_failure_coalesces_events_and_rechecks_after_midnight()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await session.Dispatch(async () =>
        {
            var data = BuildBaseDataSet();
            data.Vehicles[0] = data.Vehicles[0] with { NextTk = "01.01.2020" };
            var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var vm = CreateViewModel(root, store);
            var window = new MainWindow { DataContext = vm };
            using var lifetime = new ClassicDesktopStyleApplicationLifetime { MainWindow = window };
            var clock = new NotificationClock();
            var notifications = new TestNotifications();
            var runtime = new DesktopAppRuntimeController(lifetime, window, vm, new TestTray(true, false), notifications,
                new NoOpSystemResumeService(), new AvaloniaAppShellDialogService(), clock);
            Task Check() => runtime.RefreshBackgroundStateAsync(false, reloadData: false);
            string LastDay() => store.CurrentDataSet.Settings.GetValue("notifications", "last_desktop_alert_day");
            try
            {
                await runtime.InitializeAsync();
                Assert.True(window.IsVisible);
                await Check();
                Assert.Equal(1, notifications.Attempts);
                Assert.Equal("", LastDay());
                Assert.DoesNotContain("private error", vm.ShellStatus);

                var pending = Check();
                Assert.False(pending.IsCompleted);
                await Check();
                Assert.Equal(2, notifications.Attempts);
                notifications.Delivered.SetResult();
                await pending;
                await Check();
                Assert.Equal(2, notifications.Attempts);
                Assert.Equal("20261231", LastDay());
                clock.Now = clock.Now.AddMinutes(2);
                await Check();
                await Check();
                Assert.Equal(3, notifications.Attempts);
                Assert.Equal("20270101", LastDay());
                await runtime.DisposeAsync();
                clock.Now = clock.Now.AddDays(1);
                await Check();
                Assert.Equal(3, notifications.Attempts);
                return true;
            }
            finally
            {
                await runtime.DisposeAsync();
                window.Close();
            }
        }, timeout.Token);
    }

    [Fact]
    public async Task Inline_notification_exposes_its_message_without_activating_the_window()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        await session.Dispatch(() =>
        {
            var notification = new NotificationWindow("Title", "Review insurance");
            var message = notification.FindControl<TextBlock>("NotificationMessageTextBlock")!;
            Assert.False(notification.ShowActivated);
            Assert.Equal(message.Text, AutomationProperties.GetName(message));
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(message));
            notification.Close();
            return true;
        }, CancellationToken.None);
    }

    private sealed class NotificationClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 31, 23, 59, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class TestNotifications : INotificationService
    {
        public int Attempts { get; private set; }
        public TaskCompletionSource Delivered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task ShowAsync(string title, string message, CancellationToken cancellationToken = default) =>
            ++Attempts == 1 ? Task.FromException(new IOException("private error")) : Delivered.Task.WaitAsync(cancellationToken);
    }

    private sealed class TestTray(bool supported, bool throws) : ITrayService
    {
        public bool IsSupported => supported;
        public bool FailUpdate { get; set; }
        public TrayServiceConfiguration? Configuration { get; private set; }

        public Task InitializeAsync(TrayServiceConfiguration configuration, CancellationToken cancellationToken = default)
        {
            Configuration = configuration;
            return throws ? Task.FromException(new IOException("private error")) : Task.CompletedTask;
        }

        public Task UpdateToolTipAsync(string toolTipText, CancellationToken cancellationToken = default) =>
            FailUpdate ? Task.FromException(new IOException("private error")) : Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
