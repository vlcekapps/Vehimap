// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Domain.Models;

namespace Vehimap.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    internal event Action<string>? RepairsRequested;
    private bool _isRepairsWindowOpen;
    internal bool IsRepairsWindowOpen
    {
        get => _isRepairsWindowOpen;
        set
        {
            if (_isRepairsWindowOpen == value) return;
            _isRepairsWindowOpen = value;
            NotifyPendingEditStateChanged();
        }
    }

    internal RepairsWindowViewModel? BuildRepairsModel(string? repairId = null)
    {
        if (SelectedVehicle is null || HasPendingEdits) return null;
        var vehicleId = SelectedVehicle.Id;
        // The audit request is dispatched after selection and the target may have changed.
        if (repairId is not null && !_dataSet.Repairs.Any(r => r.VehicleId == vehicleId && r.Id == repairId))
        {
            NavigationTargetMissing();
            return null;
        }
        return new RepairsWindowViewModel(vehicleId, SelectedVehicle.Name, () => _dataSet,
            async change =>
            {
                if (BlockActionDuringWrite()) return RepairSaveResult.Failed(ShellStatus);
                if (SelectedVehicle?.Id != vehicleId || change.VehicleId != vehicleId)
                    return RepairSaveResult.Failed(LO("Repairs.Error.Vehicle"));
                var rollback = CloneDataSet(_dataSet);
                VehicleRepair saved;
                try
                {
                    saved = new VehicleRepairService(DesktopLocalization.LiveLocalizer).Apply(_dataSet, change, DateTimeOffset.UtcNow);
                }
                catch (RepairValidationException ex)
                {
                    return RepairSaveResult.Failed(LO(ex.ResourceKey));
                }

                string? error = null;
                string? warning = null;
                var success = await PersistDataAndRestoreSelectionAsync(vehicleId, SelectedVehicleTabIndex,
                    rollbackDataSet: rollback, setFailureStatus: text => error = text, setRefreshWarning: text => warning = text);
                return success ? new RepairSaveResult(saved.Id, warning) : RepairSaveResult.Failed(error ?? LO("Repairs.Error.Save"));
            }, CurrentCulturePreferences, CurrentUnitPreferences, CurrentSupportedSettings.Currency, repairId);
    }
}
