// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vehimap.Application.Abstractions;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Initial_focus_keeps_early_menu_navigation_but_defaults_to_vehicles(bool useMenu)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var vm = CreateViewModel(root, new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true));
            var window = new MainWindow { DataContext = vm };
            window.Show();
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var menu = window.FindControl<MenuItem>("FileMenuRoot")!;
                var search = window.FindControl<TextBox>("VehicleSearchBox")!;
                if (useMenu)
                {
                    Assert.True(search.Focus(NavigationMethod.Tab));
                    SendChord(window, PhysicalKey.F10, RawInputModifiers.None);
                    Assert.True(menu.IsFocused);
                }

                // Run past the delayed startup focus attempt.
                await Task.Delay(350, timeout.Token);
                if (useMenu)
                {
                    Assert.True(menu.IsFocused, $"Lost menu focus to {window.FocusManager?.GetFocusedElement()}");
                    SendChord(window, PhysicalKey.F10, RawInputModifiers.None);
                    Assert.True(search.IsFocused);
                }
                else
                {
                    Assert.True(window.FindControl<ListBox>("VehicleListBox")!.IsFocused);
                }
            }
            finally { window.Close(); }
            return true;
        }, timeout.Token);
    }

    [Theory]
    [InlineData(1, -398, 922)]
    [InlineData(1.25, -498, 882)]
    [InlineData(2, -796, 764)]
    [InlineData(4, -1592, 448)]
    public void Notification_position_uses_screen_pixels_and_scaled_margins(double scaling, int x, int y)
    {
        var area = new PixelRect(-1920, -40, 1920, 1120);
        Assert.Equal(new PixelPoint(x, y), NotificationWindow.CalculatePosition(area, new Size(380, 140), scaling));
        Assert.Equal(area.Position, NotificationWindow.CalculatePosition(area, new Size(2200, 1500), scaling));
    }

    [Fact]
    public async Task Desktop_contrast_tracks_light_dark_and_high_contrast_without_reopening()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var app = Assert.IsType<Desktop.App>(Avalonia.Application.Current);
            var tab = new RadioButton { Classes = { "tab-header" }, Content = "History" };
            var window = new Window { Content = tab };
            var notification = new NotificationWindow();
            notification.Show();
            window.Show();
            try
            {
                Assert.True(tab.Focus(NavigationMethod.Tab));
                var message = notification.FindControl<TextBlock>("NotificationMessageTextBlock")!;
                var surface = message.GetVisualAncestors().OfType<Border>().First();
                foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
                {
                    app.RequestedThemeVariant = theme;
                    foreach (var highContrast in new[] { false, true, false })
                    {
                        app.ApplyDesktopColors(highContrast);
                        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                        Assert.True(tab.IsFocused);
                        Assert.Equal(new Thickness(4), tab.BorderThickness);
                        AssertContrast(message.Foreground, surface.Background, highContrast ? 21 : 4.5);
                        Assert.Equal(theme == ThemeVariant.Light ? Colors.Black : Colors.White,
                            Assert.IsAssignableFrom<ISolidColorBrush>(message.Foreground).Color);
                        foreach (var selected in new[] { false, true })
                        {
                            tab.IsChecked = selected;
                            AssertContrast(tab.Foreground, tab.Background, highContrast ? 21 : 4.5);
                            AssertContrast(tab.BorderBrush, tab.Background, 3);
                        }
                    }
                }
            }
            finally
            {
                window.Close();
                notification.Close();
            }
            return true;
        }, timeout.Token);
    }

    private static void AssertContrast(IBrush? foreground, IBrush? background, double minimum)
    {
        static double Linear(byte value)
        {
            var channel = value / 255d;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }

        static double Luminance(IBrush? brush)
        {
            var solid = Assert.IsAssignableFrom<ISolidColorBrush>(brush);
            var color = solid.Color;
            Assert.Equal(1d, solid.Opacity);
            Assert.Equal(byte.MaxValue, color.A);
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }

        var a = Luminance(foreground);
        var b = Luminance(background);
        var ratio = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        Assert.True(ratio >= minimum, $"{foreground} on {background}: {ratio:F2}, expected at least {minimum}.");
    }

    [Fact]
    public async Task Reduced_viewport_tray_actions_scroll_long_status_and_keep_close_available()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var vm = TrayActionsDialogViewModel.CreateDefault();
            var window = new TrayActionsWindow
            {
                Width = 440,
                Height = 220,
                DataContext = vm with
                {
                    CanOpenBackgroundStatus = true,
                    BackgroundStatus = string.Join(" ", Enumerable.Repeat(vm.BackgroundStatus, 12))
                }
            };
            window.Show();
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var button = window.FindControl<Button>("ShowMainWindowTrayActionButton")!;
                Assert.True(button.IsFocused);
                var viewport = button.GetVisualAncestors().OfType<ScrollViewer>().First();
                var close = window.FindControl<Button>("CloseTrayActionsButton")!;
                Assert.True(viewport.Bounds.Height > button.Bounds.Height);
                Assert.True(viewport.Offset.Y > 0);
                Assert.True(close.TranslatePoint(default, window)!.Value.Y + close.Bounds.Height <= window.Height);
                SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                Assert.True(window.FindControl<Button>("OpenBackgroundStatusTrayActionButton")!.IsFocused);
                Assert.True(window.FindControl<Button>("ExitTrayActionButton")!.Focus(NavigationMethod.Tab));
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.True(viewport.Offset.Y + viewport.Viewport.Height >= viewport.Extent.Height - 1);
                SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
                Assert.True(close.IsFocused);
                SendChord(window, PhysicalKey.Escape, RawInputModifiers.None);
                Assert.False(window.IsVisible);
                Assert.Equal(TrayActionsDialogAction.None, window.Result);
            }
            finally
            {
                if (window.IsVisible)
                {
                    window.Close();
                }
            }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task Reduced_viewport_keeps_shell_navigation_visible_and_selected_vehicle_intact()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await session.Dispatch(async () =>
        {
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var vm = CreateViewModel(root, new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true));
            var window = new MainWindow { DataContext = vm, WindowState = WindowState.Normal };
            window.Show();
            try
            {
                var vehicles = window.FindControl<ListBox>("VehicleListBox")!;
                var selected = vehicles.SelectedItem;
                Assert.NotNull(selected);
                var viewport = window.FindControl<ScrollViewer>("ShellViewport")!;
                var pane = window.FindControl<Border>("WorkspacePane")!;
                async Task CheckFocus(string name)
                {
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    var control = window.FindControl<Control>(name)!;
                    Assert.True(control.IsFocused, name);
                    var host = name == "FileMenuRoot" ? (Control)window : viewport;
                    var point = control.TranslatePoint(default, host)!.Value;
                    Assert.True(point.Y >= -1 && point.Y + control.Bounds.Height <= host.Bounds.Height + 1,
                        $"{name} at {point}, size {control.Bounds.Size} is outside {host.Bounds}, offset {viewport.Offset}.");
                }

                foreach (var size in new[] { new Size(1536, 816), new Size(960, 500), new Size(480, 240), new Size(1280, 720), new Size(1400, 920) })
                {
                    window.Width = size.Width;
                    window.Height = size.Height;
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    Assert.Equal(size, window.ClientSize);
                    Assert.True(viewport.Bounds.Height > 80);
                    Assert.Equal(size.Width < 1000 ? 1 : 0, Grid.GetRow(pane));
                    Assert.True(vehicles.Bounds.Height > 100);
                    Assert.True(viewport.Extent.Width <= viewport.Viewport.Width + 1);
                    var search = window.FindControl<TextBox>("VehicleSearchBox")!;
                    Assert.True(search.Focus(NavigationMethod.Tab));
                    await CheckFocus("VehicleSearchBox");
                    Assert.True(vehicles.Focus(NavigationMethod.Tab));
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                    await CheckFocus("HideInactiveVehiclesCheckBox");
                    var row = vehicles.ContainerFromIndex(vehicles.SelectedIndex)!;
                    Assert.True(row.Focus(NavigationMethod.Directional));
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                    await CheckFocus("HideInactiveVehiclesCheckBox");
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
                    Assert.True(vehicles.IsKeyboardFocusWithin);
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
                    await CheckFocus("DetailTabButton");
                    var menu = window.FindControl<MenuItem>("AppMenuRoot")!;
                    var menuPosition = menu.TranslatePoint(default, window)!.Value;
                    Assert.True(menuPosition.Y >= 0 && menuPosition.X + menu.Bounds.Width <= size.Width);
                    SendChord(window, PhysicalKey.F10, RawInputModifiers.None);
                    await CheckFocus("FileMenuRoot");
                    SendChord(window, PhysicalKey.F10, RawInputModifiers.None);
                    await CheckFocus("DetailTabButton");
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                    Assert.True(vehicles.IsKeyboardFocusWithin);
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
                    await CheckFocus("OpenVehicleDetailWindowButton");
                    Assert.True(search.Focus(NavigationMethod.Tab));
                    await CheckFocus("VehicleSearchBox");
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                    await CheckFocus("VehicleStatusFilterBox");
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                    await CheckFocus("VehicleCategoryFilterBox");
                    SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                    Assert.True(window.FocusManager?.GetFocusedElement() is Control { IsFocused: true } previous
                        && previous is not MenuItem && previous.Name != "VehicleCategoryFilterBox",
                        $"Unexpected reverse tab target: {window.FocusManager?.GetFocusedElement()}");
                    Assert.True(search.Focus(NavigationMethod.Tab));
                    Assert.Same(selected, vehicles.SelectedItem);
                }
            }
            finally
            {
                window.Close();
            }
            return true;
        }, timeout.Token);
    }
}
