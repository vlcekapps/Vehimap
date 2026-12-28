// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.ViewModels.Workspaces;
using Vehimap.Desktop.Views;

namespace Vehimap.Desktop.Views.Workspaces;

public partial class VehicleDetailWorkspaceView : WorkspaceViewBase<VehicleDetailWorkspaceViewModel>
{
    public VehicleDetailWorkspaceView()
    {
        AvaloniaXamlLoader.Load(this);
        ApplyHostMode();
    }

    protected override DesktopFocusTarget? GetDefaultFocusTarget()
    {
        return AllowEditing ? DesktopFocusTarget.VehicleDetailPrimaryAction : null;
    }

    protected override bool SupportsFocusTarget(DesktopFocusTarget target) =>
        target is DesktopFocusTarget.VehicleDetailPrimaryAction or DesktopFocusTarget.VehicleDetailDeleteAction;

    protected override Control? ResolveFocusTarget(DesktopFocusTarget target) =>
        target switch
        {
            DesktopFocusTarget.VehicleDetailPrimaryAction => ResolvePrimaryAction(),
            DesktopFocusTarget.VehicleDetailDeleteAction => this.FindControl<Button>("DeleteVehicleButton"),
            _ => null
        };

    protected override void OnAllowEditingChanged()
    {
        ApplyHostMode();
    }

    private async void OnOpenVehicleStarterBundleClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (ViewModel is not { } workspace || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        var preview = workspace.BuildVehicleStarterBundlePreview();
        if (preview.TotalMissingCount == 0)
        {
            workspace.SetVehicleStarterBundleStatus(DesktopLocalization.GetString("VehicleDetail.Status.BundleNoMissingItems"));
            return;
        }

        var draft = workspace.BuildBundleDialog(preview, () => ReferenceEquals(workspace, ViewModel));
        var dialog = new VehicleStarterBundleWindow { DataContext = draft };
        var saved = await dialog.ShowDialog<bool>(owner);
        if (!ReferenceEquals(workspace, ViewModel)) return;
        if (saved) workspace.SetVehicleStarterBundleStatus(draft.SavedMessage);
        this.FindControl<Button>("OpenVehicleStarterBundleButton")?.Focus();
    }

    private void OnOpenVehicleHistoryWorkspaceClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        CloseVehicleDetailWindowIfNeeded(ViewModel?.OpenVehicleHistoryWorkspace() == true);
    }

    private void OnOpenVehicleFuelWorkspaceClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        CloseVehicleDetailWindowIfNeeded(ViewModel?.OpenVehicleFuelWorkspace() == true);
    }

    private void OnOpenVehicleReminderWorkspaceClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        CloseVehicleDetailWindowIfNeeded(ViewModel?.OpenVehicleReminderWorkspace() == true);
    }

    private void OnOpenVehicleMaintenanceWorkspaceClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        CloseVehicleDetailWindowIfNeeded(ViewModel?.OpenVehicleMaintenanceWorkspace() == true);
    }

    private void OnOpenVehicleRecordWorkspaceClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        CloseVehicleDetailWindowIfNeeded(ViewModel?.OpenVehicleRecordWorkspace() == true);
    }

    private void OnOpenVehicleTimelineWorkspaceClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        CloseVehicleDetailWindowIfNeeded(ViewModel?.OpenVehicleTimelineWorkspace() == true);
    }

    private async void OnOpenVehicleServiceBookClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (ViewModel is null || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        var model = ViewModel.BuildVehicleServiceBookModel();
        if (model is null)
        {
            return;
        }

        var dialog = new ServiceBookWindow
        {
            DataContext = model
        };

        await dialog.ShowDialog(owner);
        CloseVehicleDetailWindowIfNeeded(model.DidOpenSelectedItem);
    }

    private async void OnOpenRepairsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (ViewModel is not null && TopLevel.GetTopLevel(this) is Window owner)
            await RepairsWindow.ShowAsync(owner, ViewModel.RepairsHost);
    }

    private async void OnOpenVehicleCostsWorkspaceClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        CloseVehicleDetailWindowIfNeeded(await ViewModel.OpenVehicleCostsWorkspaceAsync());
    }

    private Control? ResolvePrimaryAction()
    {
        if (ViewModel?.IsVehicleDetailVisible == true
            && this.FindControl<Button>("EditVehicleButton") is { } editButton
            && editButton.IsVisible)
        {
            return editButton;
        }

        return this.FindControl<Button>("CreateVehicleButton");
    }


    private void CloseVehicleDetailWindowIfNeeded(bool navigationSucceeded)
    {
        if (!navigationSucceeded)
        {
            return;
        }

        if (TopLevel.GetTopLevel(this) is VehicleDetailWindow detailWindow)
        {
            detailWindow.Close();
        }
    }

    private void ApplyHostMode()
    {
        if (this.FindControl<Control>("VehicleActionPanel") is { } actionPanel)
        {
            actionPanel.IsVisible = AllowEditing;
        }
    }
}
