// SPDX-License-Identifier: GPL-3.0-or-later
using CommunityToolkit.Mvvm.Input;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;

namespace Vehimap.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly VehicleStarterBundleService _vehicleStarterBundleService = new(DesktopLocalization.LiveLocalizer);
    private string? _editingVehicleId;
    private string? _pendingVehicleStarterBundleOfferVehicleId;
    private DesktopFocusTarget? _nextVehicleEditorReturnFocusTarget;

    internal event EventHandler<VehicleEditorDialogRequest>? VehicleEditorDialogRequested;

    public bool CanCreateVehicle => CanUseDataActions;

    public bool CanEditSelectedVehicle => SelectedVehicle is not null && !HasPendingEdits;

    public bool CanDeleteSelectedVehicle => SelectedVehicle is not null && !HasPendingEdits;

    public bool CanSaveVehicle => VehicleDetailWorkspace.IsEditingVehicle;

    public bool CanCancelVehicleEdit => VehicleDetailWorkspace.IsEditingVehicle;

    public bool CanOpenVehicleStarterBundle => SelectedVehicle is not null && !HasPendingEdits;

    private void SetVehicleEditingState(bool value)
    {
        VehicleDetailWorkspace.SetVehicleEditingState(value, _editingVehicleId is null);
        OnPropertyChanged(nameof(CanCreateVehicle));
        OnPropertyChanged(nameof(CanEditSelectedVehicle));
        OnPropertyChanged(nameof(CanDeleteSelectedVehicle));
        OnPropertyChanged(nameof(CanSaveVehicle));
        OnPropertyChanged(nameof(CanCancelVehicleEdit));
        OnPropertyChanged(nameof(CanOpenSelectedVehicleCosts));
        OnPropertyChanged(nameof(CanOpenVehicleStarterBundle));
        CreateVehicleCommand.NotifyCanExecuteChanged();
        EditSelectedVehicleCommand.NotifyCanExecuteChanged();
        DeleteSelectedVehicleCommand.NotifyCanExecuteChanged();
        OpenSelectedVehicleCostsCommand.NotifyCanExecuteChanged();
        SaveVehicleCommand.NotifyCanExecuteChanged();
        CancelVehicleEditCommand.NotifyCanExecuteChanged();
        NotifyPendingEditStateChanged();
    }

    [RelayCommand(CanExecute = nameof(CanCreateVehicle))]
    private void CreateVehicle()
    {
        if (!CanCreateVehicle) return;
        _editingVehicleId = null;
        VehicleDetailWorkspace.VehicleEditorName = string.Empty;
        VehicleDetailWorkspace.VehicleEditorCategory = KnownValueOptions.DefaultVehicleCategory.Value;
        VehicleDetailWorkspace.VehicleEditorNote = string.Empty;
        VehicleDetailWorkspace.VehicleEditorMakeModel = string.Empty;
        VehicleDetailWorkspace.VehicleEditorPlate = string.Empty;
        VehicleDetailWorkspace.VehicleEditorYear = string.Empty;
        VehicleDetailWorkspace.VehicleEditorPower = string.Empty;
        VehicleDetailWorkspace.VehicleEditorLastTk = string.Empty;
        VehicleDetailWorkspace.VehicleEditorNextTk = string.Empty;
        VehicleDetailWorkspace.VehicleEditorGreenCardFrom = string.Empty;
        VehicleDetailWorkspace.VehicleEditorGreenCardTo = string.Empty;
        VehicleDetailWorkspace.VehicleEditorState = string.Empty;
        VehicleDetailWorkspace.VehicleEditorTags = string.Empty;
        VehicleDetailWorkspace.VehicleEditorPowertrain = string.Empty;
        VehicleDetailWorkspace.VehicleEditorClimateProfile = string.Empty;
        VehicleDetailWorkspace.VehicleEditorTimingDrive = string.Empty;
        VehicleDetailWorkspace.VehicleEditorTransmission = string.Empty;
        VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Status.CreatePrompt");
        SetVehicleEditingState(true);
        RequestVehicleEditorDialog();
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedVehicle))]
    private void EditSelectedVehicle()
    {
        var vehicle = GetSelectedVehicleModel();
        if (vehicle is null)
        {
            return;
        }

        var meta = GetSelectedVehicleMetaModel();
        _editingVehicleId = vehicle.Id;
        VehicleDetailWorkspace.VehicleEditorName = vehicle.Name;
        VehicleDetailWorkspace.VehicleEditorCategory = KnownValueOptions.NormalizeVehicleCategoryValue(vehicle.Category);
        VehicleDetailWorkspace.VehicleEditorNote = vehicle.VehicleNote;
        VehicleDetailWorkspace.VehicleEditorMakeModel = vehicle.MakeModel;
        VehicleDetailWorkspace.VehicleEditorPlate = vehicle.Plate;
        VehicleDetailWorkspace.VehicleEditorYear = vehicle.Year;
        VehicleDetailWorkspace.VehicleEditorPower = vehicle.Power;
        VehicleDetailWorkspace.VehicleEditorLastTk = VehicleDateService.FormatForDisplay(vehicle.LastTk, CurrentCulturePreferences);
        VehicleDetailWorkspace.VehicleEditorNextTk = VehicleDateService.FormatForDisplay(vehicle.NextTk, CurrentCulturePreferences);
        VehicleDetailWorkspace.VehicleEditorGreenCardFrom = VehicleDateService.FormatForDisplay(vehicle.GreenCardFrom, CurrentCulturePreferences);
        VehicleDetailWorkspace.VehicleEditorGreenCardTo = VehicleDateService.FormatForDisplay(vehicle.GreenCardTo, CurrentCulturePreferences);
        VehicleDetailWorkspace.VehicleEditorState = KnownValueOptions.NormalizeVehicleStateValue(meta?.State);
        VehicleDetailWorkspace.VehicleEditorTags = meta?.Tags ?? string.Empty;
        VehicleDetailWorkspace.VehicleEditorPowertrain = KnownValueOptions.NormalizeVehiclePowertrainValue(meta?.Powertrain);
        VehicleDetailWorkspace.VehicleEditorClimateProfile = KnownValueOptions.NormalizeVehicleClimateProfileValue(meta?.ClimateProfile);
        VehicleDetailWorkspace.VehicleEditorTimingDrive = KnownValueOptions.NormalizeVehicleTimingDriveValue(meta?.TimingDrive);
        VehicleDetailWorkspace.VehicleEditorTransmission = KnownValueOptions.NormalizeVehicleTransmissionValue(meta?.Transmission);
        VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Status.EditPrompt");
        SetVehicleEditingState(true);
        RequestVehicleEditorDialog();
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedVehicle))]
    private async Task DeleteSelectedVehicleAsync()
    {
        if (SelectedVehicle is null || _dataRoot is null)
        {
            return;
        }

        if (_confirmVehicleDeleteHandler is null)
        {
            return;
        }

        var vehicleId = SelectedVehicle.Id;
        var vehicleName = SelectedVehicle.Name;
        var confirmationMessage = BuildVehicleDeleteConfirmationMessage(SelectedVehicle);
        if (!await ConfirmDeletionAsync(_confirmVehicleDeleteHandler, confirmationMessage, () => true))
        {
            return;
        }

        var nextVehicleId = GetNextVisibleVehicleIdAfterDelete(vehicleId);
        var rollbackDataSet = CloneDataSet(_dataSet);
        _dataSet.Vehicles.RemoveAll(item => string.Equals(item.Id, vehicleId, StringComparison.Ordinal));
        _dataSet.HistoryEntries.RemoveAll(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        _dataSet.FuelEntries.RemoveAll(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        _dataSet.Records.RemoveAll(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        _dataSet.Reminders.RemoveAll(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        _dataSet.MaintenancePlans.RemoveAll(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        _dataSet.Repairs.RemoveAll(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        _dataSet.VehicleMetaEntries.RemoveAll(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));

        var commit = await PersistDataAndRestoreSelectionAsync(
                nextVehicleId ?? string.Empty,
                DetailTabIndex,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => VehicleDetailWorkspace.VehicleEditorStatus = status,
                failureFocus: DesktopFocusTarget.VehicleDetailPrimaryAction,
                requireVehicleSelection: false,
                failurePrefix: LFO("VehicleDelete.Persistence.DeleteFailed", vehicleName));
        if (!commit.Committed)
        {
            return;
        }

        var attachmentCleanupWarning = DeleteVehicleAttachments(vehicleId, rollbackDataSet.Records);

        var status = commit.RefreshWarning ?? LFO("VehicleDelete.Status.Deleted", vehicleName);
        if (!string.IsNullOrWhiteSpace(attachmentCleanupWarning))
        {
            status += $" {attachmentCleanupWarning}";
        }

        VehicleDetailWorkspace.VehicleEditorStatus = status;
        ShellStatus = status;
        SelectedVehicleTabIndex = DetailTabIndex;
        RequestFocus(DesktopFocusTarget.VehicleDetailPrimaryAction);
    }

    [RelayCommand(CanExecute = nameof(CanSaveVehicle))]
    private async Task SaveVehicleAsync()
    {
        if (IsWritingData || !CanSaveVehicle) return;
        if (_dataRoot is null)
        {
            return;
        }

        var name = (VehicleDetailWorkspace.VehicleEditorName ?? string.Empty).Trim();
        var category = KnownValueOptions.NormalizeVehicleCategoryValue(VehicleDetailWorkspace.VehicleEditorCategory);
        var makeModel = (VehicleDetailWorkspace.VehicleEditorMakeModel ?? string.Empty).Trim();
        var plate = (VehicleDetailWorkspace.VehicleEditorPlate ?? string.Empty).Trim().ToUpperInvariant();
        var year = (VehicleDetailWorkspace.VehicleEditorYear ?? string.Empty).Trim();
        var lastTkText = (VehicleDetailWorkspace.VehicleEditorLastTk ?? string.Empty).Trim();
        var nextTkText = (VehicleDetailWorkspace.VehicleEditorNextTk ?? string.Empty).Trim();
        var greenCardFromText = (VehicleDetailWorkspace.VehicleEditorGreenCardFrom ?? string.Empty).Trim();
        var greenCardToText = (VehicleDetailWorkspace.VehicleEditorGreenCardTo ?? string.Empty).Trim();
        var lastTk = VehicleDateService.NormalizeInput(lastTkText, CurrentCulturePreferences);
        var nextTk = VehicleDateService.NormalizeInput(nextTkText, CurrentCulturePreferences);
        var greenCardFrom = VehicleDateService.NormalizeInput(greenCardFromText, CurrentCulturePreferences);
        var greenCardTo = VehicleDateService.NormalizeInput(greenCardToText, CurrentCulturePreferences);

        if (string.IsNullOrWhiteSpace(name))
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.NameRequired");
            RequestFocus(DesktopFocusTarget.VehicleEditorName);
            return;
        }

        if (string.IsNullOrWhiteSpace(category))
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.CategoryRequired");
            RequestFocus(DesktopFocusTarget.VehicleEditorCategory);
            return;
        }

        if (string.IsNullOrWhiteSpace(makeModel))
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.MakeModelRequired");
            RequestFocus(DesktopFocusTarget.VehicleEditorMakeModel);
            return;
        }

        if (lastTkText.Length > 0 && lastTk.Length == 0)
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.LastTkInvalid");
            RequestFocus(DesktopFocusTarget.VehicleEditorLastTk);
            return;
        }

        if (nextTk.Length == 0)
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.NextTkRequired");
            RequestFocus(DesktopFocusTarget.VehicleEditorNextTk);
            return;
        }

        if (greenCardFromText.Length > 0 && greenCardFrom.Length == 0)
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.GreenCardFromInvalid");
            RequestFocus(DesktopFocusTarget.VehicleEditorGreenCardFrom);
            return;
        }

        if (greenCardToText.Length > 0 && greenCardTo.Length == 0)
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.GreenCardToInvalid");
            RequestFocus(DesktopFocusTarget.VehicleEditorGreenCardTo);
            return;
        }

        if (VehicleDateService.HasInvalidRange(greenCardFrom, greenCardTo))
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.GreenCardRangeInvalid");
            RequestFocus(DesktopFocusTarget.VehicleEditorGreenCardFrom);
            return;
        }

        if (year.Length > 0 && (year.Length != 4 || !year.All(char.IsDigit)))
        {
            VehicleDetailWorkspace.VehicleEditorStatus = LO("VehicleEditor.Validation.YearInvalid");
            RequestFocus(DesktopFocusTarget.VehicleEditorYear);
            return;
        }

        var vehicleId = _editingVehicleId ?? GenerateLegacyId(_dataSet.Vehicles.Select(item => item.Id));
        var existingMeta = _dataSet.VehicleMetaEntries.FirstOrDefault(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));

        var updatedVehicle = new Vehicle(
            vehicleId,
            name,
            LegacyVehicleValueNormalization.NormalizeCategory(category),
            (VehicleDetailWorkspace.VehicleEditorNote ?? string.Empty).Trim(),
            makeModel,
            plate,
            year,
            (VehicleDetailWorkspace.VehicleEditorPower ?? string.Empty).Trim(),
            lastTk,
            nextTk,
            greenCardFrom,
            greenCardTo);

        var rollbackDataSet = CloneDataSet(_dataSet);
        UpsertVehicle(updatedVehicle);
        UpsertVehicleMeta(BuildUpdatedVehicleMeta(vehicleId, existingMeta));

        var wasNew = _editingVehicleId is null;
        var commit = await PersistDataAndRestoreSelectionAsync(
                vehicleId,
                DetailTabIndex,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => VehicleDetailWorkspace.VehicleEditorStatus = status,
                failureFocus: DesktopFocusTarget.VehicleEditorName,
                failurePrefix: LO("VehicleDetail.Status.SaveFailedPrefix"));
        if (!commit.Committed)
        {
            return;
        }

        CancelVehicleEditCore(clearStatus: false);
        if (commit.RefreshWarning is null)
            SelectedVehicle = FindById(Vehicles, item => item.Id, vehicleId);
        _pendingVehicleStarterBundleOfferVehicleId = wasNew && commit.RefreshWarning is null ? vehicleId : null;

        VehicleDetailWorkspace.VehicleEditorStatus = commit.RefreshWarning ?? (wasNew
            ? LO("VehicleDetail.Status.NewVehicleSaved")
            : LO("VehicleDetail.Status.VehicleUpdated"));
        RequestFocus(DesktopFocusTarget.VehicleList);
    }

    [RelayCommand(CanExecute = nameof(CanCancelVehicleEdit))]
    private void CancelVehicleEdit()
    {
        if (IsWritingData) return;
        CancelVehicleEditCore(clearStatus: true);
    }

    internal void SetNextVehicleEditorReturnFocusTarget(DesktopFocusTarget target)
    {
        _nextVehicleEditorReturnFocusTarget = target;
    }

    private void RequestVehicleEditorDialog()
    {
        var returnFocusTarget = _nextVehicleEditorReturnFocusTarget ?? (_editingVehicleId is null
            ? DesktopFocusTarget.VehicleDetailCreateAction
            : DesktopFocusTarget.VehicleDetailPrimaryAction);
        _nextVehicleEditorReturnFocusTarget = null;
        VehicleEditorDialogRequested?.Invoke(this, new VehicleEditorDialogRequest(returnFocusTarget));
    }

    internal VehicleStarterBundlePreview BuildVehicleStarterBundlePreview(string vehicleId) =>
        _vehicleStarterBundleService.BuildPreview(_dataSet, vehicleId, DateOnly.FromDateTime(DateTime.Today));

    internal VehicleStarterBundlePreview BuildMaintenanceTemplatePreview(string vehicleId)
    {
        var preview = BuildVehicleStarterBundlePreview(vehicleId);
        var maintenanceItems = preview.Items
            .Where(item => item.Section == VehicleStarterBundleSection.Maintenance)
            .ToList();

        return new VehicleStarterBundlePreview(
            preview.VehicleId,
            preview.VehicleName,
            preview.ProfileLabel,
            maintenanceItems);
    }

    internal bool TryConsumePendingVehicleStarterBundleOffer(string vehicleId)
    {
        if (!string.Equals(_pendingVehicleStarterBundleOfferVehicleId, vehicleId, StringComparison.Ordinal))
        {
            return false;
        }

        _pendingVehicleStarterBundleOfferVehicleId = null;
        return true;
    }

    internal VehicleStarterBundleDialogViewModel BuildBundleDialog(
        VehicleStarterBundlePreview preview, bool maintenanceOnly, Func<bool> isCurrent)
    {
        var vehicle = GetSelectedVehicleModel();
        var root = _dataRoot;
        var dialog = maintenanceOnly
            ? VehicleStarterBundleDialogViewModel.CreateMaintenanceTemplates(preview, CurrentCulturePreferences, CurrentUnitPreferences)
            : new VehicleStarterBundleDialogViewModel(preview, CurrentCulturePreferences, CurrentUnitPreferences, CurrentCurrency);
        dialog.CommitAsync = items =>
        {
            if (!isCurrent() || root != _dataRoot || vehicle is null || vehicle.Id != preview.VehicleId
                || vehicle != GetSelectedVehicleModel() || IsRestoreSuspended)
                return Task.FromResult(new BundleSaveOutcome(false, LO("VehicleStarterBundle.Status.VehicleChanged")));

            return CommitBundleAsync(preview.VehicleId, items, maintenanceOnly);
        };
        return dialog;
    }

    private async Task<BundleSaveOutcome> CommitBundleAsync(
        string vehicleId, IReadOnlyList<VehicleStarterBundleTemplate> items, bool maintenanceOnly)
    {
        if (BlockActionDuringWrite()) return new(false, ShellStatus);
        if (!CanUseDataActions || _dataRoot is null)
            return new(false, LO("VehicleStarterBundle.Status.VehicleChanged"));
        if (items.Count == 0 || (maintenanceOnly && items.Any(item => item.Section != VehicleStarterBundleSection.Maintenance)))
            return new(false, LO(maintenanceOnly ? "MaintenanceTemplates.Status.NoSelectedItems" : "VehicleStarterBundle.Status.NoSelectedItems"));

        // Check the whole selection before touching the session. A duplicate must
        // not silently discard a user's changes or partially apply the bundle.
        if (VehicleStarterBundleService.FindDuplicateIndex(_dataSet, vehicleId, items) is { } duplicate)
            return new(false, LFO("VehicleStarterBundle.Validation.Duplicate", items[duplicate].Title), duplicate);

        var rollback = CloneDataSet(_dataSet);
        foreach (var item in items)
        {
            switch (item.Section)
            {
                case VehicleStarterBundleSection.Maintenance:
                    _dataSet.MaintenancePlans.Add(new MaintenancePlan(
                        GenerateLegacyId(_dataSet.MaintenancePlans.Select(entry => entry.Id)), vehicleId,
                        item.Title, item.IntervalKm, item.IntervalMonths, string.Empty, string.Empty, true, item.Note));
                    break;
                case VehicleStarterBundleSection.Record:
                    _dataSet.Records.Add(new VehicleRecord(
                        GenerateLegacyId(_dataSet.Records.Select(entry => entry.Id)), vehicleId,
                        item.RecordType, item.Title, item.Provider, item.ValidFrom, item.ValidTo, item.Price,
                        VehicleRecordAttachmentMode.Managed, string.Empty, item.Note));
                    break;
                case VehicleStarterBundleSection.Reminder:
                    _dataSet.Reminders.Add(new VehicleReminder(
                        GenerateLegacyId(_dataSet.Reminders.Select(entry => entry.Id)), vehicleId,
                        item.Title, item.DueDate, item.ReminderDays, item.RepeatMode, item.Note));
                    break;
            }
        }

        string? status = null;
        var saved = await PersistDataAndRestoreSelectionAsync(
            vehicleId, maintenanceOnly ? MaintenanceTabIndex : DetailTabIndex,
            rollbackDataSet: rollback,
            setFailureStatus: message => status = message,
            failurePrefix: LO(maintenanceOnly ? "MaintenanceTemplates.Status.SaveFailedPrefix" : "VehicleStarterBundle.Status.SaveFailedPrefix"));
        if (!saved.Committed) return new(false, status ?? LO("Persistence.GenericSaveFailed"));
        if (saved.RefreshWarning is not null) return new(true, saved.RefreshWarning);
        if (maintenanceOnly) return new(true, FormatPlural("MaintenanceTemplates.Status.Added", items.Count, items.Count));

        var parts = new List<string>();
        foreach (var section in items.GroupBy(item => item.Section))
        {
            var key = section.Key switch
            {
                VehicleStarterBundleSection.Maintenance => "VehicleStarterBundle.Status.AddedPart.Maintenance",
                VehicleStarterBundleSection.Record => "VehicleStarterBundle.Status.AddedPart.Record",
                _ => "VehicleStarterBundle.Status.AddedPart.Reminder"
            };
            parts.Add(FormatPlural(key, section.Count(), section.Count()));
        }
        return new(true, FormatPlural("VehicleStarterBundle.Status.Added", items.Count, items.Count, string.Join(", ", parts)));
    }

    internal void SetVehicleStarterBundleStatus(string message)
    {
        VehicleDetailWorkspace.VehicleEditorStatus = message;
    }

    private Vehicle? GetSelectedVehicleModel()
    {
        if (SelectedVehicle is null)
        {
            return null;
        }

        return _dataSet.Vehicles.FirstOrDefault(item => string.Equals(item.Id, SelectedVehicle.Id, StringComparison.Ordinal));
    }

    private VehicleMeta? GetSelectedVehicleMetaModel()
    {
        if (SelectedVehicle is null)
        {
            return null;
        }

        return _dataSet.VehicleMetaEntries.FirstOrDefault(item => string.Equals(item.VehicleId, SelectedVehicle.Id, StringComparison.Ordinal));
    }

    private string BuildVehicleDeleteConfirmationMessage(VehicleListItemViewModel vehicle)
    {
        var vehicleId = vehicle.Id;
        var historyCount = _dataSet.HistoryEntries.Count(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        var fuelCount = _dataSet.FuelEntries.Count(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        var recordCount = _dataSet.Records.Count(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        var reminderCount = _dataSet.Reminders.Count(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        var maintenanceCount = _dataSet.MaintenancePlans.Count(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        var repairCount = _dataSet.Repairs.Count(item => item.VehicleId == vehicleId);

        return string.Join(
            Environment.NewLine,
            [
                LFO("VehicleDelete.Confirmation.Question", DeleteVehicleLabel(vehicle)),
                string.Empty,
                LO("VehicleDelete.Confirmation.EvidenceHeading"),
                FormatPlural("VehicleDelete.Confirmation.HistoryCount", historyCount, historyCount),
                FormatPlural("VehicleDelete.Confirmation.FuelCount", fuelCount, fuelCount),
                FormatPlural("VehicleDelete.Confirmation.RecordCount", recordCount, recordCount),
                FormatPlural("VehicleDelete.Confirmation.ReminderCount", reminderCount, reminderCount),
                FormatPlural("VehicleDelete.Confirmation.MaintenanceCount", maintenanceCount, maintenanceCount),
                FormatPlural("VehicleDelete.Confirmation.RepairCount", repairCount, repairCount),
                string.Empty,
                LO("VehicleDelete.Confirmation.AttachmentWarning"),
                string.Empty,
                LO("VehicleDelete.Confirmation.Irreversible")
            ]);
    }

    private string? GetNextVisibleVehicleIdAfterDelete(string vehicleId)
    {
        var selectedIndex = Vehicles.ToList().FindIndex(item => string.Equals(item.Id, vehicleId, StringComparison.Ordinal));
        if (selectedIndex < 0)
        {
            return _dataSet.Vehicles.FirstOrDefault(item => !string.Equals(item.Id, vehicleId, StringComparison.Ordinal))?.Id;
        }

        if (selectedIndex + 1 < Vehicles.Count)
        {
            return Vehicles[selectedIndex + 1].Id;
        }

        if (selectedIndex > 0)
        {
            return Vehicles[selectedIndex - 1].Id;
        }

        return _dataSet.Vehicles.FirstOrDefault(item => !string.Equals(item.Id, vehicleId, StringComparison.Ordinal))?.Id;
    }

    private string? DeleteVehicleAttachments(string vehicleId, IReadOnlyList<VehicleRecord> previousRecords)
    {
        if (_dataRoot is null || string.IsNullOrWhiteSpace(vehicleId))
        {
            return null;
        }

        try
        {
            if (vehicleId.Contains('/') || vehicleId.Contains('\\'))
            {
                return LO("VehicleDelete.AttachmentCleanup.UnsafePath");
            }

            // The folder may also contain other vehicles' attachments or external files.
            var folder = $"attachments/{vehicleId}";
            var candidates = previousRecords
                .Where(r => r.VehicleId == vehicleId && HasManagedCopy(r))
                .Select(r => NormalizeManagedRelativePath(r.FilePath))
                .Where(path => path.StartsWith(folder + "/", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (candidates.Length == 0) return null;
            _session.RunAttachmentCleanup(() =>
            {
                var directory = ResolveManagedAttachmentAbsolutePath(folder);
                foreach (var path in candidates)
                    DeleteUnusedAttachment(path, previousRecords);
                if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                    Directory.Delete(directory);
            });

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or InvalidDataException or System.Data.Common.DbException)
        {
            return LO("RecordEditor.Persistence.CleanupPending");
        }
    }

    private VehicleMeta? BuildUpdatedVehicleMeta(string vehicleId, VehicleMeta? existingMeta)
    {
        var updatedMeta = new VehicleMeta(
            vehicleId,
            KnownValueOptions.NormalizeVehicleStateValue(VehicleDetailWorkspace.VehicleEditorState),
            LegacyVehicleMetaNormalization.NormalizeTagList(VehicleDetailWorkspace.VehicleEditorTags),
            KnownValueOptions.NormalizeVehiclePowertrainValue(VehicleDetailWorkspace.VehicleEditorPowertrain),
            KnownValueOptions.NormalizeVehicleClimateProfileValue(VehicleDetailWorkspace.VehicleEditorClimateProfile),
            KnownValueOptions.NormalizeVehicleTimingDriveValue(VehicleDetailWorkspace.VehicleEditorTimingDrive),
            KnownValueOptions.NormalizeVehicleTransmissionValue(VehicleDetailWorkspace.VehicleEditorTransmission));

        if (string.IsNullOrWhiteSpace(updatedMeta.State)
            && string.IsNullOrWhiteSpace(updatedMeta.Tags)
            && string.IsNullOrWhiteSpace(updatedMeta.Powertrain)
            && string.IsNullOrWhiteSpace(updatedMeta.ClimateProfile)
            && string.IsNullOrWhiteSpace(updatedMeta.TimingDrive)
            && string.IsNullOrWhiteSpace(updatedMeta.Transmission))
        {
            return null;
        }

        return updatedMeta;
    }

    private void UpsertVehicle(Vehicle updatedVehicle)
    {
        var index = _dataSet.Vehicles.FindIndex(item => string.Equals(item.Id, updatedVehicle.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            _dataSet.Vehicles[index] = updatedVehicle;
        }
        else
        {
            _dataSet.Vehicles.Add(updatedVehicle);
        }
    }

    private void UpsertVehicleMeta(VehicleMeta? updatedMeta)
    {
        if (updatedMeta is null)
        {
            if (!string.IsNullOrWhiteSpace(_editingVehicleId))
            {
                _dataSet.VehicleMetaEntries.RemoveAll(item => string.Equals(item.VehicleId, _editingVehicleId, StringComparison.Ordinal));
            }

            return;
        }

        var index = _dataSet.VehicleMetaEntries.FindIndex(item => string.Equals(item.VehicleId, updatedMeta.VehicleId, StringComparison.Ordinal));
        if (index >= 0)
        {
            _dataSet.VehicleMetaEntries[index] = updatedMeta;
        }
        else
        {
            _dataSet.VehicleMetaEntries.Add(updatedMeta);
        }
    }

    private void CancelVehicleEditCore(bool clearStatus)
    {
        _editingVehicleId = null;
        SetVehicleEditingState(false);
        VehicleDetailWorkspace.VehicleEditorName = string.Empty;
        VehicleDetailWorkspace.VehicleEditorCategory = string.Empty;
        VehicleDetailWorkspace.VehicleEditorNote = string.Empty;
        VehicleDetailWorkspace.VehicleEditorMakeModel = string.Empty;
        VehicleDetailWorkspace.VehicleEditorPlate = string.Empty;
        VehicleDetailWorkspace.VehicleEditorYear = string.Empty;
        VehicleDetailWorkspace.VehicleEditorPower = string.Empty;
        VehicleDetailWorkspace.VehicleEditorLastTk = string.Empty;
        VehicleDetailWorkspace.VehicleEditorNextTk = string.Empty;
        VehicleDetailWorkspace.VehicleEditorGreenCardFrom = string.Empty;
        VehicleDetailWorkspace.VehicleEditorGreenCardTo = string.Empty;
        VehicleDetailWorkspace.VehicleEditorState = string.Empty;
        VehicleDetailWorkspace.VehicleEditorTags = string.Empty;
        VehicleDetailWorkspace.VehicleEditorPowertrain = string.Empty;
        VehicleDetailWorkspace.VehicleEditorClimateProfile = string.Empty;
        VehicleDetailWorkspace.VehicleEditorTimingDrive = string.Empty;
        VehicleDetailWorkspace.VehicleEditorTransmission = string.Empty;
        if (clearStatus)
        {
            VehicleDetailWorkspace.VehicleEditorStatus = string.Empty;
        }
    }

}
