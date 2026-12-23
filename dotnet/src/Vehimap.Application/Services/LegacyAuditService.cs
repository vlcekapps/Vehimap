// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Services;

public sealed class LegacyAuditService : IAuditService
{
    private const string EntityVehicle = ApplicationEntityKinds.Vehicle;
    private const string EntityHistory = ApplicationEntityKinds.History;
    private const string EntityFuel = ApplicationEntityKinds.Fuel;
    private const string EntityRecord = ApplicationEntityKinds.Record;
    private const string EntityMaintenance = ApplicationEntityKinds.Maintenance;

    private readonly IFileAttachmentService _attachmentService;
    private readonly IAppLocalizer _localizer;

    public LegacyAuditService(IFileAttachmentService attachmentService, IAppLocalizer? localizer = null)
    {
        _attachmentService = attachmentService;
        _localizer = localizer ?? new ResourceAppLocalizer();
    }

    public IReadOnlyList<AuditItem> BuildAudit(VehimapDataRoot dataRoot, VehimapDataSet dataSet)
    {
        var items = new List<AuditItem>();
        var vehiclesById = dataSet.Vehicles.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var metaByVehicleId = dataSet.VehicleMetaEntries
            .GroupBy(item => item.VehicleId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var vehicle in dataSet.Vehicles)
        {
            if (IsVehicleInactive(vehicle, metaByVehicleId))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(vehicle.Plate))
            {
                items.Add(CreateVehicleAudit(
                    AuditSeverity.Warning,
                    L("Audit.Category.Vehicle"),
                    vehicle,
                    L("Audit.Title.MissingPlate"),
                    L("Audit.Message.MissingPlate")));
            }

            if (string.IsNullOrWhiteSpace(vehicle.NextTk))
            {
                items.Add(CreateVehicleAudit(
                    AuditSeverity.Warning,
                    L("Audit.Category.TechnicalInspection"),
                    vehicle,
                    L("Audit.Title.MissingNextTechnicalInspection"),
                    L("Audit.Message.MissingNextTechnicalInspection")));
            }

            AddMonthPrecisionWarning(items, vehicle, vehicle.LastTk, "VehicleEditor.LastTk", "Audit.Category.TechnicalInspection");
            AddMonthPrecisionWarning(items, vehicle, vehicle.NextTk, "VehicleEditor.NextTk", "Audit.Category.TechnicalInspection");
            AddMonthPrecisionWarning(items, vehicle, vehicle.GreenCardFrom, "VehicleEditor.GreenCardFrom", "Audit.Category.GreenCard");
            AddMonthPrecisionWarning(items, vehicle, vehicle.GreenCardTo, "VehicleEditor.GreenCardTo", "Audit.Category.GreenCard");

            if (VehicleDateService.HasInvalidRange(vehicle.GreenCardFrom, vehicle.GreenCardTo))
            {
                items.Add(CreateVehicleAudit(
                    AuditSeverity.Error,
                    L("Audit.Category.GreenCard"),
                    vehicle,
                    L("Audit.Title.InvalidGreenCardRange"),
                    L("Audit.Message.InvalidGreenCardRange")));
            }
        }

