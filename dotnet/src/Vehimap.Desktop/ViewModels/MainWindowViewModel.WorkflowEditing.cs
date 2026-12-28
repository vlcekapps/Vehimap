// SPDX-License-Identifier: GPL-3.0-or-later
using CommunityToolkit.Mvvm.Input;
using System.Globalization;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;

namespace Vehimap.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private static readonly AppNumberFormatService EditorNumberFormatService = new();
    private static readonly AppUnitFormatService EditorUnitFormatService = new();
    private static readonly AppDateFormatService EditorDateFormatService = new();

    private string? _editingHistoryId;
    private string? _editingFuelId;
    private string? _editingMaintenanceId;

    internal string CurrentDistanceUnitLabel =>
        EditorUnitFormatService.GetDistanceUnitLabel(CurrentUnitPreferences);

    internal string CurrentVolumeUnitLabel =>
        EditorUnitFormatService.GetVolumeUnitLabel(CurrentUnitPreferences);

    private DesktopSupportedSettingsSnapshot CurrentSupportedSettings => _session.ReadSupportedSettings();
    internal string CurrentCurrency => AppCurrencyFormatService.NormalizeCurrency(CurrentSupportedSettings.Currency);

    internal AppCulturePreferences CurrentCulturePreferences =>
        new(
            CurrentSupportedSettings.Language,
            CurrentSupportedSettings.ThousandsSeparator,
            CurrentSupportedSettings.DecimalSeparator);

    internal string CurrentDateExample =>
        EditorDateFormatService.FormatDate(new DateOnly(2026, 4, 30), CurrentCulturePreferences);

    internal AppUnitPreferences CurrentUnitPreferences =>
        new(
            CurrentSupportedSettings.DistanceUnit,
            CurrentSupportedSettings.VolumeUnit);

    internal string FormatCanonicalDistanceForEditor(string? canonicalKilometers) =>
        FormatCanonicalDistanceForEditor(canonicalKilometers, allowDecimalMiles: true);

    private string FormatCanonicalOdometerForEditor(string? canonicalKilometers) =>
        FormatCanonicalDistanceForEditor(canonicalKilometers, allowDecimalMiles: true);

    private string FormatCanonicalDateForEditor(string? canonicalDate)
    {
        var value = (canonicalDate ?? string.Empty).Trim();
        return VehimapValueParser.TryParseEventDate(value, out var date)
            ? EditorDateFormatService.FormatDate(date, CurrentCulturePreferences)
            : value;
    }

    private bool TryNormalizeEditorDateToCanonical(string? text, bool allowEmpty, out string canonicalDate)
    {
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            canonicalDate = string.Empty;
            return allowEmpty;
        }

        if (!EditorDateFormatService.TryParseDate(value, CurrentCulturePreferences, out var date))
        {
            canonicalDate = string.Empty;
            return false;
        }

        canonicalDate = VehimapValueParser.FormatCanonicalEventDate(date);
        return true;
    }

    private string FormatDateForDisplay(DateOnly date) =>
        EditorDateFormatService.FormatDate(date, CurrentCulturePreferences);

    private string FormatCanonicalMoneyForEditor(string? value) =>
        VehimapValueParser.TryParseMoney(value, out var amount)
            ? EditorNumberFormatService.FormatDecimal(amount, CurrentCulturePreferences, CountMeaningfulDecimalPlaces(amount, 2))
            : value ?? string.Empty;

    private string FormatCanonicalDistanceForEditor(string? canonicalKilometers, bool allowDecimalMiles)
    {
        var value = (canonicalKilometers ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return string.Empty;
        }

        if (!VehimapValueParser.TryParseDecimalNumber(value, out var kilometers))
        {
            return value;
        }

        var units = CurrentUnitPreferences;
        var decimalPlaces = allowDecimalMiles && string.Equals(AppUnitFormatService.NormalizeDistanceUnit(units.DistanceUnit), AppUnitFormatService.Miles, StringComparison.Ordinal)
            ? 1
            : 0;
        var distance = EditorUnitFormatService.ConvertDistanceFromKilometers(kilometers, units);
        return EditorNumberFormatService.FormatDecimal(distance, CurrentCulturePreferences, decimalPlaces);
    }

    private string FormatCanonicalVolumeForEditor(string? canonicalLiters)
    {
        var value = (canonicalLiters ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return string.Empty;
        }

        if (!VehimapValueParser.TryParseDecimalNumber(value, out var liters))
        {
            return value;
        }

        var units = CurrentUnitPreferences;
        var volume = EditorUnitFormatService.ConvertVolumeFromLiters(liters, units);
        var maxDecimalPlaces = string.Equals(AppUnitFormatService.NormalizeVolumeUnit(units.VolumeUnit), AppUnitFormatService.Liters, StringComparison.Ordinal)
            ? 2
            : 5;
        var decimalPlaces = CountMeaningfulDecimalPlaces(volume, maxDecimalPlaces);
        return EditorNumberFormatService.FormatDecimal(volume, CurrentCulturePreferences, decimalPlaces);
    }

    private bool TryNormalizeEditorDistanceToKilometers(string? text, bool allowEmpty, out string kilometers)
    {
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            kilometers = string.Empty;
            return allowEmpty;
        }

        if (!TryParseEditorDecimal(value, out var distance)
            || !AppUnitFormatService.TryConvertWholeKilometers(distance, CurrentUnitPreferences, out var convertedKilometers))
        {
            kilometers = string.Empty;
            return false;
        }

        kilometers = convertedKilometers.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    private bool TryNormalizeEditorPositiveDistanceToKilometers(string? text, bool allowEmpty, out string kilometers)
    {
        if (!TryNormalizeEditorDistanceToKilometers(text, allowEmpty, out kilometers))
        {
            return false;
        }

        return kilometers.Length == 0 || int.Parse(kilometers, CultureInfo.InvariantCulture) > 0;
    }

    private bool TryNormalizeEditorVolumeToLiters(string? text, bool allowEmpty, out string liters)
    {
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            liters = string.Empty;
            return allowEmpty;
        }

        if (!TryParseEditorDecimal(value, out var volume)
            || !AppUnitFormatService.TryConvertLiters(volume, CurrentUnitPreferences, out var convertedLiters))
        {
            liters = string.Empty;
            return false;
        }

        liters = convertedLiters.ToString("0.##", CultureInfo.InvariantCulture);
        return true;
    }

    private static int CountMeaningfulDecimalPlaces(decimal value, int maxDecimalPlaces)
    {
        var max = Math.Clamp(maxDecimalPlaces, 0, 9);
        for (var decimalPlaces = 0; decimalPlaces < max; decimalPlaces++)
        {
            if (decimal.Round(value, decimalPlaces) == value)
            {
                return decimalPlaces;
            }
        }

        return max;
    }

    private bool TryParseEditorDecimal(string value, out decimal number) =>
        EditorNumberFormatService.TryParseDecimal(value, CurrentCulturePreferences, out number);

    private static string LWF(string key, params object?[] args) =>
        DesktopLocalization.Localizer.Format(key, args);

    private void NotifyEditorUnitMetadataChanged()
    {
        HistoryWorkspace.NotifyUnitMetadataChanged();
        FuelWorkspace.NotifyUnitMetadataChanged();
        MaintenanceWorkspace.NotifyUnitMetadataChanged();
    }

    [RelayCommand(CanExecute = nameof(CanCreateHistory))]
    private void CreateHistory() => BeginHistoryEntry(isUnplannedRepair: false);

    [RelayCommand(CanExecute = nameof(CanCreateHistory))]
    private void RecordUnplannedRepair() => BeginHistoryEntry(isUnplannedRepair: true);

    private void BeginHistoryEntry(bool isUnplannedRepair)
    {
        if (!CanCreateHistory)
        {
            return;
        }

        _editingHistoryId = null;
        HistoryWorkspace.IsRecordingUnplannedRepair = isUnplannedRepair;
        HistoryEditorDate = string.Empty;
        HistoryEditorType = string.Empty;
        HistoryEditorOdometer = string.Empty;
        HistoryEditorCost = string.Empty;
        HistoryEditorNote = string.Empty;
        HistoryEditorStatus = LO(isUnplannedRepair ? "UnplannedRepair.CreatePrompt" : "HistoryEditor.Status.CreatePrompt");
        IsEditingHistory = true;
        SelectedVehicleTabIndex = HistoryTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.History,
            isUnplannedRepair ? DesktopFocusTarget.RecordUnplannedRepairAction : DesktopFocusTarget.HistoryList);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedHistory))]
    private void EditSelectedHistory()
    {
        var entry = GetSelectedHistoryModel();
        if (entry is null)
        {
            return;
        }

        _editingHistoryId = entry.Id;
        HistoryWorkspace.IsRecordingUnplannedRepair = false;
        HistoryEditorDate = FormatCanonicalDateForEditor(entry.EventDate);
        HistoryEditorType = entry.EventType;
        HistoryEditorOdometer = FormatCanonicalOdometerForEditor(entry.Odometer);
        HistoryEditorCost = FormatCanonicalMoneyForEditor(entry.Cost);
        HistoryEditorNote = entry.Note;
        HistoryEditorStatus = LO("HistoryEditor.Status.EditPrompt");
        IsEditingHistory = true;
        SelectedVehicleTabIndex = HistoryTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.History, DesktopFocusTarget.HistoryList);
    }

    [RelayCommand(CanExecute = nameof(CanSaveHistory))]
    private async Task SaveHistoryAsync()
    {
        if (IsWritingData || !CanSaveHistory) return;
        if (SelectedVehicle is null)
        {
            return;
        }

        var wasUnplannedRepair = HistoryWorkspace.IsRecordingUnplannedRepair;
        var eventDateText = (HistoryEditorDate ?? string.Empty).Trim();
        var hasEventDate = TryNormalizeEditorDateToCanonical(eventDateText, allowEmpty: false, out var eventDate);
        var eventType = (HistoryEditorType ?? string.Empty).Trim();
        var odometerText = (HistoryEditorOdometer ?? string.Empty).Trim();
        var odometer = string.Empty;
        var costText = (HistoryEditorCost ?? string.Empty).Trim();
        var cost = string.Empty;

        if (!hasEventDate)
        {
            HistoryEditorStatus = LWF(wasUnplannedRepair
                ? "UnplannedRepair.DateRequired"
                : "HistoryEditor.Validation.DateRequired", CurrentDateExample);
            RequestFocus(DesktopFocusTarget.HistoryEditorDate);
            return;
        }

        var linkedRepair = _editingHistoryId is null ? null : _dataSet.Repairs.FirstOrDefault(r =>
            r.VehicleId == SelectedVehicle.Id && r.State == VehicleRepair.Repaired && r.HistoryEntryId == _editingHistoryId);
        if (linkedRepair is not null && VehimapValueParser.TryParseEventDate(linkedRepair.ReportedDate, out var reported)
            && VehimapValueParser.TryParseEventDate(eventDate, out var completed) && completed < reported)
        {
            HistoryEditorStatus = LWF("Repairs.Error.LinkedDate", linkedRepair.Title, FormatDateForDisplay(reported));
            RequestFocus(DesktopFocusTarget.HistoryEditorDate);
            return;
        }

        if (eventType.Length == 0)
        {
            HistoryEditorStatus = LO(wasUnplannedRepair
                ? "UnplannedRepair.DescriptionRequired"
                : "HistoryEditor.Validation.TypeRequired");
            RequestFocus(DesktopFocusTarget.HistoryEditorType);
            return;
        }

        if (!TryNormalizeEditorDistanceToKilometers(odometerText, allowEmpty: true, out odometer))
        {
            HistoryEditorStatus = LWF(wasUnplannedRepair
                ? "UnplannedRepair.OdometerInvalid"
                : "HistoryEditor.Validation.OdometerInvalid", CurrentDistanceUnitLabel);
            RequestFocus(DesktopFocusTarget.HistoryEditorOdometer);
            return;
        }

        if (costText.Length > 0)
        {
            if (!TryParseEditorDecimal(costText, out var parsedCost) || parsedCost < 0)
            {
                HistoryEditorStatus = LO(wasUnplannedRepair
                    ? "UnplannedRepair.CostInvalid"
                    : "HistoryEditor.Validation.CostInvalid");
                RequestFocus(DesktopFocusTarget.HistoryEditorCost);
                return;
            }

            cost = parsedCost.ToString("0.##", CultureInfo.InvariantCulture);
        }

        var historyId = _editingHistoryId ?? GenerateLegacyId(_dataSet.HistoryEntries.Select(item => item.Id));
        var updatedEntry = new VehicleHistoryEntry(
            historyId,
            SelectedVehicle.Id,
            eventDate,
            eventType,
            odometer,
            cost,
            (HistoryEditorNote ?? string.Empty).Trim());

        var wasNew = _editingHistoryId is null;
        var rollbackDataSet = CloneDataSet(_dataSet);
        UpsertHistoryEntry(updatedEntry);
        if (linkedRepair is not null)
            _dataSet.Repairs[_dataSet.Repairs.IndexOf(linkedRepair)] = linkedRepair with { Resolution = eventType };
        var commit = await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                HistoryTabIndex,
                historyId: historyId,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => HistoryEditorStatus = status,
                failureFocus: DesktopFocusTarget.HistoryEditorDate,
                failurePrefix: LO(wasUnplannedRepair ? "UnplannedRepair.SaveFailed" : "HistoryEditor.Persistence.SaveFailed"));
        if (!commit.Committed)
        {
            return;
        }

        CancelHistoryEditCore(clearStatus: false);
        HistoryEditorStatus = commit.RefreshWarning ?? (wasUnplannedRepair
            ? LO("UnplannedRepair.Created")
            : wasNew ? LO("HistoryEditor.Status.Created") : LO("HistoryEditor.Status.Updated"));
        RequestFocus(wasUnplannedRepair ? DesktopFocusTarget.RecordUnplannedRepairAction : DesktopFocusTarget.HistoryList);
    }

    [RelayCommand(CanExecute = nameof(CanCancelHistoryEdit))]
    private void CancelHistoryEdit()
    {
        if (IsWritingData) return;
        CancelHistoryEditCore(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedHistory))]
    private async Task DeleteSelectedHistoryAsync()
    {
        if (SelectedVehicle is null || SelectedHistory is null)
        {
            return;
        }

        if (_dataSet.Repairs.Any(r => r.HistoryEntryId == SelectedHistory.Id))
        {
            HistoryEditorStatus = LO("Repairs.Error.LinkedHistory");
            RequestFocus(DesktopFocusTarget.HistoryList);
            return;
        }

        var selected = SelectedHistory;
        if (!await ConfirmEntryDeleteAsync(selected.AccessibleLabel,
                () => ReferenceEquals(selected, SelectedHistory) && GetSelectedHistoryModel() is not null, DesktopFocusTarget.HistoryList))
            return;

        var rollbackDataSet = CloneDataSet(_dataSet);
        _dataSet.HistoryEntries.RemoveAll(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, selected.Id, StringComparison.Ordinal));
        var commit = await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                HistoryTabIndex,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => HistoryEditorStatus = status,
                failureFocus: DesktopFocusTarget.HistoryList,
                failurePrefix: LO("HistoryEditor.Persistence.DeleteFailed"));
        if (!commit.Committed)
        {
            return;
        }
        HistoryEditorStatus = commit.RefreshWarning ?? LO("HistoryEditor.Status.Deleted");
        RequestFocus(DesktopFocusTarget.HistoryList);
    }

    [RelayCommand(CanExecute = nameof(CanCreateFuel))]
    private void CreateFuel()
    {
        if (SelectedVehicle is null)
        {
            return;
        }

        _editingFuelId = null;
        FuelEditorDate = string.Empty;
        FuelEditorFuelType = string.Empty;
        FuelEditorFuelDetail = string.Empty;
        FuelEditorStation = string.Empty;
        FuelEditorVolume = string.Empty;
        FuelEditorTotalCost = string.Empty;
        FuelEditorOdometer = string.Empty;
        FuelEditorFullTank = true;
        FuelEditorNote = string.Empty;
        FuelEditorStatus = LO("FuelEditor.Status.CreatePrompt");
        IsEditingFuel = true;
        SelectedVehicleTabIndex = FuelTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.Fuel, DesktopFocusTarget.FuelList);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedFuel))]
    private void EditSelectedFuel()
    {
        var entry = GetSelectedFuelModel();
        if (entry is null)
        {
            return;
        }

        _editingFuelId = entry.Id;
        FuelEditorDate = FormatCanonicalDateForEditor(entry.EntryDate);
        FuelEditorFuelType = KnownValueOptions.NormalizeFuelTypeValue(entry.FuelType);
        FuelEditorFuelDetail = entry.FuelDetail;
        FuelEditorStation = entry.Station;
        FuelEditorVolume = FormatCanonicalVolumeForEditor(entry.Liters);
        FuelEditorTotalCost = FormatCanonicalMoneyForEditor(entry.TotalCost);
        FuelEditorOdometer = FormatCanonicalOdometerForEditor(entry.Odometer);
        FuelEditorFullTank = entry.FullTank;
        FuelEditorNote = entry.Note;
        FuelEditorStatus = LO("FuelEditor.Status.EditPrompt");
        IsEditingFuel = true;
        SelectedVehicleTabIndex = FuelTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.Fuel, DesktopFocusTarget.FuelList);
    }

    [RelayCommand(CanExecute = nameof(CanSaveFuel))]
    private async Task SaveFuelAsync()
    {
        if (IsWritingData || !CanSaveFuel) return;
        if (SelectedVehicle is null)
        {
            return;
        }

        var entryDateText = (FuelEditorDate ?? string.Empty).Trim();
        var hasEntryDate = TryNormalizeEditorDateToCanonical(entryDateText, allowEmpty: false, out var entryDate);
        var odometerText = (FuelEditorOdometer ?? string.Empty).Trim();
        var odometer = string.Empty;
        var volumeText = (FuelEditorVolume ?? string.Empty).Trim();
        var liters = string.Empty;
        var totalCostText = (FuelEditorTotalCost ?? string.Empty).Trim();
        var totalCost = string.Empty;

        if (!hasEntryDate)
        {
            FuelEditorStatus = LWF("FuelEditor.Validation.DateRequired", CurrentDateExample);
            RequestFocus(DesktopFocusTarget.FuelEditorDate);
            return;
        }

        if (!TryNormalizeEditorDistanceToKilometers(odometerText, allowEmpty: false, out odometer))
        {
            FuelEditorStatus = LWF("FuelEditor.Validation.OdometerRequired", CurrentDistanceUnitLabel);
            RequestFocus(DesktopFocusTarget.FuelEditorOdometer);
            return;
        }

        if (!TryNormalizeEditorVolumeToLiters(volumeText, allowEmpty: true, out liters))
        {
            FuelEditorStatus = LWF("FuelEditor.Validation.VolumeInvalid", CurrentVolumeUnitLabel);
            RequestFocus(DesktopFocusTarget.FuelEditorVolume);
            return;
        }

        if (totalCostText.Length > 0)
        {
            if (!TryParseEditorDecimal(totalCostText, out var parsedTotalCost) || parsedTotalCost < 0)
            {
                FuelEditorStatus = LO("FuelEditor.Validation.TotalCostInvalid");
                RequestFocus(DesktopFocusTarget.FuelEditorTotalCost);
                return;
            }

            totalCost = parsedTotalCost.ToString("0.##", CultureInfo.InvariantCulture);
        }

        if (totalCost.Length > 0 && liters.Length == 0)
        {
            FuelEditorStatus = LO("FuelEditor.Validation.CostRequiresVolume");
            RequestFocus(DesktopFocusTarget.FuelEditorVolume);
            return;
        }

        var fuelId = _editingFuelId ?? GenerateLegacyId(_dataSet.FuelEntries.Select(item => item.Id));
        var updatedEntry = new FuelEntry(
            fuelId,
            SelectedVehicle.Id,
            entryDate,
            odometer,
            liters,
            totalCost,
            FuelEditorFullTank,
            KnownValueOptions.NormalizeFuelTypeValue(FuelEditorFuelType),
            (FuelEditorNote ?? string.Empty).Trim(),
            (FuelEditorFuelDetail ?? string.Empty).Trim(),
            (FuelEditorStation ?? string.Empty).Trim());

        var rollbackDataSet = CloneDataSet(_dataSet);
        var wasNew = _editingFuelId is null;
        UpsertFuelEntry(updatedEntry);
        var commit = await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                FuelTabIndex,
                fuelId: fuelId,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => FuelEditorStatus = status,
                failureFocus: DesktopFocusTarget.FuelEditorDate,
                failurePrefix: LO("FuelEditor.Persistence.SaveFailed"));
        if (!commit.Committed)
        {
            return;
        }

        CancelFuelEditCore(clearStatus: false);
        FuelEditorStatus = commit.RefreshWarning ?? (wasNew
            ? LO("FuelEditor.Status.Created")
            : LO("FuelEditor.Status.Updated"));
        RequestFocus(DesktopFocusTarget.FuelList);
    }

    [RelayCommand(CanExecute = nameof(CanCancelFuelEdit))]
    private void CancelFuelEdit()
    {
        if (IsWritingData) return;
        CancelFuelEditCore(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedFuel))]
    private async Task DeleteSelectedFuelAsync()
    {
        if (SelectedVehicle is null || SelectedFuel is null)
        {
            return;
        }

        var selected = SelectedFuel;
        if (!await ConfirmEntryDeleteAsync(selected.AccessibleLabel,
                () => ReferenceEquals(selected, SelectedFuel) && GetSelectedFuelModel() is not null, DesktopFocusTarget.FuelList))
            return;

        var rollbackDataSet = CloneDataSet(_dataSet);
        _dataSet.FuelEntries.RemoveAll(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, selected.Id, StringComparison.Ordinal));
        var commit = await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                FuelTabIndex,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => FuelEditorStatus = status,
                failureFocus: DesktopFocusTarget.FuelList,
                failurePrefix: LO("FuelEditor.Persistence.DeleteFailed"));
        if (!commit.Committed)
        {
            return;
        }
        FuelEditorStatus = commit.RefreshWarning ?? LO("FuelEditor.Status.Deleted");
        RequestFocus(DesktopFocusTarget.FuelList);
    }

    [RelayCommand(CanExecute = nameof(CanCreateMaintenance))]
    private void CreateMaintenance()
    {
        if (SelectedVehicle is null)
        {
            return;
        }

        _editingMaintenanceId = null;
        MaintenanceEditorTitle = string.Empty;
        MaintenanceEditorIntervalDistance = string.Empty;
        MaintenanceEditorIntervalMonths = string.Empty;
        MaintenanceEditorLastServiceDate = string.Empty;
        MaintenanceEditorLastServiceOdometer = string.Empty;
        MaintenanceEditorIsActive = true;
        MaintenanceEditorNote = string.Empty;
        MaintenanceEditorStatus = LO("MaintenanceEditor.Status.CreatePrompt");
        IsEditingMaintenance = true;
        SelectedVehicleTabIndex = MaintenanceTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.Maintenance, DesktopFocusTarget.MaintenanceList);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedMaintenance))]
    private void EditSelectedMaintenance()
    {
        var plan = GetSelectedMaintenanceModel();
        if (plan is null)
        {
            return;
        }

        _editingMaintenanceId = plan.Id;
        MaintenanceEditorTitle = plan.Title;
        MaintenanceEditorIntervalDistance = FormatCanonicalDistanceForEditor(plan.IntervalKm);
        MaintenanceEditorIntervalMonths = plan.IntervalMonths;
        MaintenanceEditorLastServiceDate = FormatCanonicalDateForEditor(plan.LastServiceDate);
        MaintenanceEditorLastServiceOdometer = FormatCanonicalOdometerForEditor(plan.LastServiceOdometer);
        MaintenanceEditorIsActive = plan.IsActive;
        MaintenanceEditorNote = plan.Note;
        MaintenanceEditorStatus = LO("MaintenanceEditor.Status.EditPrompt");
        IsEditingMaintenance = true;
        SelectedVehicleTabIndex = MaintenanceTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.Maintenance, DesktopFocusTarget.MaintenanceList);
    }

    [RelayCommand(CanExecute = nameof(CanSaveMaintenance))]
    private async Task SaveMaintenanceAsync()
    {
        if (IsWritingData || !CanSaveMaintenance) return;
        if (SelectedVehicle is null)
        {
            return;
        }

        var title = (MaintenanceEditorTitle ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            MaintenanceEditorStatus = LO("MaintenanceEditor.Validation.TitleRequired");
            RequestFocus(DesktopFocusTarget.MaintenanceEditorTitle);
            return;
        }

        var intervalDistanceText = (MaintenanceEditorIntervalDistance ?? string.Empty).Trim();
        var intervalMonthsText = (MaintenanceEditorIntervalMonths ?? string.Empty).Trim();
        var intervalKm = string.Empty;
        var intervalMonths = LegacyVehicleValueNormalization.NormalizePositiveInteger(intervalMonthsText);
        var lastServiceDateText = (MaintenanceEditorLastServiceDate ?? string.Empty).Trim();
        var hasLastServiceDate = TryNormalizeEditorDateToCanonical(lastServiceDateText, allowEmpty: true, out var lastServiceDate);
        var lastServiceOdometerText = (MaintenanceEditorLastServiceOdometer ?? string.Empty).Trim();
        var lastServiceOdometer = string.Empty;

        if (!TryNormalizeEditorPositiveDistanceToKilometers(intervalDistanceText, allowEmpty: true, out intervalKm))
        {
            MaintenanceEditorStatus = LWF("MaintenanceEditor.Validation.IntervalDistanceInvalid", CurrentDistanceUnitLabel);
            RequestFocus(DesktopFocusTarget.MaintenanceEditorIntervalDistance);
            return;
        }

        if (intervalKm.Length == 0 && intervalMonths.Length == 0)
        {
            MaintenanceEditorStatus = LO("MaintenanceEditor.Validation.IntervalRequired");
            RequestFocus(DesktopFocusTarget.MaintenanceEditorIntervalDistance);
            return;
        }

        if (intervalMonthsText.Length > 0 && intervalMonths.Length == 0)
        {
            MaintenanceEditorStatus = LO("MaintenanceEditor.Validation.IntervalMonthsInvalid");
            RequestFocus(DesktopFocusTarget.MaintenanceEditorIntervalMonths);
            return;
        }

        if (!hasLastServiceDate)
        {
            MaintenanceEditorStatus = LWF("MaintenanceEditor.Validation.LastServiceDateInvalid", CurrentDateExample);
            RequestFocus(DesktopFocusTarget.MaintenanceEditorLastServiceDate);
            return;
        }

        if (intervalMonths.Length > 0 && lastServiceDate.Length == 0)
        {
            MaintenanceEditorStatus = LWF("MaintenanceEditor.Validation.LastServiceDateRequired", CurrentDateExample);
            RequestFocus(DesktopFocusTarget.MaintenanceEditorLastServiceDate);
            return;
        }

        if (!TryNormalizeEditorDistanceToKilometers(lastServiceOdometerText, allowEmpty: true, out lastServiceOdometer))
        {
            MaintenanceEditorStatus = LWF("MaintenanceEditor.Validation.LastServiceOdometerInvalid", CurrentDistanceUnitLabel);
            RequestFocus(DesktopFocusTarget.MaintenanceEditorLastServiceOdometer);
            return;
        }

        if (intervalKm.Length > 0 && lastServiceOdometer.Length == 0)
        {
            MaintenanceEditorStatus = LO("MaintenanceEditor.Validation.LastServiceOdometerRequired");
            RequestFocus(DesktopFocusTarget.MaintenanceEditorLastServiceOdometer);
            return;
        }

        var maintenanceId = _editingMaintenanceId ?? GenerateLegacyId(_dataSet.MaintenancePlans.Select(item => item.Id));
        var updatedPlan = new MaintenancePlan(
            maintenanceId,
            SelectedVehicle.Id,
            title,
            intervalKm,
            intervalMonths,
            lastServiceDate,
            lastServiceOdometer,
            MaintenanceEditorIsActive,
            (MaintenanceEditorNote ?? string.Empty).Trim());

        var rollbackDataSet = CloneDataSet(_dataSet);
        var wasNew = _editingMaintenanceId is null;
        UpsertMaintenancePlan(updatedPlan);
        var commit = await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                MaintenanceTabIndex,
                maintenanceId: maintenanceId,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => MaintenanceEditorStatus = status,
                failureFocus: DesktopFocusTarget.MaintenanceEditorTitle,
                failurePrefix: LO("MaintenanceEditor.Persistence.SaveFailed"));
        if (!commit.Committed)
        {
            return;
        }

        CancelMaintenanceEditCore(clearStatus: false);
        MaintenanceEditorStatus = commit.RefreshWarning ?? (wasNew
            ? LO("MaintenanceEditor.Status.Created")
            : LO("MaintenanceEditor.Status.Updated"));
        RequestFocus(DesktopFocusTarget.MaintenanceList);
    }

    [RelayCommand(CanExecute = nameof(CanCancelMaintenanceEdit))]
    private void CancelMaintenanceEdit()
    {
        if (IsWritingData) return;
        CancelMaintenanceEditCore(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedMaintenance))]
    private async Task DeleteSelectedMaintenanceAsync()
    {
        if (SelectedVehicle is null || SelectedMaintenance is null)
        {
            return;
        }

        var selected = SelectedMaintenance;
        if (!await ConfirmEntryDeleteAsync(selected.AccessibleLabel,
                () => ReferenceEquals(selected, SelectedMaintenance) && GetSelectedMaintenanceModel() is not null, DesktopFocusTarget.MaintenanceList))
            return;

        var rollbackDataSet = CloneDataSet(_dataSet);
        _dataSet.MaintenancePlans.RemoveAll(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, selected.Id, StringComparison.Ordinal));
        var commit = await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                MaintenanceTabIndex,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => MaintenanceEditorStatus = status,
                failureFocus: DesktopFocusTarget.MaintenanceList,
                failurePrefix: LO("MaintenanceEditor.Persistence.DeleteFailed"));
        if (!commit.Committed)
        {
            return;
        }
        MaintenanceEditorStatus = commit.RefreshWarning ?? LO("MaintenanceEditor.Status.Deleted");
        RequestFocus(DesktopFocusTarget.MaintenanceList);
    }

    [RelayCommand(CanExecute = nameof(CanCompleteSelectedMaintenance))]
    private async Task CompleteSelectedMaintenanceAsync()
    {
        var plan = GetSelectedMaintenanceModel();
        if (SelectedVehicle is null || plan is null)
        {
            return;
        }

        var todayText = VehimapValueParser.FormatCanonicalEventDate(DateOnly.FromDateTime(DateTime.Today));
        var currentOdometer = GetCompletionOdometer(plan);

        var message = await ApplyMaintenanceCompletionAsync(new MaintenanceCompletionDialogResult(
            todayText,
            currentOdometer,
            AddHistory: false,
            HistoryCost: string.Empty,
            HistoryNote: string.Empty));
        MaintenanceEditorStatus = message;
    }

    internal MaintenanceCompletionDialogViewModel? BuildMaintenanceCompletionDialogViewModel()
    {
        var plan = GetSelectedMaintenanceModel();
        if (SelectedVehicle is null || plan is null)
        {
            return null;
        }

        var completedDate = FormatDateForDisplay(DateOnly.FromDateTime(DateTime.Today));
        var completedOdometer = GetCompletionOdometer(plan);

        return new MaintenanceCompletionDialogViewModel(
            SelectedVehicle.Name,
            plan.Title,
            SelectedMaintenance?.Status ?? LO("MaintenanceCompletion.Status.Unavailable"),
            !string.IsNullOrWhiteSpace(plan.IntervalKm),
            completedDate,
            FormatCanonicalOdometerForEditor(completedOdometer),
            CurrentCulturePreferences,
            CurrentUnitPreferences,
            DesktopLocalization.LiveLocalizer, currency: CurrentSupportedSettings.Currency)
        {
            SourcePlan = plan,
            CommitAsync = CommitMaintenanceCompletionAsync
        };
    }

    internal async Task<string> ApplyMaintenanceCompletionAsync(MaintenanceCompletionDialogResult completion)
    {
        var outcome = await CommitMaintenanceCompletionAsync(completion);
        if (outcome.Saved) RequestFocus(DesktopFocusTarget.MaintenanceList);
        return outcome.Message;
    }

    private async Task<MaintenanceCompletionOutcome> CommitMaintenanceCompletionAsync(MaintenanceCompletionDialogResult completion)
    {
        if (BlockActionDuringWrite()) return new(false, ShellStatus);
        var plan = GetSelectedMaintenanceModel();
        if (IsWorkspaceNavigationLocked || _dataRoot is null ||
            completion.SourcePlan is not null && !ReferenceEquals(plan, completion.SourcePlan))
            return new(false, LO("MaintenanceCompletion.Status.PlanChanged"));
        if (SelectedVehicle is null || plan is null)
        {
            return new(false, LO("MaintenanceCompletion.Status.SelectPlanFirst"));
        }

        if (!plan.IsActive)
        {
            return new(false, LO("MaintenanceCompletion.Status.ReactivateFirst"));
        }

        if (!VehimapValueParser.TryParseEventDate(completion.CompletedDate, out var completedDate))
        {
            return new(false, LWF("MaintenanceCompletion.Validation.CompletedDate", CurrentDateExample));
        }

        if (VehimapValueParser.TryParseEventDate(plan.LastServiceDate, out var previousDate) && completedDate < previousDate)
            return new(false, LWF("MaintenanceCompletion.Validation.BeforeLastDate", FormatDateForDisplay(previousDate)));

        var completedOdometer = (completion.CompletedOdometer ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(completedOdometer))
        {
            if (!VehimapValueParser.TryParseOdometer(completedOdometer, out var parsedOdometer))
            {
                return new(false, LWF("MaintenanceCompletion.Validation.CompletedOdometerNumber", CurrentDistanceUnitLabel));
            }

            if (VehimapValueParser.TryParseOdometer(plan.LastServiceOdometer, out var previousKm) && parsedOdometer < previousKm)
                return new(false, LWF("MaintenanceCompletion.Validation.BeforeLastOdometer",
                    $"{FormatCanonicalOdometerForEditor(plan.LastServiceOdometer)} {CurrentDistanceUnitLabel}"));

            completedOdometer = parsedOdometer.ToString(CultureInfo.InvariantCulture);
        }
        else if (!string.IsNullOrWhiteSpace(plan.IntervalKm))
        {
            return new(false, LO("MaintenanceCompletion.Validation.CompletedOdometerRequired"));
        }

        var historyCost = completion.AddHistory ? (completion.HistoryCost ?? string.Empty).Trim() : string.Empty;
        if (!string.IsNullOrWhiteSpace(historyCost))
        {
            if (!VehimapValueParser.TryParseMoney(historyCost, out var parsedCost) || parsedCost < 0m)
            {
                return new(false, LO("MaintenanceCompletion.Validation.HistoryCost"));
            }

            historyCost = parsedCost.ToString("0.##", CultureInfo.InvariantCulture);
        }

        var completedDateText = VehimapValueParser.FormatCanonicalEventDate(completedDate);
        var updatedPlan = plan with
        {
            LastServiceDate = completedDateText,
            LastServiceOdometer = string.IsNullOrWhiteSpace(completedOdometer) ? plan.LastServiceOdometer : completedOdometer,
            IsActive = true
        };

        var rollbackDataSet = CloneDataSet(_dataSet);
        UpsertMaintenancePlan(updatedPlan);

        if (completion.AddHistory)
        {
            var historyNote = string.IsNullOrWhiteSpace(completion.HistoryNote)
                ? LO("MaintenanceCompletion.Status.HistoryNoteDefault")
                : completion.HistoryNote.Trim();
            UpsertHistoryEntry(new VehicleHistoryEntry(
                GenerateLegacyId(_dataSet.HistoryEntries.Select(item => item.Id)),
                updatedPlan.VehicleId,
                completedDateText,
                updatedPlan.Title,
                completedOdometer,
                historyCost,
                historyNote));
        }

        var commit = await PersistDataAndRestoreSelectionAsync(
                updatedPlan.VehicleId,
                MaintenanceTabIndex,
                maintenanceId: updatedPlan.Id,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => MaintenanceEditorStatus = status,
                failurePrefix: LO("MaintenanceCompletion.Persistence.SaveFailed"));
        if (!commit.Committed)
        {
            return new(false, MaintenanceEditorStatus);
        }

        var odometerMessage = string.IsNullOrWhiteSpace(updatedPlan.LastServiceOdometer)
            ? LO("MaintenanceCompletion.Status.OdometerEmpty")
            : LWF("MaintenanceCompletion.Status.OdometerValue", FormatCanonicalOdometerForEditor(updatedPlan.LastServiceOdometer), CurrentDistanceUnitLabel);
        var historyMessage = completion.AddHistory
            ? LO("MaintenanceCompletion.Status.HistoryAddedSuffix")
            : string.Empty;
        var message = commit.RefreshWarning ?? LWF("MaintenanceCompletion.Status.Completed", FormatDateForDisplay(completedDate), odometerMessage, historyMessage);
        MaintenanceEditorStatus = message;
        return new(true, message);
    }

    private VehicleHistoryEntry? GetSelectedHistoryModel()
    {
        if (SelectedHistory is null)
        {
            return null;
        }

        return _dataSet.HistoryEntries.FirstOrDefault(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, SelectedHistory.Id, StringComparison.Ordinal));
    }

    private FuelEntry? GetSelectedFuelModel()
    {
        if (SelectedFuel is null)
        {
            return null;
        }

        return _dataSet.FuelEntries.FirstOrDefault(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, SelectedFuel.Id, StringComparison.Ordinal));
    }

    private MaintenancePlan? GetSelectedMaintenanceModel()
    {
        if (SelectedMaintenance is null)
        {
            return null;
        }

        return _dataSet.MaintenancePlans.FirstOrDefault(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, SelectedMaintenance.Id, StringComparison.Ordinal));
    }

    private string GetCompletionOdometer(MaintenancePlan plan)
    {
        // A service completed without a history entry can be newer than the last trip.
        var current = LegacyTimelineService.GetCurrentOdometer(_dataSet, plan.VehicleId);
        if (current.HasValue && (!VehimapValueParser.TryParseOdometer(plan.LastServiceOdometer, out var last)
                                 || current.Value >= last))
        {
            return current.Value.ToString(CultureInfo.InvariantCulture);
        }

        return plan.LastServiceOdometer;
    }

    private void UpsertHistoryEntry(VehicleHistoryEntry updatedEntry)
    {
        var index = _dataSet.HistoryEntries.FindIndex(item => string.Equals(item.Id, updatedEntry.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            _dataSet.HistoryEntries[index] = updatedEntry;
        }
        else
        {
            _dataSet.HistoryEntries.Add(updatedEntry);
        }
    }

    private void UpsertFuelEntry(FuelEntry updatedEntry)
    {
        var index = _dataSet.FuelEntries.FindIndex(item => string.Equals(item.Id, updatedEntry.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            _dataSet.FuelEntries[index] = updatedEntry;
        }
        else
        {
            _dataSet.FuelEntries.Add(updatedEntry);
        }
    }

    private void UpsertMaintenancePlan(MaintenancePlan updatedPlan)
    {
        var index = _dataSet.MaintenancePlans.FindIndex(item => string.Equals(item.Id, updatedPlan.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            _dataSet.MaintenancePlans[index] = updatedPlan;
        }
        else
        {
            _dataSet.MaintenancePlans.Add(updatedPlan);
        }
    }

    private void CancelHistoryEditCore(bool clearStatus)
    {
        _editingHistoryId = null;
        IsEditingHistory = false;
        HistoryWorkspace.IsRecordingUnplannedRepair = false;
        HistoryEditorDate = string.Empty;
        HistoryEditorType = string.Empty;
        HistoryEditorOdometer = string.Empty;
        HistoryEditorCost = string.Empty;
        HistoryEditorNote = string.Empty;
        if (clearStatus)
        {
            HistoryEditorStatus = string.Empty;
        }
    }

    private void CancelFuelEditCore(bool clearStatus)
    {
        _editingFuelId = null;
        IsEditingFuel = false;
        FuelEditorDate = string.Empty;
        FuelEditorFuelType = string.Empty;
        FuelEditorFuelDetail = string.Empty;
        FuelEditorStation = string.Empty;
        FuelEditorVolume = string.Empty;
        FuelEditorTotalCost = string.Empty;
        FuelEditorOdometer = string.Empty;
        FuelEditorFullTank = true;
        FuelEditorNote = string.Empty;
        if (clearStatus)
        {
            FuelEditorStatus = string.Empty;
        }
    }

    private void CancelMaintenanceEditCore(bool clearStatus)
    {
        _editingMaintenanceId = null;
        IsEditingMaintenance = false;
        MaintenanceEditorTitle = string.Empty;
        MaintenanceEditorIntervalDistance = string.Empty;
        MaintenanceEditorIntervalMonths = string.Empty;
        MaintenanceEditorLastServiceDate = string.Empty;
        MaintenanceEditorLastServiceOdometer = string.Empty;
        MaintenanceEditorIsActive = true;
        MaintenanceEditorNote = string.Empty;
        if (clearStatus)
        {
            MaintenanceEditorStatus = string.Empty;
        }
    }
}
