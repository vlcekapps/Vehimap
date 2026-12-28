// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Vehimap.Desktop.ViewModels;

namespace Vehimap.Desktop.Views;

public partial class MaintenanceCompletionWindow : Window
{
    private readonly EditorDialogLifecycle<MaintenanceCompletionDialogViewModel> _lifecycle;

    public MaintenanceCompletionWindow()
    {
        AvaloniaXamlLoader.Load(this);
        _lifecycle = EditorDialogFocusHelpers.CreateLifecycle<MaintenanceCompletionDialogViewModel>(this,
            "MaintenanceCompletionDateBox", "CancelMaintenanceCompletionButton",
            vm => vm.SaveCommand, vm => vm.CancelCommand, vm => vm.IsEditing,
            (vm, handler) => vm.FocusRequested += handler, (vm, handler) => vm.FocusRequested -= handler,
            target => target switch
            {
                DesktopFocusTarget.MaintenanceCompletionDate => "MaintenanceCompletionDateBox",
                DesktopFocusTarget.MaintenanceCompletionOdometer => "MaintenanceCompletionOdometerBox",
                DesktopFocusTarget.MaintenanceCompletionCost => "MaintenanceCompletionHistoryCostBox",
                _ => null
            });
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e) => await _lifecycle.SaveAndCloseIfValidAsync();
    private void OnCancelClick(object? sender, RoutedEventArgs e) => _lifecycle.CancelAndClose();
}