        foreach (var record in dataSet.Records)
        {
            var vehicle = vehiclesById.GetValueOrDefault(record.VehicleId);
            var vehicleName = vehicle?.Name ?? L("Common.UnknownVehicle");
            var resolvedPath = ResolveRecordPath(dataRoot, record);

            if (record.AttachmentMode == VehicleRecordAttachmentMode.External && string.IsNullOrWhiteSpace(record.FilePath))
            {
                items.Add(new AuditItem(
                    AuditSeverity.Warning,
                    L("Audit.Category.Attachment"),
                    record.VehicleId,
                    vehicleName,
                    EntityRecord,
                    record.Id,
                    L("Audit.Title.RecordWithoutPath"),
                    L("Audit.Message.RecordWithoutPath")));
            }
            else if (!string.IsNullOrWhiteSpace(record.FilePath) && string.IsNullOrWhiteSpace(resolvedPath))
            {
                items.Add(new AuditItem(AuditSeverity.Warning, L("Audit.Category.Attachment"),
                    record.VehicleId, vehicleName, EntityRecord, record.Id,
                    L("Record.Projection.AttachmentState.Unresolved"), L("RecordEditor.Validation.LocalPath")));
            }
            else if (!string.IsNullOrWhiteSpace(record.FilePath) && !File.Exists(resolvedPath))
            {
                items.Add(new AuditItem(
                    AuditSeverity.Warning,
                    L("Audit.Category.Attachment"),
                    record.VehicleId,
                    vehicleName,
                    EntityRecord,
                    record.Id,
                    record.AttachmentMode == VehicleRecordAttachmentMode.Managed
                        ? L("Audit.Title.MissingManagedAttachment")
                        : L("Audit.Title.MissingExternalAttachment"),
                    L("Audit.Message.MissingAttachment")));
            }

            if (VehicleDateService.HasInvalidRange(record.ValidFrom, record.ValidTo))
            {
                items.Add(new AuditItem(
                    AuditSeverity.Error,
                    L("Audit.Category.Document"),
                    record.VehicleId,
                    vehicleName,
                    EntityRecord,
                    record.Id,
                    L("Audit.Title.InvalidValidityRange"),
                    L("Audit.Message.InvalidValidityRange")));
            }

            if (!string.IsNullOrWhiteSpace(record.Price))
            {
                if (!VehimapValueParser.TryParseMoney(record.Price, out _))
                {
                    items.Add(new AuditItem(
                        AuditSeverity.Warning,
                        L("Audit.Category.Costs"),
                        record.VehicleId,
                        vehicleName,
                        EntityRecord,
                        record.Id,
                        L("Audit.Title.InvalidAmount"),
                        L("Audit.Message.RecordInvalidAmount")));
                }
                else if (!VehimapValueParser.TryResolveRecordDate(record, out _))
                {
                    items.Add(new AuditItem(
                        AuditSeverity.Warning,
                        L("Audit.Category.Costs"),
                        record.VehicleId,
                        vehicleName,
                        EntityRecord,
                        record.Id,
                        L("Audit.Title.MissingUsableDate"),
                        L("Audit.Message.RecordMissingUsableDate")));
                }
            }
        }

        AddHistoryAuditItems(items, vehiclesById, dataSet.HistoryEntries);
        AddFuelAuditItems(items, vehiclesById, dataSet.FuelEntries);
        AddMaintenanceAuditItems(items, vehiclesById, dataSet);

