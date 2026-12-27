// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Desktop.Localization;

namespace Vehimap.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private Func<string, Task<bool>>? _confirmPendingEditsHandler;
    private Func<string, Task<bool>>? _confirmVehicleDeleteHandler;
    private bool _isConfirmingDelete;
    private bool _isImportingVehiclePackage;
    private bool _isRestoringBackup;
    private bool _isPersistingEdit;
    private string? _lastEditWriteStatus;
    private bool _isPreparingAttachment;
    private bool IsImportingData => _isRestoringBackup || _isImportingVehiclePackage;
    private bool _isApplyingSettings;
    private bool IsWritingEvidence => IsImportingData || _isPersistingEdit || _isPreparingAttachment || _isApplyingSettings;
    private bool IsWritingData => IsWritingEvidence || _session.IsPersisting;
    private string WriteStatus => IsImportingData ? ImportStatus : LP("Persistence.InProgress");
    private string ImportStatus => _isRestoringBackup ? LP("Recovery.InProgress") : LP("AppShell.VehiclePackage.ImportInProgress");

    internal bool BlockActionDuringWrite()
    {
        if (!IsWritingData) return false;
        ShellStatus = WriteStatus;
        if (!IsImportingData) _lastEditWriteStatus = ShellStatus;
        return true;
    }

    internal bool HasPendingEdits =>
        IsWritingData
        || IsRepairsWindowOpen
        || VehicleDetailWorkspace.IsEditingVehicle
        || IsEditingHistory
        || IsEditingFuel
        || IsEditingReminder
        || IsEditingMaintenance
        || IsEditingRecord;

    public bool IsVehicleListLocked => HasPendingEdits;

    public bool CanUseVehicleList => !HasPendingEdits;

    private bool _isRestoreSuspended;
    public bool IsRestoreSuspended
    {
        get => _isRestoreSuspended;
        private set => SetProperty(ref _isRestoreSuspended, value);
    }

    public bool IsWorkspaceNavigationLocked => HasPendingEdits || IsRestoreSuspended;

    public bool CanUseWorkspaceNavigation => !IsWorkspaceNavigationLocked;

    public string VehicleListLockStatus =>
        IsWritingData ? WriteStatus : HasPendingEdits
            ? LFP("PendingEdits.VehicleListLockStatus", GetPendingEditLabel())
            : string.Empty;

    public string WorkspaceNavigationLockStatus =>
        IsWritingData ? WriteStatus : HasPendingEdits
            ? LFP("PendingEdits.WorkspaceNavigationLockStatus", GetPendingEditLabel())
            : string.Empty;

    internal Func<string, Task<bool>>? ConfirmPendingEditsHandler
    {
        get => _confirmPendingEditsHandler;
        set => _confirmPendingEditsHandler = value;
    }

    internal Func<string, Task<bool>>? ConfirmEntryDeleteHandler { get; set; }

    private async Task<bool> ConfirmEntryDeleteAsync(
        string description, Func<bool> stillSelected, DesktopFocusTarget returnFocus, bool managedAttachment = false)
    {
        if (SelectedVehicle is not { } vehicle || HasPendingEdits || _isConfirmingDelete)
            return false;

        if (!stillSelected())
        {
            ShellStatus = LP("EntryDelete.SelectionChanged");
            RequestFocus(returnFocus);
            return false;
        }

        var message = LFP("EntryDelete.Message", DeleteVehicleLabel(vehicle), description);
        if (managedAttachment)
            message += Environment.NewLine + Environment.NewLine + LP("EntryDelete.ManagedWarning");

        var confirmed = await ConfirmDeletionAsync(ConfirmEntryDeleteHandler, message, stillSelected);
        if (!confirmed && !HasPendingEdits)
            RequestFocus(returnFocus);
        return confirmed;
    }

    private static string DeleteVehicleLabel(VehicleListItemViewModel vehicle) =>
        LFP("VehicleDelete.Identity", vehicle.Name, vehicle.MakeModel, vehicle.Plate);

    private async Task<bool> ConfirmDeletionAsync(
        Func<string, Task<bool>>? confirm, string message, Func<bool> stillSelected)
    {
        if (confirm is null || _isConfirmingDelete || HasPendingEdits)
            return false;

        var vehicle = SelectedVehicle;
        var data = _dataSet;
        _isConfirmingDelete = true;
        try
        {
            if (!await confirm(message))
                return false;

            if (!HasPendingEdits && ReferenceEquals(data, _dataSet) &&
                ReferenceEquals(vehicle, SelectedVehicle) && stillSelected())
                return true;

            ShellStatus = LP("EntryDelete.SelectionChanged");
            return false;
        }
        finally
        {
            _isConfirmingDelete = false;
        }
    }

    internal Func<string, Task<bool>>? ConfirmVehicleDeleteHandler
    {
        get => _confirmVehicleDeleteHandler;
        set => _confirmVehicleDeleteHandler = value;
    }

    internal string GetPendingEditLabel()
    {
        var labels = new List<string>();
        if (IsRepairsWindowOpen) labels.Add(LP("Repairs.Title"));
        if (VehicleDetailWorkspace.IsEditingVehicle)
        {
            labels.Add(LP("PendingEdits.Label.VehicleDetail"));
        }

        if (IsEditingHistory)
        {
            labels.Add(LP(HistoryWorkspace.IsRecordingUnplannedRepair
                ? "UnplannedRepair.PendingLabel"
                : "PendingEdits.Label.History"));
        }

        if (IsEditingFuel)
        {
            labels.Add(LP("PendingEdits.Label.Fuel"));
        }

        if (IsEditingReminder)
        {
            labels.Add(LP("PendingEdits.Label.Reminder"));
        }

        if (IsEditingMaintenance)
        {
            labels.Add(LP("PendingEdits.Label.Maintenance"));
        }

        if (IsEditingRecord)
        {
            labels.Add(LP("PendingEdits.Label.Record"));
        }

        return labels.Count switch
        {
            0 => string.Empty,
            1 => labels[0],
            _ => LP("PendingEdits.Label.MultipleEditors")
        };
    }

    internal DesktopFocusTarget GetPendingEditFocusTarget()
    {
        if (VehicleDetailWorkspace.IsEditingVehicle)
        {
            return DesktopFocusTarget.VehicleEditorName;
        }

        if (IsEditingHistory)
        {
            return DesktopFocusTarget.HistoryEditorDate;
        }

        if (IsEditingFuel)
        {
            return DesktopFocusTarget.FuelEditorDate;
        }

        if (IsEditingReminder)
        {
            return DesktopFocusTarget.ReminderEditorTitle;
        }

        if (IsEditingMaintenance)
        {
            return DesktopFocusTarget.MaintenanceEditorTemplate;
        }

        if (IsEditingRecord)
        {
            return DesktopFocusTarget.RecordEditorTitle;
        }

        return DesktopFocusTarget.VehicleList;
    }

    internal async Task<bool> ConfirmDiscardPendingEditsAsync(string actionDescription)
    {
        if (BlockActionDuringWrite()) return false;
        if (!HasPendingEdits)
        {
            return true;
        }

        if (_confirmPendingEditsHandler is null)
        {
            return false;
        }

        return await _confirmPendingEditsHandler(actionDescription).ConfigureAwait(true) && !BlockActionDuringWrite();
    }

    internal void DiscardPendingEdits(bool clearStatus = true)
    {
        if (BlockActionDuringWrite()) return;
        CancelVehicleEditCore(clearStatus);
        CancelHistoryEditCore(clearStatus);
        CancelFuelEditCore(clearStatus);
        CancelReminderEditCore(clearStatus);
        CancelMaintenanceEditCore(clearStatus);
        CancelRecordEditCore(clearStatus);
    }

    internal void NotifyPendingEditStateChanged()
    {
        OnPropertyChanged(nameof(HasPendingEdits));
        OnPropertyChanged(nameof(IsVehicleListLocked));
        OnPropertyChanged(nameof(CanUseVehicleList));
        OnPropertyChanged(nameof(VehicleListLockStatus));
        OnPropertyChanged(nameof(IsWorkspaceNavigationLocked));
        OnPropertyChanged(nameof(CanUseWorkspaceNavigation));
        OnPropertyChanged(nameof(WorkspaceNavigationLockStatus));
        OnPropertyChanged(nameof(CanOpenReminderWindow));
        OnPropertyChanged(nameof(CanOpenRecordWindow));
        OnPropertyChanged(nameof(CanOpenHistoryWindow));
        OnPropertyChanged(nameof(CanOpenFuelWindow));
        OnPropertyChanged(nameof(CanOpenMaintenanceWindow));
        OnPropertyChanged(nameof(CanOpenVehicleDetailWindow));
        OnPropertyChanged(nameof(CanCreateVehicle));
        OnPropertyChanged(nameof(CanEditSelectedVehicle));
        OnPropertyChanged(nameof(CanDeleteSelectedVehicle));
        OnPropertyChanged(nameof(CanOpenSelectedVehicleCosts));
        OnPropertyChanged(nameof(CanOpenSelectedVehicleServiceBook));
        OnPropertyChanged(nameof(CanExportSelectedVehiclePackage));
        OnPropertyChanged(nameof(CanImportVehiclePackage));
        OnPropertyChanged(nameof(CanUseDataActions));
        OnPropertyChanged(nameof(CanReloadData));
        OnPropertyChanged(nameof(CanRecoverDatabase));
        OnPropertyChanged(nameof(CanOpenDataFolder));
        OnPropertyChanged(nameof(CanCheckDataStoreHealth));
        OnPropertyChanged(nameof(CanCreateAutomaticBackupNow));
        OnPropertyChanged(nameof(CanOpenAutomaticBackupFolder));
        OnPropertyChanged(nameof(CanOpenPreMigrationBackupFolder));
        OnPropertyChanged(nameof(CanOpenVehicleStarterBundle));
        OnPropertyChanged(nameof(CanOpenMaintenanceRecommendations));
        OnPropertyChanged(nameof(CanEditSelectedDashboardVehicle));
        OnPropertyChanged(nameof(CanOpenDashboardCostOverview));
        OnPropertyChanged(nameof(CanOpenSelectedDashboardVehicleHistory));
        OnPropertyChanged(nameof(CanOpenSelectedDashboardVehicleCosts));
        OnPropertyChanged(nameof(CanClearVehicleFilters));
        NotifyQuickActionAvailabilityChanged();
        VehicleDetailWorkspace.NotifyVehicleRelatedWorkspaceStateChanged();
        MaintenanceWorkspace.NotifyMaintenanceRecommendationStateChanged();
        DashboardWorkspace.NotifyDashboardActionStateChanged();

        ClearVehicleFiltersCommand.NotifyCanExecuteChanged();
        CreateVehicleCommand.NotifyCanExecuteChanged();
        EditSelectedVehicleCommand.NotifyCanExecuteChanged();
        DeleteSelectedVehicleCommand.NotifyCanExecuteChanged();
        OpenSelectedVehicleCostsCommand.NotifyCanExecuteChanged();
        CreateHistoryCommand.NotifyCanExecuteChanged();
        RecordUnplannedRepairCommand.NotifyCanExecuteChanged();
        EditSelectedHistoryCommand.NotifyCanExecuteChanged();
        DeleteSelectedHistoryCommand.NotifyCanExecuteChanged();
        CreateFuelCommand.NotifyCanExecuteChanged();
        EditSelectedFuelCommand.NotifyCanExecuteChanged();
        DeleteSelectedFuelCommand.NotifyCanExecuteChanged();
        CreateReminderCommand.NotifyCanExecuteChanged();
        EditSelectedReminderCommand.NotifyCanExecuteChanged();
        DeleteSelectedReminderCommand.NotifyCanExecuteChanged();
        AdvanceSelectedReminderCommand.NotifyCanExecuteChanged();
        CreateMaintenanceCommand.NotifyCanExecuteChanged();
        EditSelectedMaintenanceCommand.NotifyCanExecuteChanged();
        DeleteSelectedMaintenanceCommand.NotifyCanExecuteChanged();
        CompleteSelectedMaintenanceCommand.NotifyCanExecuteChanged();
        MaintenanceWorkspace.NotifyMaintenanceCompletionStateChanged();
        CreateRecordCommand.NotifyCanExecuteChanged();
        EditSelectedRecordCommand.NotifyCanExecuteChanged();
        DeleteSelectedRecordCommand.NotifyCanExecuteChanged();
        MoveSelectedRecordToManagedCommand.NotifyCanExecuteChanged();
        OpenSelectedDashboardVehicleCommand.NotifyCanExecuteChanged();
        EditSelectedDashboardVehicleCommand.NotifyCanExecuteChanged();
        OpenDashboardCostOverviewCommand.NotifyCanExecuteChanged();
        OpenSelectedDashboardVehicleHistoryCommand.NotifyCanExecuteChanged();
        OpenSelectedDashboardVehicleCostsCommand.NotifyCanExecuteChanged();
    }

    internal bool BlockWorkspaceNavigationIfEditing()
    {
        if (IsRestoreSuspended) return true;
        if (!HasPendingEdits)
        {
            return false;
        }

        ShellStatus = WorkspaceNavigationLockStatus;
        RequestFocus(GetPendingEditFocusTarget());
        return true;
    }

    internal bool BlockDataActionIfEditing(string actionDescription)
    {
        if (BlockActionDuringWrite()) return true;
        if (!HasPendingEdits)
        {
            return false;
        }

        var action = string.IsNullOrWhiteSpace(actionDescription)
            ? LP("PendingEdits.Action.Continue")
            : actionDescription.Trim();
        ShellStatus = LFP("PendingEdits.BlockDataAction", GetPendingEditLabel(), action);
        RequestFocus(GetPendingEditFocusTarget());
        return true;
    }

    private static string LP(string key) =>
        DesktopLocalization.Localizer.GetString(key);

    private static string LFP(string key, params object?[] args) =>
        DesktopLocalization.Localizer.Format(key, args);
}
