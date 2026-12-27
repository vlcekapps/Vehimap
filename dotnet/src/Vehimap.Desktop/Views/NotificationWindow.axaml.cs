// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Vehimap.Desktop.Views;

public partial class NotificationWindow : Window
{
    private const int ScreenMargin = 18;

    public NotificationWindow()
    {
        AvaloniaXamlLoader.Load(this);
        KeyboardAccessibilityHelper.RegisterWindow(this);
        AddHandler(InputElement.KeyDownEvent, OnNotificationKeyDown, RoutingStrategies.Tunnel);
    }

    public NotificationWindow(string notificationTitle, string notificationMessage)
        : this()
    {
        Title = notificationTitle;
        var titleBlock = this.FindControl<TextBlock>("NotificationTitleTextBlock")!;
        titleBlock.Text = notificationTitle;
        AutomationProperties.SetName(titleBlock, notificationTitle);
        this.FindControl<TextBlock>("NotificationMessageTextBlock")!.Text = notificationMessage;
        Opened += OnNotificationOpened;
    }

    private void OnNotificationOpened(object? sender, EventArgs e)
    {
        PositionNearScreenEdge();
        DispatcherTimer.RunOnce(() => { if (IsVisible) Close(); }, TimeSpan.FromSeconds(8));
    }

    private void PositionNearScreenEdge()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        Position = CalculatePosition(screen.WorkingArea, ClientSize, screen.Scaling);
    }

    internal static PixelPoint CalculatePosition(PixelRect area, Size clientSize, double scaling) =>
        new(area.X + Math.Max(0, area.Width - (int)Math.Ceiling((clientSize.Width + ScreenMargin) * scaling)),
            area.Y + Math.Max(0, area.Height - (int)Math.Ceiling((clientSize.Height + ScreenMargin) * scaling)));

    private void OnNotificationKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        e.Handled = true;
        Close();
    }
}