        items.AddRange(new VehicleRepairService(_localizer).BuildAudit(dataSet, DateOnly.FromDateTime(DateTime.Today)));
        return items
            .OrderByDescending(item => item.Severity)
            .ThenBy(item => item.VehicleName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Category, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void AddHistoryAuditItems(List<AuditItem> items, IReadOnlyDictionary<string, Vehicle> vehiclesById, IEnumerable<VehicleHistoryEntry> historyEntries)
    {
        foreach (var entry in historyEntries)
        {
            var vehicle = vehiclesById.GetValueOrDefault(entry.VehicleId);
            var vehicleName = vehicle?.Name ?? L("Common.UnknownVehicle");

            if (!string.IsNullOrWhiteSpace(entry.Cost))
            {
                if (!VehimapValueParser.TryParseMoney(entry.Cost, out _))
                {
                    items.Add(new AuditItem(
                        AuditSeverity.Warning,
                        L("Audit.Category.Costs"),
                        entry.VehicleId,
                        vehicleName,
                        EntityHistory,
                        entry.Id,
                        L("Audit.Title.InvalidAmount"),
                        L("Audit.Message.HistoryInvalidAmount")));
                }
                else if (!VehimapValueParser.TryParseEventDate(entry.EventDate, out _))
                {
                    items.Add(new AuditItem(
                        AuditSeverity.Warning,
                        L("Audit.Category.Costs"),
                        entry.VehicleId,
                        vehicleName,
                        EntityHistory,
                        entry.Id,
                        L("Audit.Title.MissingUsableDate"),
                        L("Audit.Message.HistoryMissingUsableDate")));
                }
            }
        }

        AddOdometerRegressionAuditItems(
            items,
            vehiclesById,
            historyEntries.Select(entry => new OdometerSample(entry.VehicleId, entry.Id, EntityHistory, entry.EventDate, entry.Odometer)),
            L("Audit.Category.History"));
    }

    private void AddFuelAuditItems(List<AuditItem> items, IReadOnlyDictionary<string, Vehicle> vehiclesById, IEnumerable<FuelEntry> fuelEntries)
    {
        foreach (var entry in fuelEntries)
        {
            var vehicle = vehiclesById.GetValueOrDefault(entry.VehicleId);
            var vehicleName = vehicle?.Name ?? L("Common.UnknownVehicle");

            if (!string.IsNullOrWhiteSpace(entry.TotalCost))
            {
                if (!VehimapValueParser.TryParseMoney(entry.TotalCost, out _))
                {
                    items.Add(new AuditItem(
                        AuditSeverity.Warning,
                        L("Audit.Category.Costs"),
                        entry.VehicleId,
                        vehicleName,
                        EntityFuel,
                        entry.Id,
                        L("Audit.Title.InvalidAmount"),
                        L("Audit.Message.FuelInvalidAmount")));
                }
                else if (!VehimapValueParser.TryParseEventDate(entry.EntryDate, out _))
                {
                    items.Add(new AuditItem(
                        AuditSeverity.Warning,
                        L("Audit.Category.Costs"),
                        entry.VehicleId,
                        vehicleName,
                        EntityFuel,
                        entry.Id,
                        L("Audit.Title.MissingUsableDate"),
                        L("Audit.Message.FuelMissingUsableDate")));
                }
            }
        }

        AddOdometerRegressionAuditItems(
            items,
            vehiclesById,
            fuelEntries.Select(entry => new OdometerSample(entry.VehicleId, entry.Id, EntityFuel, entry.EntryDate, entry.Odometer)),
            L("Audit.Category.Fuel"));
    }

    private void AddMaintenanceAuditItems(
        List<AuditItem> items,
        IReadOnlyDictionary<string, Vehicle> vehiclesById,
        VehimapDataSet dataSet)
    {
        if (dataSet.MaintenancePlans.Count == 0) return;

        var settings = new DesktopSupportedSettingsService().Read(dataSet.Settings);
        var formatter = new LegacyTimelineService(_localizer);
        formatter.ApplySupportedSettings(settings);
        var currentOdometers = LegacyTimelineService.BuildCurrentOdometerLookup(dataSet);
        foreach (var plan in dataSet.MaintenancePlans)
        {
            var current = currentOdometers.GetValueOrDefault(plan.VehicleId);
            var distance = LegacyTimelineService.EvaluateServiceDistance(plan, current, settings.MaintenanceReminderKm);
            if (distance.Attention == DeadlineAttention.None) continue;

            // Dated plans already have a timeline alert. Do not invent a date for mileage-only plans.
            var missing = distance.Attention == DeadlineAttention.MissingReading;
            if (!missing && LegacyTimelineService.TryGetServiceDate(plan, out _)) continue;

            var title = string.IsNullOrWhiteSpace(plan.Title) ? L("Timeline.Value.ServiceTask") : plan.Title;
            var detail = missing && !current.HasValue
                ? L("Audit.Message.MaintenanceMissingUsableOdometer")
                : formatter.FormatDistanceStatus(distance);
            items.Add(new AuditItem(
                AuditSeverity.Warning,
                L("Audit.Category.Maintenance"),
                plan.VehicleId,
                vehiclesById.GetValueOrDefault(plan.VehicleId)?.Name ?? L("Common.UnknownVehicle"),
                EntityMaintenance,
                plan.Id,
                missing ? L("Audit.Title.MissingUsableOdometer") : LF("Audit.Title.MaintenanceDistance", title),
                missing ? LF("Audit.Message.MaintenanceReading", title, detail) : detail)
            {
                DistanceAttention = distance.Attention
            });
        }
    }

    private void AddOdometerRegressionAuditItems(
        List<AuditItem> items,
        IReadOnlyDictionary<string, Vehicle> vehiclesById,
        IEnumerable<OdometerSample> samples,
        string category)
    {
        foreach (var group in samples.GroupBy(item => item.VehicleId, StringComparer.Ordinal))
        {
            var ordered = group
                .Select(item =>
                {
                    var hasDate = VehimapValueParser.TryParseEventDate(item.DateText, out var sampleDate);
                    var hasOdometer = VehimapValueParser.TryParseOdometer(item.OdometerText, out var odometer);
                    return new
                    {
                        item.EntityId,
                        item.VehicleId,
                        item.EntityKind,
                        HasDate = hasDate,
                        Date = sampleDate,
                        HasOdometer = hasOdometer,
                        Odometer = odometer
                    };
                })
                .Where(item => item.HasDate && item.HasOdometer)
                .OrderBy(item => item.Date)
                .ThenBy(item => item.Odometer)
                .ToList();

            for (var index = 1; index < ordered.Count; index++)
            {
                var previous = ordered[index - 1];
                var current = ordered[index];
                if (current.Odometer >= previous.Odometer)
                {
                    continue;
                }

                var vehicle = vehiclesById.GetValueOrDefault(group.Key);
                var vehicleName = vehicle?.Name ?? L("Common.UnknownVehicle");
                items.Add(new AuditItem(
                    AuditSeverity.Error,
                    category,
                    group.Key,
                    vehicleName,
                    current.EntityKind,
                    current.EntityId,
                    L("Audit.Title.OdometerRegression"),
                    LF("Audit.Message.OdometerRegression", current.Odometer, previous.Odometer)));
            }
        }
    }

    private static AuditItem CreateVehicleAudit(AuditSeverity severity, string category, Vehicle vehicle, string title, string message)
    {
        return new AuditItem(severity, category, vehicle.Id, vehicle.Name, EntityVehicle, vehicle.Id, title, message);
    }

    private void AddMonthPrecisionWarning(List<AuditItem> items, Vehicle vehicle, string value, string fieldKey, string categoryKey)
    {
        if (VehimapValueParser.TryParseMonthYear(value, out _))
        {
            items.Add(CreateVehicleAudit(
                AuditSeverity.Warning,
                L(categoryKey),
                vehicle,
                LF("Audit.Title.MonthPrecisionVehicleDate", L(fieldKey)),
                LF("Audit.Message.MonthPrecisionVehicleDate", L(fieldKey), value.Trim())));
        }
    }

    private static bool IsVehicleInactive(Vehicle vehicle, IReadOnlyDictionary<string, VehicleMeta> metaByVehicleId)
    {
        var state = metaByVehicleId.TryGetValue(vehicle.Id, out var meta)
            ? (meta.State ?? string.Empty).Trim()
            : string.Empty;

        return LegacyKnownValueDisplayService.IsInactiveVehicleState(state);
    }

    private string ResolveRecordPath(VehimapDataRoot dataRoot, VehicleRecord record) =>
        RecordAttachmentPolicy.ResolveForDisplay(dataRoot, record, path => _attachmentService.ResolveManagedAttachmentPath(dataRoot, path));

    private string L(string key) => _localizer.GetString(key);

    private string LF(string key, params object?[] args) => _localizer.Format(key, args);

    private sealed record OdometerSample(
        string VehicleId,
        string EntityId,
        string EntityKind,
        string DateText,
        string OdometerText);
}
