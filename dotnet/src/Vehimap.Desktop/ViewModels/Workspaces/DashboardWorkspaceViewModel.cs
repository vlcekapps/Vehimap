// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vehimap.Desktop.ViewModels;

namespace Vehimap.Desktop.ViewModels.Workspaces;

public sealed partial class DashboardWorkspaceViewModel : WorkspaceViewModelBase
{
    private bool _syncingShowDashboardOnLaunch;
    internal DesktopFocusTarget? ActiveList { get; private set; }

    public DashboardWorkspaceViewModel(MainWindowViewModel root)
        : base(root)
    {
    }

    public event EventHandler? DashboardMaintenanceCompletionRequested;

    [ObservableProperty]
    private bool showDashboardOnLaunch;

    [ObservableProperty]
    private string dashboardTimelineSummary = L("Overview.Summary.DashboardInitial");

    [ObservableProperty]
    private string selectedDashboardTimelineDetail = L("DashboardTimeline.Detail.Empty");

    [ObservableProperty]
    private VehicleTimelineItemViewModel? selectedDashboardTimelineItem;

    public string WindowTitle => Root.DashboardWindowTitle;

    // Each dashboard list can have a selection. After the user enters one,
    // do not silently substitute another list's selection, even if it is empty.
    internal (string Id, string Name, DesktopFocusTarget List)? VehicleTarget
    {
        get
        {
            if (ActiveList is null or DesktopFocusTarget.DashboardCostList && SelectedDashboardCostVehicle is { } cost)
                return (cost.VehicleId, cost.VehicleName, DesktopFocusTarget.DashboardCostList);
            if (ActiveList is null or DesktopFocusTarget.DashboardTimelineList && SelectedDashboardTimelineItem is { } date)
                return (date.VehicleId, date.VehicleName, DesktopFocusTarget.DashboardTimelineList);
            if (ActiveList is null or DesktopFocusTarget.DashboardAuditList && VisibleAuditSelection is { } audit)
                return (audit.VehicleId, audit.VehicleName, DesktopFocusTarget.DashboardAuditList);
            return null;
        }
    }

    internal void ActivateList(DesktopFocusTarget list)
    {
        if (ActiveList == list) return;
        ActiveList = list;
        Root.NotifyDashboardVehicleTargetChanged();
    }

    public string OpenVehicleName => ActionName("DashboardWorkspace.OpenVehicleName");
    public string VehicleHistoryName => ActionName("DashboardWorkspace.VehicleHistoryName");
    public string VehicleCostsName => ActionName("DashboardWorkspace.VehicleCostsName");
    public string EditVehicleName => ActionName("DashboardWorkspace.EditVehicleName");
    public string CompleteMaintenanceName => ActionName("DashboardWorkspace.CompleteMaintenanceName", SelectedDashboardTimelineItem?.VehicleName);

    private string ActionName(string key) => ActionName(key, VehicleTarget?.Name);
    private static string ActionName(string key, string? name) =>
        string.IsNullOrWhiteSpace(name) ? L(key) : LF("DashboardWorkspace.TargetAction", L(key), name);

    public string AuditSummary => Root.AuditWorkspace.AuditSummary;

    public string CostSummary => Root.CostWorkspace.CostSummary;

    public string CostComparison => Root.CostWorkspace.CostComparison;

    public ObservableCollection<AuditItemViewModel> AuditItems { get; } = [];

    // The full audit shares selection with this shorter dashboard list.
    internal AuditItemViewModel? VisibleAuditSelection =>
        SelectedDashboardAuditItem is { } item && AuditItems.Contains(item) ? item : null;

    public ObservableCollection<CostVehicleItemViewModel> CostVehicles => Root.CostWorkspace.CostVehicles;

    public ObservableCollection<VehicleTimelineItemViewModel> DashboardUpcomingTimeline { get; } = [];

    public AuditItemViewModel? SelectedDashboardAuditItem
    {
        get => Root.AuditWorkspace.SelectedDashboardAuditItem;
        set => Root.AuditWorkspace.SelectedDashboardAuditItem = value;
    }

    public CostVehicleItemViewModel? SelectedDashboardCostVehicle
    {
        get => Root.CostWorkspace.SelectedDashboardCostVehicle;
        set => Root.CostWorkspace.SelectedDashboardCostVehicle = value;
    }

    public ICommand OpenSelectedDashboardAuditItemCommand => Root.OpenSelectedDashboardAuditItemCommand;

