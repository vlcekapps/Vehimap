// SPDX-License-Identifier: GPL-3.0-or-later
using CommunityToolkit.Mvvm.Input;
using System.Globalization;
using Vehimap.Application.Services;
using Vehimap.Desktop.ViewModels.Workspaces;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;

namespace Vehimap.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private const string ManagedAttachmentFallbackBaseName = "attachment";

    private string? _editingReminderId;
    private string? _editingRecordId;

    internal void HandleVehicleSelectionChanged()
    {
        CancelVehicleEditCore(clearStatus: true);
        CancelHistoryEditCore(clearStatus: true);
        CancelFuelEditCore(clearStatus: true);
        CancelReminderEditCore(clearStatus: true);
        CancelMaintenanceEditCore(clearStatus: true);
        CancelRecordEditCore(clearStatus: true);
        CreateVehicleCommand.NotifyCanExecuteChanged();
        EditSelectedVehicleCommand.NotifyCanExecuteChanged();
        DeleteSelectedVehicleCommand.NotifyCanExecuteChanged();
        OpenSelectedVehicleCostsCommand.NotifyCanExecuteChanged();
        CreateHistoryCommand.NotifyCanExecuteChanged();
        RecordUnplannedRepairCommand.NotifyCanExecuteChanged();
        CreateFuelCommand.NotifyCanExecuteChanged();
        CreateReminderCommand.NotifyCanExecuteChanged();
        AdvanceSelectedReminderCommand.NotifyCanExecuteChanged();
        CreateMaintenanceCommand.NotifyCanExecuteChanged();
        CompleteSelectedMaintenanceCommand.NotifyCanExecuteChanged();
        CreateRecordCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanCreateReminder))]
    private void CreateReminder()
    {
        if (SelectedVehicle is null)
        {
            return;
        }

        _editingReminderId = null;
        ReminderEditorTitle = string.Empty;
        ReminderEditorDueDate = string.Empty;
        ReminderEditorDays = "30";
        ReminderEditorRepeatMode = KnownValueOptions.DefaultReminderRepeatMode.Value;
        ReminderEditorNote = string.Empty;
        ReminderEditorStatus = LO("ReminderEditor.Status.CreatePrompt");
        IsEditingReminder = true;
        SelectedVehicleTabIndex = ReminderTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.Reminder, DesktopFocusTarget.ReminderList);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedReminder))]
    private void EditSelectedReminder()
    {
        var reminder = GetSelectedReminderModel();
        if (reminder is null)
        {
            return;
        }

        _editingReminderId = reminder.Id;
        ReminderEditorTitle = reminder.Title;
        ReminderEditorDueDate = FormatCanonicalDateForEditor(reminder.DueDate);
        ReminderEditorDays = reminder.ReminderDays;
        ReminderEditorRepeatMode = KnownValueOptions.NormalizeReminderRepeatModeValue(reminder.RepeatMode);
        ReminderEditorNote = reminder.Note;
        ReminderEditorStatus = LO("ReminderEditor.Status.EditPrompt");
        IsEditingReminder = true;
        SelectedVehicleTabIndex = ReminderTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.Reminder, DesktopFocusTarget.ReminderList);
    }

    [RelayCommand(CanExecute = nameof(CanSaveReminder))]
    private async Task SaveReminderAsync()
    {
        if (IsWritingData || !CanSaveReminder) return;
        if (SelectedVehicle is null || _dataRoot is null)
        {
            return;
        }

        var title = (ReminderEditorTitle ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            ReminderEditorStatus = LO("ReminderEditor.Validation.TitleRequired");
            RequestFocus(DesktopFocusTarget.ReminderEditorTitle);
            return;
        }

        var dueDateText = (ReminderEditorDueDate ?? string.Empty).Trim();
        if (!TryNormalizeEditorDateToCanonical(dueDateText, allowEmpty: false, out var dueDate))
        {
            ReminderEditorStatus = LWF("ReminderEditor.Validation.DueDateRequired", CurrentDateExample);
            RequestFocus(DesktopFocusTarget.ReminderEditorDueDate);
            return;
        }

        var reminderDaysText = (ReminderEditorDays ?? string.Empty).Trim();
        var reminderDays = LegacyVehicleValueNormalization.NormalizeReminderDays(reminderDaysText);
        if (reminderDays.Length == 0)
        {
            ReminderEditorStatus = LO("ReminderEditor.Validation.ReminderDaysInvalid");
            RequestFocus(DesktopFocusTarget.ReminderEditorDays);
            return;
        }

        var reminderId = _editingReminderId ?? GenerateLegacyId(_dataSet.Reminders.Select(item => item.Id));
        var updatedReminder = new VehicleReminder(
            reminderId,
            SelectedVehicle.Id,
            title,
            dueDate,
            reminderDays,
            KnownValueOptions.NormalizeReminderRepeatModeValue(ReminderEditorRepeatMode),
            (ReminderEditorNote ?? string.Empty).Trim());

        var rollbackDataSet = CloneDataSet(_dataSet);
        UpsertReminder(updatedReminder);
        var wasNew = _editingReminderId is null;

        if (!await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                ReminderTabIndex,
                reminderId: reminderId,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => ReminderEditorStatus = status,
                failureFocus: DesktopFocusTarget.ReminderEditorTitle,
                failurePrefix: LO("ReminderEditor.Persistence.SaveFailed")))
        {
            return;
        }

        CancelReminderEditCore(clearStatus: false);
        ReminderEditorStatus = wasNew
            ? LO("ReminderEditor.Status.Created")
            : LO("ReminderEditor.Status.Updated");
        RequestFocus(DesktopFocusTarget.ReminderList);
    }

    [RelayCommand(CanExecute = nameof(CanCancelReminderEdit))]
    private void CancelReminderEdit()
    {
        if (IsWritingData) return;
        CancelReminderEditCore(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedReminder))]
    private async Task DeleteSelectedReminderAsync()
    {
        if (SelectedVehicle is null || SelectedReminder is null)
        {
            return;
        }

        var selected = SelectedReminder;
        if (!await ConfirmEntryDeleteAsync(selected.AccessibleLabel,
                () => ReferenceEquals(selected, SelectedReminder) && GetSelectedReminderModel() is not null, DesktopFocusTarget.ReminderList))
            return;

        var rollbackDataSet = CloneDataSet(_dataSet);
        _dataSet.Reminders.RemoveAll(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, selected.Id, StringComparison.Ordinal));
        if (!await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                ReminderTabIndex,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => ReminderEditorStatus = status,
                failureFocus: DesktopFocusTarget.ReminderList,
                failurePrefix: LO("ReminderEditor.Persistence.DeleteFailed")))
        {
            return;
        }
        ReminderEditorStatus = LO("ReminderEditor.Status.Deleted");
        RequestFocus(DesktopFocusTarget.ReminderList);
    }

    [RelayCommand(CanExecute = nameof(CanAdvanceSelectedReminder))]
    private async Task AdvanceSelectedReminderAsync()
    {
        if (BlockActionDuringWrite() || SelectedVehicle is null)
        {
            return;
        }

        var reminder = GetSelectedReminderModel();
        if (!TryBuildNextReminderDueDate(reminder, out var nextDueDate))
        {
            ReminderEditorStatus = LO("ReminderEditor.Status.AdvanceUnavailable");
            RequestFocus(DesktopFocusTarget.ReminderList);
            return;
        }

        var nextDueDateText = VehimapValueParser.FormatCanonicalEventDate(nextDueDate);
        var updatedReminder = reminder! with { DueDate = nextDueDateText };
        var rollbackDataSet = CloneDataSet(_dataSet);
        UpsertReminder(updatedReminder);

        if (!await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                ReminderTabIndex,
                reminderId: updatedReminder.Id,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => ReminderEditorStatus = status,
                failureFocus: DesktopFocusTarget.ReminderList,
                failurePrefix: LO("ReminderEditor.Persistence.AdvanceFailed")))
        {
            return;
        }

        ReminderEditorStatus = LFO("ReminderEditor.Status.Advanced", FormatDateForDisplay(nextDueDate));
        RequestFocus(DesktopFocusTarget.ReminderList);
    }

    [RelayCommand(CanExecute = nameof(CanCreateRecord))]
    private void CreateRecord()
    {
        if (SelectedVehicle is null)
        {
            return;
        }

        _recordEditGeneration++;
        _editingRecordId = null;
        RecordEditorRecordType = KnownValueOptions.DefaultRecordType.Value;
        RecordEditorTitle = string.Empty;
        RecordEditorProvider = string.Empty;
        RecordEditorValidFrom = string.Empty;
        RecordEditorValidTo = string.Empty;
        RecordEditorPrice = string.Empty;
        SelectedRecordEditorAttachmentMode = VehicleRecordAttachmentMode.Managed;
        RecordEditorPathInput = string.Empty;
        RecordEditorStoredPath = string.Empty;
        RecordEditorResolvedPath = string.Empty;
        RecordEditorAvailability = LO("RecordEditor.AttachmentAvailability.ManagedImportPrompt");
        RecordEditorNote = string.Empty;
        RecordEditorStatus = LO("RecordEditor.Status.CreatePrompt");
        IsEditingRecord = true;
        SelectedVehicleTabIndex = RecordTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.Record, DesktopFocusTarget.RecordList);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedRecord))]
    private void EditSelectedRecord()
    {
        var record = GetSelectedRecordModel();
        if (record is null)
        {
            return;
        }

        BeginRecordEdit(record, preferManagedImport: false);
    }

    [RelayCommand(CanExecute = nameof(CanMoveSelectedRecordToManaged))]
    private void MoveSelectedRecordToManaged()
    {
        var record = GetSelectedRecordModel();
        if (record is null)
        {
            return;
        }

        BeginRecordEdit(record, preferManagedImport: true);
    }

    private int _recordEditGeneration;

    [RelayCommand(CanExecute = nameof(CanBrowseRecordAttachment))]
    private async Task BrowseRecordAttachmentAsync()
    {
        if (!IsEditingRecord || IsWritingData) return;
        var generation = _recordEditGeneration;
        bool IsCurrentDraft() => generation == _recordEditGeneration && IsEditingRecord && !IsWritingData;
        try
        {
            var filePath = await _filePickerService.PickFileAsync(
                IsRecordEditorManaged ? LO("RecordEditor.FileDialog.ManagedTitle") : LO("RecordEditor.FileDialog.ExternalTitle"));
            if (IsCurrentDraft() && !string.IsNullOrWhiteSpace(filePath))
                RecordEditorPathInput = filePath;
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (!IsCurrentDraft()) return;
            RecordEditorStatus = LO("RecordEditor.FileDialog.Failed");
            RequestFocus(DesktopFocusTarget.RecordEditorPathInput);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSaveRecord))]
    private async Task SaveRecordAsync()
    {
        if (IsWritingData || !CanSaveRecord) return;
        if (SelectedVehicle is null || _dataRoot is null)
        {
            return;
        }

        var title = (RecordEditorTitle ?? string.Empty).Trim();
        var recordTypeText = (RecordEditorRecordType ?? string.Empty).Trim();
        var recordType = KnownValueOptions.NormalizeRecordTypeValue(recordTypeText);
        if (string.IsNullOrWhiteSpace(recordTypeText))
        {
            RecordEditorStatus = LO("RecordEditor.Validation.TypeRequired");
            RequestFocus(DesktopFocusTarget.RecordEditorType);
            return;
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            RecordEditorStatus = LO("RecordEditor.Validation.TitleRequired");
            RequestFocus(DesktopFocusTarget.RecordEditorTitle);
            return;
        }

        var validFromText = (RecordEditorValidFrom ?? string.Empty).Trim();
        var validToText = (RecordEditorValidTo ?? string.Empty).Trim();
        var validFrom = LegacyVehicleValueNormalization.NormalizeMonthYear(validFromText);
        var validTo = LegacyVehicleValueNormalization.NormalizeMonthYear(validToText);
        var priceText = (RecordEditorPrice ?? string.Empty).Trim();
        var price = string.Empty;

        if (validFromText.Length > 0 && validFrom.Length == 0)
        {
            RecordEditorStatus = LO("RecordEditor.Validation.ValidFromInvalid");
            RequestFocus(DesktopFocusTarget.RecordEditorValidFrom);
            return;
        }

        if (validToText.Length > 0 && validTo.Length == 0)
        {
            RecordEditorStatus = LO("RecordEditor.Validation.ValidToInvalid");
            RequestFocus(DesktopFocusTarget.RecordEditorValidTo);
            return;
        }

        if (LegacyVehicleValueNormalization.TryGetMonthYearOrder(validFrom, out var validFromOrder)
            && LegacyVehicleValueNormalization.TryGetMonthYearOrder(validTo, out var validToOrder)
            && validFromOrder > validToOrder)
        {
            RecordEditorStatus = LO("RecordEditor.Validation.ValidRangeInvalid");
            RequestFocus(DesktopFocusTarget.RecordEditorValidFrom);
            return;
        }

        if (priceText.Length > 0)
        {
            if (!TryParseEditorDecimal(priceText, out var parsedPrice) || parsedPrice < 0)
            {
                RecordEditorStatus = LO("RecordEditor.Validation.PriceInvalid");
                RequestFocus(DesktopFocusTarget.RecordEditorPrice);
                return;
            }

            price = parsedPrice.ToString("0.##", CultureInfo.InvariantCulture);
        }

        var recordId = _editingRecordId ?? GenerateLegacyId(_dataSet.Records.Select(item => item.Id));
        var existingRecord = GetEditingRecord();
        var attachmentMode = SelectedRecordEditorAttachmentMode;
        var rollbackDataSet = CloneDataSet(_dataSet);

        string filePath;
        _isPreparingAttachment = true;
        try
        {
            filePath = await BuildRecordFilePathAsync(existingRecord, attachmentMode);
        }
        catch (DataArchiveLimitException)
        {
            RecordEditorStatus = LFO("RecordEditor.Validation.TooLarge", DataArchiveLimits.Default.AttachmentBytes / (1024 * 1024));
            RequestFocus(DesktopFocusTarget.RecordEditorPathInput);
            return;
        }
        catch (RecordEditorValidationException ex)
        {
            RefreshRecordEditorAttachmentPreview();
            RecordEditorStatus = LO(ex.ResourceKey);
            RequestFocus(DesktopFocusTarget.RecordEditorPathInput);
            return;
        }
        catch (OperationCanceledException)
        {
            RecordEditorStatus = LO("Persistence.SaveCancelled");
            RequestFocus(DesktopFocusTarget.RecordEditorPathInput);
            return;
        }
        catch (Exception ex)
        {
            RecordEditorStatus = LFO("RecordEditor.Validation.AttachmentPreparationFailed", UserFacingError(ex));
            RequestFocus(DesktopFocusTarget.RecordEditorPathInput);
            return;
        }
        finally
        {
            _isPreparingAttachment = false;
        }

        var previousManagedPath = existingRecord?.AttachmentMode == VehicleRecordAttachmentMode.Managed ? existingRecord.FilePath : null;
        var updatedRecord = new VehicleRecord(
            recordId,
            SelectedVehicle.Id,
            recordType,
            title,
            (RecordEditorProvider ?? string.Empty).Trim(),
            validFrom,
            validTo,
            price,
            attachmentMode,
            filePath,
            (RecordEditorNote ?? string.Empty).Trim());

        UpsertRecord(updatedRecord);
        var createdManagedPath = attachmentMode == VehicleRecordAttachmentMode.Managed
            && !string.IsNullOrWhiteSpace(filePath)
            && !string.Equals(NormalizeManagedRelativePath(filePath), NormalizeManagedRelativePath(previousManagedPath), StringComparison.OrdinalIgnoreCase)
                ? filePath
                : null;

        if (!await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                RecordTabIndex,
                recordId: recordId,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => RecordEditorStatus = status,
                failureFocus: DesktopFocusTarget.RecordEditorTitle,
                failurePrefix: LO("RecordEditor.Persistence.SaveFailed")))
        {
            WarnIfAttachmentCleanupFailed(createdManagedPath);
            return;
        }

        // A removable drive or an external file can disappear while SQLite commits.
        // In that case do not remove the last local copy or invite a second save.
        var cleanupWarning = previousManagedPath is { Length: > 0 }
            && attachmentMode == VehicleRecordAttachmentMode.External
            && ExternalAttachmentError(existingRecord, filePath, ResolvePotentialPath(filePath)) is not null
                ? LO("RecordEditor.Persistence.ReplacementMissing")
                : TryDeleteUnusedAttachment(previousManagedPath);
        CancelRecordEditCore(clearStatus: false);
        RecordEditorStatus = existingRecord is null
            ? LO("RecordEditor.Status.Created")
            : LO("RecordEditor.Status.Updated");
        if (cleanupWarning is not null)
            ShellStatus = RecordEditorStatus = $"{RecordEditorStatus} {cleanupWarning}";
        RequestFocus(DesktopFocusTarget.RecordList);
    }

    [RelayCommand(CanExecute = nameof(CanCancelRecordEdit))]
    private void CancelRecordEdit()
    {
        if (IsWritingData) return;
        CancelRecordEditCore(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedRecord))]
    private async Task DeleteSelectedRecordAsync()
    {
        if (SelectedVehicle is null || SelectedRecord is null)
        {
            return;
        }

        var selected = SelectedRecord;
        if (!await ConfirmEntryDeleteAsync(selected.AccessibleLabel,
                () => ReferenceEquals(selected, SelectedRecord) && GetSelectedRecordModel() is not null, DesktopFocusTarget.RecordList,
                HasManagedCopy(GetSelectedRecordModel())))
            return;

        var existingRecord = GetSelectedRecordModel();
        var deletedManagedPath = existingRecord?.AttachmentMode == VehicleRecordAttachmentMode.Managed ? existingRecord.FilePath : null;
        var rollbackDataSet = CloneDataSet(_dataSet);
        _dataSet.Records.RemoveAll(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, selected.Id, StringComparison.Ordinal));

        if (!await PersistDataAndRestoreSelectionAsync(
                SelectedVehicle.Id,
                RecordTabIndex,
                rollbackDataSet: rollbackDataSet,
                setFailureStatus: status => RecordEditorStatus = status,
                failureFocus: DesktopFocusTarget.RecordList,
                failurePrefix: LO("RecordEditor.Persistence.DeleteFailed")))
        {
            return;
        }

        RecordEditorStatus = LO("RecordEditor.Status.Deleted");
        if (TryDeleteUnusedAttachment(deletedManagedPath) is { } warning)
            ShellStatus = RecordEditorStatus = $"{RecordEditorStatus} {warning}";
        RequestFocus(DesktopFocusTarget.RecordList);
    }

    private void BeginRecordEdit(VehicleRecord record, bool preferManagedImport)
    {
        _recordEditGeneration++;
        _editingRecordId = record.Id;
        RecordEditorRecordType = KnownValueOptions.NormalizeRecordTypeValue(record.RecordType);
        RecordEditorTitle = record.Title;
        RecordEditorProvider = record.Provider;
        RecordEditorValidFrom = record.ValidFrom;
        RecordEditorValidTo = record.ValidTo;
        RecordEditorPrice = FormatCanonicalMoneyForEditor(record.Price);
        SelectedRecordEditorAttachmentMode = preferManagedImport ? VehicleRecordAttachmentMode.Managed : record.AttachmentMode;
        RecordEditorPathInput = preferManagedImport
            ? ResolveExistingRecordPath(record)
            : (record.AttachmentMode == VehicleRecordAttachmentMode.External ? record.FilePath : string.Empty);
        RecordEditorNote = record.Note;
        RecordEditorStatus = preferManagedImport
            ? LO("RecordEditor.Status.MoveExternalToManagedPrompt")
            : LO("RecordEditor.Status.EditPrompt");
        IsEditingRecord = true;
        RefreshRecordEditorAttachmentPreview();
        SelectedVehicleTabIndex = RecordTabIndex;
        RequestWorkspaceEditorDialog(WorkspaceEditorKind.Record, DesktopFocusTarget.RecordList);
    }

    private VehicleReminder? GetSelectedReminderModel()
    {
        if (SelectedReminder is null)
        {
            return null;
        }

        return _dataSet.Reminders.FirstOrDefault(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, SelectedReminder.Id, StringComparison.Ordinal));
    }

    private static bool TryBuildNextReminderDueDate(VehicleReminder? reminder, out DateOnly nextDueDate)
    {
        nextDueDate = default;
        if (reminder is null
            || !VehimapValueParser.TryParseEventDate(reminder.DueDate, out var currentDueDate)
            || !TryGetReminderRepeatIntervalMonths(reminder.RepeatMode, out var intervalMonths))
        {
            return false;
        }

        return CalendarArithmetic.TryAddMonths(currentDueDate, intervalMonths, out nextDueDate);
    }

    private static bool TryGetReminderRepeatIntervalMonths(string? repeatMode, out int intervalMonths)
    {
        intervalMonths = 0;
        var normalized = KnownValueOptions.NormalizeReminderRepeatModeValue(repeatMode);
        if (string.Equals(normalized, LegacyKnownValues.ReminderRepeatEveryFiveYears, StringComparison.Ordinal))
        {
            intervalMonths = 60;
            return true;
        }

        if (string.Equals(normalized, LegacyKnownValues.ReminderRepeatEveryTwoYears, StringComparison.Ordinal))
        {
            intervalMonths = 24;
            return true;
        }

        if (string.Equals(normalized, LegacyKnownValues.ReminderRepeatYearly, StringComparison.Ordinal))
        {
            intervalMonths = 12;
            return true;
        }

        return false;
    }

    private VehicleRecord? GetSelectedRecordModel()
    {
        if (SelectedRecord is null)
        {
            return null;
        }

        return _dataSet.Records.FirstOrDefault(item => item.VehicleId == SelectedVehicle?.Id && string.Equals(item.Id, SelectedRecord.Id, StringComparison.Ordinal));
    }

    private void UpsertReminder(VehicleReminder updatedReminder)
    {
        var index = _dataSet.Reminders.FindIndex(item => string.Equals(item.Id, updatedReminder.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            _dataSet.Reminders[index] = updatedReminder;
        }
        else
        {
            _dataSet.Reminders.Add(updatedReminder);
        }
    }

    private void UpsertRecord(VehicleRecord updatedRecord)
    {
        var index = _dataSet.Records.FindIndex(item => string.Equals(item.Id, updatedRecord.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            _dataSet.Records[index] = updatedRecord;
        }
        else
        {
            _dataSet.Records.Add(updatedRecord);
        }
    }

    private async Task<bool> PersistDataAndRestoreSelectionAsync(
        string vehicleId,
        int tabIndex,
        string? historyId = null,
        string? fuelId = null,
        string? reminderId = null,
        string? maintenanceId = null,
        string? recordId = null,
        VehimapDataSet? rollbackDataSet = null,
        Action<string>? setFailureStatus = null,
        DesktopFocusTarget? failureFocus = null,
        bool requireVehicleSelection = true,
        string? failurePrefix = null,
        Action<string>? setRefreshWarning = null)
    {
        if (_dataRoot is null)
        {
            return false;
        }

        _isPersistingEdit = true;
        try
        {
            await _session.PersistAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            if (rollbackDataSet is not null)
            {
                _session.RestoreDataSet(rollbackDataSet);
            }

            var message = ex is OperationCanceledException
                ? LO("Persistence.SaveCancelled")
                : $"{failurePrefix ?? LO("Persistence.GenericSaveFailed")}: {UserFacingError(ex)}";
            setFailureStatus?.Invoke(message);
            _lastEditWriteStatus = message;
            ShellStatus = message;
            if (failureFocus is { } focusTarget)
            {
                RequestFocus(focusTarget);
            }

            return false;
        }
        finally
        {
            _isPersistingEdit = false;
        }

        // The transaction has committed. Refresh from that snapshot instead of
        // reopening storage and treating a failed read as a failed write.
        try
        {
            RefreshCommittedEdit(vehicleId, tabIndex, requireVehicleSelection, historyId, fuelId, reminderId, maintenanceId, recordId);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.TraceWarning("Refresh after save failed: {0}", ex.GetType().Name);
            _lastEditWriteStatus = null;
            ShellStatus = LO("Persistence.SavedRefreshFailed");
            setRefreshWarning?.Invoke(ShellStatus);
        }
        return true;
    }

    private void RefreshCommittedEdit(string vehicleId, int tabIndex, bool requireVehicleSelection,
        string? historyId, string? fuelId, string? reminderId, string? maintenanceId, string? recordId)
    {
        _session.RestoreDataSet(_dataSet);
        RefreshShellFromSessionState(vehicleId, tabIndex);
        if (_lastEditWriteStatus is not null && ShellStatus == _lastEditWriteStatus)
            ShellStatus = LO("Persistence.Saved");
        _lastEditWriteStatus = null;
        if (requireVehicleSelection && RevealCommittedVehicle(vehicleId))
            ShellStatus = LO("VehicleList.Status.SavedOutsideFilters");
        if (!requireVehicleSelection || SelectedVehicle?.Id != vehicleId)
        {
            RequestBackgroundRefresh();
            return;
        }

        SelectedVehicleTabIndex = tabIndex;

        // RefreshShellFromSessionState has already rebuilt the visible, sorted
        // lists. Never put a hidden row back into a bound selection.
        SelectVisibleEntry(tabIndex, tabIndex switch
        {
            ReminderTabIndex => reminderId,
            HistoryTabIndex => historyId,
            FuelTabIndex => fuelId,
            MaintenanceTabIndex => maintenanceId,
            RecordTabIndex => recordId,
            _ => null
        });

        RequestBackgroundRefresh();
    }

    private static VehimapDataSet CloneDataSet(VehimapDataSet source) => source.Copy();

    private VehicleRecord? GetEditingRecord() => _editingRecordId is null ? null :
        _dataSet.Records.FirstOrDefault(item => item.VehicleId == SelectedVehicle?.Id && item.Id == _editingRecordId);

    private string? ExternalAttachmentError(VehicleRecord? existing, string input, string resolved)
    {
        if (input.Length == 0)
            return HasManagedCopy(existing) ? "RecordEditor.Validation.ExternalRequired" : null;
        if (resolved.Length == 0) return "RecordEditor.Validation.LocalPath";
        if (RecordAttachmentPolicy.IsInManagedDirectory(_dataRoot!, resolved))
            return "RecordEditor.Validation.InManagedDirectory";
        return File.Exists(resolved) ? null : "RecordEditor.Validation.ExternalFileMissing";
    }

    private async Task ConfirmReplacementAsync(VehicleRecord existing, string source, bool external)
    {
        var generation = _recordEditGeneration;
        var confirm = RecordWorkspace.ConfirmAttachmentReplacement;
        var message = LFO(external ? "RecordEditor.Replace.External" : "RecordEditor.Replace.Managed",
            existing.Title, existing.FilePath, source);
        if (confirm is null || !await confirm(message))
            throw new RecordEditorValidationException("RecordEditor.Replace.Cancelled");
        if (!IsEditingRecord || generation != _recordEditGeneration || !ReferenceEquals(existing, GetEditingRecord()))
            throw new RecordEditorValidationException("RecordEditor.Replace.Changed");
    }

    private async Task<string> BuildRecordFilePathAsync(VehicleRecord? existingRecord, VehicleRecordAttachmentMode attachmentMode)
    {
        if (_dataRoot is null)
        {
            return string.Empty;
        }

        var inputPath = (RecordEditorPathInput ?? string.Empty).Trim();
        if (attachmentMode == VehicleRecordAttachmentMode.External)
        {
            // Metadata edits must not rewrite or require a currently offline legacy link.
            if (existingRecord?.AttachmentMode == VehicleRecordAttachmentMode.External
                && RecordEditorPathInput == existingRecord.FilePath)
                return existingRecord.FilePath;
            var resolved = ResolvePotentialPath(inputPath);
            if (ExternalAttachmentError(existingRecord, inputPath, resolved) is { } error)
                throw new RecordEditorValidationException(error);
            if (HasManagedCopy(existingRecord))
            {
                await ConfirmReplacementAsync(existingRecord!, resolved, external: true);
                var current = ResolvePotentialPath(inputPath);
                if (ExternalAttachmentError(existingRecord, inputPath, current) is { } changed)
                    throw new RecordEditorValidationException(changed);
                if (!PathsEqual(current, resolved))
                    throw new RecordEditorValidationException("RecordEditor.Replace.Changed");
            }
            return inputPath;
        }

        if (inputPath.Length == 0)
        {
            if (existingRecord?.AttachmentMode == VehicleRecordAttachmentMode.External
                && !string.IsNullOrWhiteSpace(existingRecord.FilePath))
                throw new RecordEditorValidationException("RecordEditor.Validation.ManagedSourceMissing");
            return existingRecord?.FilePath ?? string.Empty;
        }

        var sourcePath = ResolvePotentialPath(inputPath);
        if (string.IsNullOrEmpty(sourcePath))
            throw new RecordEditorValidationException("RecordEditor.Validation.LocalPath");
        if (RecordAttachmentPolicy.IsVehimapDataFile(sourcePath))
            throw new RecordEditorValidationException("RecordEditor.Validation.DataFile");
        if (!File.Exists(sourcePath))
        {
            throw new RecordEditorValidationException("RecordEditor.Validation.ManagedSourceMissing");
        }

        var existingManagedPath = existingRecord?.AttachmentMode == VehicleRecordAttachmentMode.Managed
            ? NormalizeManagedRelativePath(existingRecord.FilePath)
            : string.Empty;
        var existingManagedAbsolutePath = !string.IsNullOrWhiteSpace(existingManagedPath)
            ? ResolveExistingRecordPath(existingRecord!)
            : string.Empty;

        if (!string.IsNullOrWhiteSpace(existingManagedAbsolutePath)
            && PathsEqual(RecordAttachmentPolicy.ResolveFileTarget(existingManagedAbsolutePath), sourcePath))
        {
            return existingRecord!.FilePath;
        }

        if (HasManagedCopy(existingRecord))
        {
            await ConfirmReplacementAsync(existingRecord!, sourcePath, external: false);
            if (!PathsEqual(sourcePath, ResolvePotentialPath(inputPath)) || !File.Exists(sourcePath))
                throw new RecordEditorValidationException("RecordEditor.Validation.ManagedSourceMissing");
        }

        var relativePath = BuildManagedAttachmentRelativePath(SelectedVehicle!.Id, sourcePath);
        var targetPath = ResolveManagedAttachmentAbsolutePath(relativePath);
        var directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var sourceStream = File.OpenRead(sourcePath);
        var limit = DataArchiveLimits.Default.AttachmentBytes;
        if (sourceStream.Length > limit)
            throw new DataArchiveLimitException();
        // Never truncate the currently referenced file, even if the new file has the same name.
        var newCopy = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (newCopy)
            {
                await SafeDataArchive.CopyBoundedAsync(sourceStream, newCopy, limit, CancellationToken.None);
                newCopy.Flush(flushToDisk: true);
            }
        }
        catch
        {
            WarnIfAttachmentCleanupFailed(relativePath);
            throw;
        }
        return relativePath;
    }

    private void CancelReminderEditCore(bool clearStatus)
    {
        _editingReminderId = null;
        IsEditingReminder = false;
        ReminderEditorTitle = string.Empty;
        ReminderEditorDueDate = string.Empty;
        ReminderEditorDays = string.Empty;
        ReminderEditorRepeatMode = string.Empty;
        ReminderEditorNote = string.Empty;
        if (clearStatus)
        {
            ReminderEditorStatus = string.Empty;
        }
    }

    private void CancelRecordEditCore(bool clearStatus)
    {
        _editingRecordId = null;
        IsEditingRecord = false;
        RecordEditorRecordType = string.Empty;
        RecordEditorTitle = string.Empty;
        RecordEditorProvider = string.Empty;
        RecordEditorValidFrom = string.Empty;
        RecordEditorValidTo = string.Empty;
        RecordEditorPrice = string.Empty;
        SelectedRecordEditorAttachmentMode = VehicleRecordAttachmentMode.Managed;
        RecordEditorPathInput = string.Empty;
        RecordEditorStoredPath = string.Empty;
        RecordEditorResolvedPath = string.Empty;
        RecordEditorAvailability = LO("RecordEditor.AttachmentAvailability.SelectOrEnterPath");
        RecordEditorNote = string.Empty;
        if (clearStatus)
        {
            RecordEditorStatus = string.Empty;
        }
    }

    private void PrimeRecordEditorPathForMode()
    {
        var existingRecord = GetEditingRecord();
        if (existingRecord is null)
        {
            return;
        }

        // Never suggest a path inside the managed tree as an external link:
        // it would disappear from backups even though it still opens locally.
        if (IsRecordEditorManaged && existingRecord.AttachmentMode == VehicleRecordAttachmentMode.External
            && string.IsNullOrWhiteSpace(RecordEditorPathInput))
        {
            RecordEditorPathInput = ResolveExistingRecordPath(existingRecord);
        }
    }

    private static bool HasManagedCopy(VehicleRecord? record) =>
        record?.AttachmentMode == VehicleRecordAttachmentMode.Managed && !string.IsNullOrWhiteSpace(record.FilePath);

    private void RefreshRecordEditorAttachmentPreview()
    {
        if (!IsEditingRecord)
        {
            return;
        }

        var existingRecord = GetEditingRecord();

        if (IsRecordEditorManaged)
        {
            RecordEditorStoredPath = existingRecord?.AttachmentMode == VehicleRecordAttachmentMode.Managed
                ? NormalizeManagedRelativePath(existingRecord.FilePath)
                : string.Empty;
            RecordEditorResolvedPath = string.IsNullOrWhiteSpace(RecordEditorStoredPath)
                ? string.Empty
                : ResolveExistingRecordPath(existingRecord!);

            if (!string.IsNullOrWhiteSpace(RecordEditorPathInput))
            {
                var sourcePath = ResolvePotentialPath(RecordEditorPathInput);
                RecordEditorAvailability = string.IsNullOrEmpty(sourcePath)
                    ? LO("RecordEditor.Validation.LocalPath")
                    : RecordAttachmentPolicy.IsVehimapDataFile(sourcePath)
                        ? LO("RecordEditor.Validation.DataFile")
                    : File.Exists(sourcePath)
                        ? LO("RecordEditor.AttachmentAvailability.SourceReady")
                        : LO("RecordEditor.AttachmentAvailability.SourceMissing");
            }
            else if (!string.IsNullOrWhiteSpace(RecordEditorStoredPath))
            {
                RecordEditorAvailability = File.Exists(RecordEditorResolvedPath)
                    ? LO("RecordEditor.AttachmentAvailability.ExistingManagedReady")
                    : LO("RecordEditor.AttachmentAvailability.ExistingManagedMissing");
            }
            else
            {
                RecordEditorAvailability = existingRecord?.AttachmentMode == VehicleRecordAttachmentMode.External
                    && !string.IsNullOrWhiteSpace(existingRecord.FilePath)
                        ? LO("RecordEditor.Validation.ManagedSourceMissing")
                        : LO("RecordEditor.AttachmentAvailability.ManagedImportPrompt");
            }

            return;
        }

        RecordEditorStoredPath = (RecordEditorPathInput ?? string.Empty).Trim();
        RecordEditorResolvedPath = string.IsNullOrWhiteSpace(RecordEditorStoredPath) ? string.Empty : ResolvePotentialPath(RecordEditorStoredPath);
        var error = ExternalAttachmentError(existingRecord, RecordEditorStoredPath, RecordEditorResolvedPath);
        if (existingRecord?.AttachmentMode == VehicleRecordAttachmentMode.External && RecordEditorPathInput == existingRecord.FilePath)
            error = error switch
            {
                "RecordEditor.Validation.InManagedDirectory" => "RecordEditor.AttachmentAvailability.LegacyInternalLink",
                "RecordEditor.Validation.ExternalFileMissing" => "RecordEditor.AttachmentAvailability.ExternalMissing",
                _ => error
            };
        RecordEditorAvailability = LO(error ?? (RecordEditorStoredPath.Length == 0
            ? "RecordEditor.AttachmentAvailability.NoAttachment" : "RecordEditor.AttachmentAvailability.ExternalReady"));
    }

    private string ResolveExistingRecordPath(VehicleRecord record) =>
        RecordAttachmentPolicy.ResolveForDisplay(_dataRoot, record, ResolveManagedAttachmentAbsolutePath);

    private string BuildManagedAttachmentRelativePath(string vehicleId, string sourcePath)
    {
        var fileName = SanitizeFileName(Path.GetFileNameWithoutExtension(sourcePath));
        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = ManagedAttachmentFallbackBaseName;
        }

        var extension = Path.GetExtension(sourcePath);
        var relativeDirectory = $"attachments/{vehicleId}";
        var relativePath = $"{relativeDirectory}/{fileName}{extension}";
        var suffix = 2;

        while (IsManagedAttachmentPathUsed(relativePath))
        {
            relativePath = $"{relativeDirectory}/{fileName}-{suffix}{extension}";
            suffix += 1;
        }

        return relativePath;
    }

    private bool IsManagedAttachmentPathUsed(string relativePath)
    {
        var normalizedCandidate = NormalizeManagedRelativePath(relativePath);
        if (string.IsNullOrWhiteSpace(normalizedCandidate))
        {
            return false;
        }

        foreach (var record in _dataSet.Records.Where(item => item.AttachmentMode == VehicleRecordAttachmentMode.Managed))
        {
            var normalized = NormalizeManagedRelativePath(record.FilePath);
            if (string.Equals(normalized, normalizedCandidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return Path.Exists(ResolveManagedAttachmentAbsolutePath(normalizedCandidate));
    }

    private void WarnIfAttachmentCleanupFailed(string? relativePath)
    {
        if (TryDeleteUnusedAttachment(relativePath) is { } warning)
            ShellStatus = $"{ShellStatus} {warning}".Trim();
    }

    private string? TryDeleteUnusedAttachment(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return null;
        try
        {
            if (IsManagedReferenceInUse(NormalizeManagedRelativePath(relativePath))) return null;
            _session.RunAttachmentCleanup(() => DeleteUnusedAttachment(relativePath, _dataSet.Records));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or InvalidDataException or System.Data.Common.DbException)
        {
            // Cleanup is not part of the database transaction; never invite a second save.
            return LO("RecordEditor.Persistence.CleanupPending");
        }
    }

    private bool IsManagedReferenceInUse(string normalized) =>
        _dataSet.Records.Any(item => item.AttachmentMode == VehicleRecordAttachmentMode.Managed
            && string.Equals(NormalizeManagedRelativePath(item.FilePath), normalized, StringComparison.OrdinalIgnoreCase));

    private void DeleteUnusedAttachment(string? relativePath, IEnumerable<VehicleRecord> externalReferences)
    {
        if (_dataRoot is null)
        {
            return;
        }

        var normalized = ManagedAttachmentPathGuard.NormalizeAttachmentRelativePath(relativePath);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return;
        }

        if (IsManagedReferenceInUse(normalized))
        {
            return;
        }

        var absolutePath = ResolveManagedAttachmentAbsolutePath(normalized);
        var target = RecordAttachmentPolicy.ResolveFileTarget(absolutePath);
        if (target.Length == 0) throw new IOException("Cannot resolve attachment for cleanup.");
        if (File.Exists(absolutePath) && !externalReferences.Any(item => item.AttachmentMode == VehicleRecordAttachmentMode.External
            && PathsEqual(ResolvePotentialPath(item.FilePath), target)))
        {
            File.Delete(absolutePath);
        }
    }

    private string ResolveManagedAttachmentAbsolutePath(string relativePath)
    {
        return _session.ResolveManagedAttachmentPath(relativePath);
    }

    private string ResolvePotentialPath(string path) =>
        RecordAttachmentPolicy.ResolveFileTarget(RecordAttachmentPolicy.ResolveExternal(_dataRoot, path));

    private static string NormalizeManagedRelativePath(string? path)
    {
        var normalized = (path ?? string.Empty).Trim().Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        if (normalized.StartsWith("data/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[5..];
        }

        return normalized;
    }

    private static string SanitizeFileName(string? fileName)
    {
        var value = (fileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return ManagedAttachmentFallbackBaseName;
        }

        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value.Trim(' ', '.');
    }

    private static string GenerateLegacyId(IEnumerable<string> existingIds)
    {
        var ids = new HashSet<string>(existingIds, StringComparer.Ordinal);
        string candidate;
        do
        {
            candidate = $"{DateTime.Now:yyyyMMddHHmmss}_{Random.Shared.Next(1000, 9999)}";
        } while (!ids.Add(candidate));

        return candidate;
    }

    private static bool PathsEqual(string left, string right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        return string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private sealed class RecordEditorValidationException(string resourceKey) : Exception
    {
        public string ResourceKey { get; } = resourceKey;
    }
}
