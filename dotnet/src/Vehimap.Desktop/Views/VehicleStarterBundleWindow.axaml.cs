// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Vehimap.Desktop.ViewModels;

namespace Vehimap.Desktop.Views;

public partial class VehicleStarterBundleWindow : Window
{
    private readonly EditorDialogLifecycle<VehicleStarterBundleDialogViewModel> _lifecycle;

    public VehicleStarterBundleWindow()
    {
        AvaloniaXamlLoader.Load(this);
        _lifecycle = EditorDialogFocusHelpers.CreateLifecycle<VehicleStarterBundleDialogViewModel>(this,
            "BundleItemsListBox", "CancelBundleButton",
            vm => vm.SaveCommand, vm => vm.CancelCommand, vm => vm.IsEditing,
            (vm, handler) => vm.FocusRequested += handler, (vm, handler) => vm.FocusRequested -= handler,
            target => target switch
            {
                DesktopFocusTarget.MaintenanceEditorTitle => "BundleMaintenanceTitleBox",
                DesktopFocusTarget.MaintenanceEditorIntervalDistance => "BundleMaintenanceIntervalDistanceBox",
                DesktopFocusTarget.MaintenanceEditorIntervalMonths => "BundleMaintenanceIntervalMonthsBox",
                DesktopFocusTarget.RecordEditorType => "BundleRecordTypeBox",
                DesktopFocusTarget.RecordEditorTitle => "BundleRecordTitleBox",
                DesktopFocusTarget.RecordEditorValidFrom => "BundleRecordValidFromBox",
                DesktopFocusTarget.RecordEditorValidTo => "BundleRecordValidToBox",
                DesktopFocusTarget.RecordEditorPrice => "BundleRecordPriceBox",
                DesktopFocusTarget.ReminderEditorTitle => "BundleReminderTitleBox",
                DesktopFocusTarget.ReminderEditorDueDate => "BundleReminderDueDateBox",
                DesktopFocusTarget.ReminderEditorDays => "BundleReminderDaysBox",
                _ => null
            });

        var messages = this.FindControl<ScrollViewer>("BundleMessagesScrollViewer")!;
        this.FindControl<TextBlock>("BundleStatusText")!.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty && e.NewValue is string { Length: > 0 })
                messages.ScrollToHome();
        };
        var list = this.FindControl<ListBox>("BundleItemsListBox")!;
        list.AddHandler(InputElement.KeyDownEvent, OnBundleItemsListKeyDown, RoutingStrategies.Tunnel);
        AddHandler(InputElement.KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        var layout = this.FindControl<Grid>("BundleLayout")!;
        var detail = this.FindControl<Border>("BundleDetail")!;
        var heading = this.FindControl<TextBlock>("BundleItemsHeading")!;
        var stacked = false;
        SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 790;
            heading.IsVisible = !narrow || e.NewSize.Height >= 540;
            if (stacked == narrow) return;
            stacked = narrow;
            layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "320,*");
            layout.RowDefinitions = new RowDefinitions(stacked ? "3*,2*" : "*");
            Grid.SetRow(detail, stacked ? 1 : 0);
            Grid.SetColumn(detail, stacked ? 0 : 1);
            detail.Margin = stacked ? new Thickness(0, 6, 0, 0) : new Thickness(16, 0, 0, 0);
            detail.Padding = new Thickness(stacked ? 4 : 14);
        };
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (KeyboardAccessibilityHelper.ShouldSkipGlobalShortcut(e) || Content is Control { IsEnabled: false })
            return;

        if (e.Key == Key.A && e.KeyModifiers is KeyModifiers.Control or (KeyModifiers.Control | KeyModifiers.Shift))
        {
            if (DataContext is not VehicleStarterBundleDialogViewModel viewModel)
            {
                return;
            }

            e.Handled = true;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                viewModel.ClearSelectionCommand.Execute(null);
            }
            else
            {
                viewModel.SelectAllCommand.Execute(null);
            }
        }
    }

    private static void OnBundleItemsListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space
            || e.KeyModifiers != KeyModifiers.None
            || e.Source is CheckBox
            || sender is not ListBox { SelectedItem: VehicleStarterBundleItemEditorViewModel item })
        {
            return;
        }

        item.IsSelected = !item.IsSelected;
        e.Handled = true;
    }

    private async void OnApplyClick(object? sender, RoutedEventArgs e) => await _lifecycle.SaveAndCloseIfValidAsync();
    private void OnCancelClick(object? sender, RoutedEventArgs e) => _lifecycle.CancelAndClose();
}