    public ICommand OpenSelectedDashboardCostVehicleCommand => Root.OpenSelectedDashboardCostVehicleCommand;

    public ICommand OpenSelectedDashboardTimelineItemCommand => Root.OpenSelectedDashboardTimelineItemCommand;

    public ICommand OpenSelectedDashboardVehicleCommand => Root.OpenSelectedDashboardVehicleCommand;

    public ICommand EditSelectedDashboardVehicleCommand => Root.EditSelectedDashboardVehicleCommand;

    public ICommand OpenDashboardCostOverviewCommand => Root.OpenDashboardCostOverviewCommand;

    public ICommand OpenSelectedDashboardVehicleHistoryCommand => Root.OpenSelectedDashboardVehicleHistoryCommand;

    public ICommand OpenSelectedDashboardVehicleCostsCommand => Root.OpenSelectedDashboardVehicleCostsCommand;

    public ICommand FocusGlobalSearchCommand => Root.FocusGlobalSearchCommand;

    public ICommand FocusUpcomingOverviewCommand => Root.FocusUpcomingOverviewCommand;

    public ICommand FocusOverdueOverviewCommand => Root.FocusOverdueOverviewCommand;

    public bool CanCompleteSelectedDashboardMaintenance => Root.CanCompleteSelectedDashboardMaintenance;

    [RelayCommand]
    private void RefreshDashboard()
    {
        Root.RefreshDashboardWorkspace();
    }

    [RelayCommand(CanExecute = nameof(CanCompleteSelectedDashboardMaintenance))]
    private async Task CompleteSelectedDashboardMaintenance()
    {
        if (await Root.SelectDashboardMaintenanceForCompletionAsync().ConfigureAwait(true))
        {
            DashboardMaintenanceCompletionRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    public MaintenanceCompletionDialogViewModel? BuildDashboardMaintenanceCompletionDialogViewModel() =>
        Root.BuildMaintenanceCompletionDialogViewModel();

    public Task<string> ApplyDashboardMaintenanceCompletionAsync(MaintenanceCompletionDialogResult result) =>
        Root.ApplyMaintenanceCompletionAsync(result);

    public void SetDashboardMaintenanceStatus(string message)
    {
        Root.MaintenanceWorkspace.MaintenanceEditorStatus = message;
        Root.ShellStatus = message;
    }

    internal void NotifyDashboardSummariesChanged()
    {
        OnPropertyChanged(nameof(AuditSummary));
        OnPropertyChanged(nameof(CostSummary));
        OnPropertyChanged(nameof(CostComparison));
    }

    internal void NotifyDashboardAuditSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedDashboardAuditItem));
    }

    internal void NotifyDashboardCostSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedDashboardCostVehicle));
    }

    internal void NotifyDashboardActionStateChanged()
    {
        OnPropertyChanged(nameof(OpenVehicleName));
        OnPropertyChanged(nameof(VehicleHistoryName));
        OnPropertyChanged(nameof(VehicleCostsName));
        OnPropertyChanged(nameof(EditVehicleName));
        OnPropertyChanged(nameof(CompleteMaintenanceName));
        OnPropertyChanged(nameof(CanCompleteSelectedDashboardMaintenance));
        CompleteSelectedDashboardMaintenanceCommand.NotifyCanExecuteChanged();
    }

    internal void SyncShowDashboardOnLaunch(bool value)
    {
        _syncingShowDashboardOnLaunch = true;
        try
        {
            ShowDashboardOnLaunch = value;
        }
        finally
        {
            _syncingShowDashboardOnLaunch = false;
        }
    }

    partial void OnShowDashboardOnLaunchChanged(bool value)
    {
        if (_syncingShowDashboardOnLaunch)
        {
            return;
        }

        _ = Root.SetDashboardShowOnLaunchAsync(value);
    }

    partial void OnSelectedDashboardTimelineItemChanged(VehicleTimelineItemViewModel? value)
    {
        SelectedDashboardTimelineDetail = value is null
            ? L("DashboardTimeline.Detail.Empty")
            : LF(
                "DashboardTimeline.Detail.Selected",
                value.VehicleName,
                value.Date,
                value.KindLabel,
                value.Title,
                Root.FormatWorkspaceValue(value.Status, "-"),
                Root.FormatWorkspaceValue(value.Detail, "-"));

        Root.NotifyDashboardWorkspaceTimelineSelectionChanged();
    }
}
