// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;

namespace Vehimap.Desktop.Views;

public partial class ConfirmationWindow : Window
{
    public ConfirmationWindow()
    {
        AvaloniaXamlLoader.Load(this);
        KeyboardAccessibilityHelper.RegisterWindow(this);
        AddHandler(InputElement.KeyDownEvent, OnConfirmationKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            var message = this.FindControl<TextBox>("MessageBox")!;
            var notice = DataContext as ConfirmationDialogViewModel;
            if (notice is { RequiresDecision: false })
            {
                AutomationProperties.SetHelpText(this, DesktopLocalization.GetString("Recovery.NoticeHelp"));
                AutomationProperties.SetName(message, notice.NoticeMessageName ?? DesktopLocalization.GetString("Recovery.NoticeMessage"));
            }
            Dispatcher.UIThread.Post(() =>
            {
                if (!IsVisible) return;
                if (notice is { RequiresDecision: false })
                {
                    message.Focus(NavigationMethod.Tab);
                    message.CaretIndex = 0;
                }
                else this.FindControl<Button>("CancelButton")?.Focus(NavigationMethod.Tab);
            });
        };
    }

    private void OnConfirmClick(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private void OnConfirmationKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        e.Handled = true;
        Close(false);
    }
}
