// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Services;

public sealed class LegacyTimelineService : ITimelineService
{
    private static readonly IAppPluralizationService PluralizationService = new AppPluralizationService();

    private readonly IAppLocalizer _localizer;
    private readonly IAppNumberFormatService _numberFormatService;
    private readonly IAppUnitFormatService _unitFormatService;
    private readonly IAppDateFormatService _dateFormatService;
    private AppCulturePreferences _culturePreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToCulturePreferences();
    private AppUnitPreferences _unitPreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToUnitPreferences();
    private string _currency = AppLocaleDefaultsService.GetCurrentCultureDefaults().Currency;

    public LegacyTimelineService()
        : this(CreateDefaultLocalizer())
    {
    }

    public LegacyTimelineService(
        IAppLocalizer localizer,
        IAppNumberFormatService? numberFormatService = null,
        IAppUnitFormatService? unitFormatService = null,
        IAppDateFormatService? dateFormatService = null)
    {
        _localizer = localizer;
        _numberFormatService = numberFormatService ?? new AppNumberFormatService();
        _unitFormatService = unitFormatService ?? new AppUnitFormatService(_numberFormatService);
        _dateFormatService = dateFormatService ?? new AppDateFormatService();
    }

    public void ApplySupportedSettings(DesktopSupportedSettingsSnapshot settings)
    {
        _culturePreferences = new AppCulturePreferences(
            settings.Language,
            settings.ThousandsSeparator,
            settings.DecimalSeparator);
        _unitPreferences = new AppUnitPreferences(settings.DistanceUnit, settings.VolumeUnit);
        _currency = AppCurrencyFormatService.NormalizeCurrency(settings.Currency);
    }

    public IReadOnlyDictionary<string, IReadOnlyList<VehicleTimelineItem>> BuildFleetDeadlines(VehimapDataSet dataSet, DateOnly today)
    {
        var odometers = BuildCurrentOdometerLookup(dataSet);
        var reminders = dataSet.Reminders.ToLookup(item => item.VehicleId, StringComparer.Ordinal);
        var records = dataSet.Records.ToLookup(item => item.VehicleId, StringComparer.Ordinal);
        var plans = dataSet.MaintenancePlans.ToLookup(item => item.VehicleId, StringComparer.Ordinal);
        var result = new Dictionary<string, IReadOnlyList<VehicleTimelineItem>>(StringComparer.Ordinal);
        foreach (var vehicle in dataSet.Vehicles)
        {
            var items = new List<VehicleTimelineItem>();
            AddDeadlines(items, vehicle, today, dataSet.Settings, odometers.GetValueOrDefault(vehicle.Id),
                reminders[vehicle.Id], records[vehicle.Id], plans[vehicle.Id]);
            result[vehicle.Id] = SortTimeline(items);
        }
        return result;
    }

    public IReadOnlyList<VehicleTimelineItem> BuildVehicleTimeline(VehimapDataSet dataSet, string vehicleId, DateOnly today)
    {
        var vehicle = dataSet.Vehicles.FirstOrDefault(item => item.Id == vehicleId);
        if (vehicle is null)
        {
            return [];
        }

        var items = new List<VehicleTimelineItem>();

        foreach (var entry in dataSet.HistoryEntries.Where(item => item.VehicleId == vehicleId))
        {
            if (!VehimapValueParser.TryParseEventDate(entry.EventDate, out var date))
            {
                continue;
            }

            items.Add(new VehicleTimelineItem(
                "history",
                L("Timeline.Kind.History"),
                vehicle.Id,
                vehicle.Name,
                vehicle.Plate,
                vehicle.MakeModel,
                date,
                FormatEventDate(date),
                ValueOrFallback(entry.EventType, L("Timeline.Kind.History")),
                JoinParts(FormatOdometerText(entry.Odometer), entry.Note),
                FormatCostStatus(entry.Cost),
                entry.Id,
                entry.Note,
                date >= today));
        }

        foreach (var entry in dataSet.FuelEntries.Where(item => item.VehicleId == vehicleId))
        {
            if (!VehimapValueParser.TryParseEventDate(entry.EntryDate, out var date))
            {
                continue;
            }

            items.Add(new VehicleTimelineItem(
                "fuel",
                L("Timeline.Kind.Fuel"),
                vehicle.Id,
                vehicle.Name,
                vehicle.Plate,
                vehicle.MakeModel,
                date,
                FormatEventDate(date),
                L("Timeline.Title.Fuel"),
                JoinParts(FormatOdometerText(entry.Odometer), FormatFuelVolume(entry.Liters), FormatFuelType(entry.FuelType), entry.FuelDetail, entry.Station, entry.Note),
                FormatCostStatus(entry.TotalCost),
                entry.Id,
                entry.Note,
                date >= today));
        }

        AddDeadlines(items, vehicle, today, dataSet.Settings, GetCurrentOdometer(dataSet, vehicleId),
            dataSet.Reminders.Where(item => item.VehicleId == vehicleId),
            dataSet.Records.Where(item => item.VehicleId == vehicleId),
            dataSet.MaintenancePlans.Where(item => item.VehicleId == vehicleId));
        return SortTimeline(items);
    }

    private void AddDeadlines(List<VehicleTimelineItem> items, Vehicle vehicle, DateOnly today,
        VehimapSettings settings, int? currentOdometer, IEnumerable<VehicleReminder> reminders,
        IEnumerable<VehicleRecord> records, IEnumerable<MaintenancePlan> plans)
    {
        if (TryParseDueDate(vehicle.NextTk, out var technicalDate))
        {
            items.Add(new VehicleTimelineItem(
                "technical",
                L("Timeline.Kind.TechnicalInspection"),
                vehicle.Id,
                vehicle.Name,
                vehicle.Plate,
                vehicle.MakeModel,
                technicalDate,
                VehicleDateService.FormatForDisplay(vehicle.NextTk, _culturePreferences),
                L("Timeline.Title.NextTechnicalInspection"),
                BuildVehicleDetail(vehicle),
                BuildExpirationStatusText(technicalDate, today, GetReminderDays(settings, "technical_reminder_days", 31)),
                string.Empty,
                string.Empty,
                technicalDate >= today));
        }

        if (TryParseDueDate(vehicle.GreenCardTo, out var greenDate))
        {
            items.Add(new VehicleTimelineItem(
                "green",
                L("Timeline.Kind.GreenCard"),
                vehicle.Id,
                vehicle.Name,
                vehicle.Plate,
                vehicle.MakeModel,
                greenDate,
                VehicleDateService.FormatForDisplay(vehicle.GreenCardTo, _culturePreferences),
                L("Timeline.Title.GreenCardEnd"),
                BuildVehicleDetail(vehicle),
                BuildExpirationStatusText(greenDate, today, GetReminderDays(settings, "green_card_reminder_days", 31)),
                string.Empty,
                string.Empty,
                greenDate >= today));
        }

        foreach (var reminder in reminders)
        {
            if (!VehimapValueParser.TryParseEventDate(reminder.DueDate, out var dueDate))
            {
                continue;
            }

            items.Add(new VehicleTimelineItem(
                "custom",
                L("Timeline.Kind.Reminder"),
                vehicle.Id,
                vehicle.Name,
                vehicle.Plate,
                vehicle.MakeModel,
                dueDate,
                FormatEventDate(dueDate),
                ValueOrFallback(reminder.Title, L("Timeline.Kind.Reminder")),
                JoinParts(FormatReminderRepeatMode(reminder.RepeatMode), reminder.Note),
                BuildExpirationStatusText(dueDate, today, GetReminderDaysFromReminder(reminder)),
                reminder.Id,
                reminder.Note,
                dueDate >= today));
        }

        foreach (var record in records)
        {
            if (!TryParseDueDate(record.ValidTo, out var dueDate))
            {
                continue;
            }

            items.Add(new VehicleTimelineItem(
                "record",
                L("Timeline.Kind.Record"),
                vehicle.Id,
                vehicle.Name,
                vehicle.Plate,
                vehicle.MakeModel,
                dueDate,
                record.ValidTo,
                LF("Timeline.Title.Record", ValueOrFallback(FormatRecordType(record.RecordType), L("Timeline.Kind.Record")), ValueOrFallback(record.Title, L("Timeline.Value.Untitled"))),
                JoinParts(record.Provider, record.Note),
                BuildExpirationStatusText(dueDate, today, 30),
                record.Id,
                record.Note,
                dueDate >= today));
        }

        foreach (var plan in plans)
        {
            if (!plan.IsActive || !TryBuildMaintenanceScheduleLocalized(plan, currentOdometer, today,
                GetMaintenanceReminderDays(settings), GetMaintenanceReminderKm(settings),
                out var dueDate, out var nextServiceText, out var statusText))
            {
                continue;
            }

            items.Add(new VehicleTimelineItem(
                "maintenance",
                L("Timeline.Kind.Maintenance"),
                vehicle.Id,
                vehicle.Name,
                vehicle.Plate,
                vehicle.MakeModel,
                dueDate,
                FormatEventDate(dueDate),
                ValueOrFallback(plan.Title, L("Timeline.Value.ServiceTask")),
                nextServiceText,
                statusText,
                plan.Id,
                plan.Note,
                dueDate >= today));
        }
    }

    private static IReadOnlyList<VehicleTimelineItem> SortTimeline(List<VehicleTimelineItem> items) =>
        items
            .OrderBy(item => item.IsFuture ? 0 : 1)
            .ThenBy(item => item.IsFuture ? item.Date.DayNumber : -item.Date.DayNumber)
            .ThenBy(item => item.KindLabel, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    internal static bool TryBuildMaintenanceSchedule(
        MaintenancePlan plan,
        int? currentOdometer,
        DateOnly today,
        int reminderDays,
        int reminderKm,
        out DateOnly dueDate,
        out string nextServiceText,
        out string statusText)
    {
        var numberFormatService = new AppNumberFormatService();
        var defaults = AppLocaleDefaultsService.GetCurrentCultureDefaults();
        return TryBuildMaintenanceScheduleCore(
            plan,
            currentOdometer,
            today,
            reminderDays,
            reminderKm,
            CreateDefaultLocalizer(),
            new AppUnitFormatService(numberFormatService),
            new AppDateFormatService(),
            defaults.ToCulturePreferences(),
            defaults.ToUnitPreferences(),
            out dueDate,
            out nextServiceText,
            out statusText);
    }

    private bool TryBuildMaintenanceScheduleLocalized(
        MaintenancePlan plan,
        int? currentOdometer,
        DateOnly today,
        int reminderDays,
        int reminderKm,
        out DateOnly dueDate,
        out string nextServiceText,
        out string statusText) =>
        TryBuildMaintenanceScheduleCore(
            plan,
            currentOdometer,
            today,
            reminderDays,
            reminderKm,
            _localizer,
            _unitFormatService,
            _dateFormatService,
            _culturePreferences,
            _unitPreferences,
            out dueDate,
            out nextServiceText,
            out statusText);

    private static bool TryBuildMaintenanceScheduleCore(
        MaintenancePlan plan,
        int? currentOdometer,
        DateOnly today,
        int reminderDays,
        int reminderKm,
        IAppLocalizer localizer,
        IAppUnitFormatService unitFormatService,
        IAppDateFormatService dateFormatService,
        AppCulturePreferences culturePreferences,
        AppUnitPreferences unitPreferences,
        out DateOnly dueDate,
        out string nextServiceText,
        out string statusText)
    {
        dueDate = default;
        nextServiceText = string.Empty;
        statusText = string.Empty;

        if (!plan.IsActive || !TryParsePositiveInteger(plan.IntervalMonths, out var intervalMonths) || !VehimapValueParser.TryParseEventDate(plan.LastServiceDate, out var lastServiceDate))
        {
            return false;
        }

        if (!CalendarArithmetic.TryAddMonths(lastServiceDate, intervalMonths, out dueDate)) return false;

        string? nextOdometerText = null;
        string? odometerStatus = null;
        if (TryParsePositiveInteger(plan.IntervalKm, out var intervalKm))
        {
            if (VehimapValueParser.TryParseOdometer(plan.LastServiceOdometer, out var lastServiceOdometer))
            {
                var nextOdometer = (long)lastServiceOdometer + intervalKm;
                nextOdometerText = FormatDistance(unitFormatService, culturePreferences, unitPreferences, nextOdometer);
                if (currentOdometer.HasValue)
                {
                    var remainingKm = RemainingServiceDistance(intervalKm, lastServiceOdometer, currentOdometer.Value);
                    if (remainingKm < 0)
                    {
                        odometerStatus = LF(localizer, "Timeline.Status.OverDistanceLimit", FormatDistance(unitFormatService, culturePreferences, unitPreferences, Math.Abs(remainingKm)));
                    }
                    else if (remainingKm <= reminderKm)
                    {
                        odometerStatus = LF(localizer, "Timeline.Status.WithinDistance", FormatDistance(unitFormatService, culturePreferences, unitPreferences, remainingKm));
                    }
                }
                else
                {
                    odometerStatus = L(localizer, "Timeline.Status.MissingCurrentOdometer");
                }
            }
            else
            {
                odometerStatus = L(localizer, "Timeline.Status.MissingOdometerForCalculation");
            }
        }

        var formattedDueDate = dateFormatService.FormatDate(dueDate, culturePreferences);
        nextServiceText = nextOdometerText is null
            ? formattedDueDate
            : LF(localizer, "Timeline.Detail.DateAndOdometer", formattedDueDate, nextOdometerText);

        var dateStatus = BuildExpirationStatusCore(dueDate, today, reminderDays, localizer, culturePreferences);
        statusText = JoinParts(dateStatus, odometerStatus);
        if (string.IsNullOrWhiteSpace(statusText))
        {
            statusText = L(localizer, "Timeline.Status.NoAlert");
        }

        return true;
    }

    internal static int GetReminderDays(VehimapSettings settings, string key, int defaultValue)
    {
        var raw = settings.GetValue("notifications", key, defaultValue.ToString(CultureInfo.InvariantCulture));
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= 0 && value <= 3650
            ? value
            : defaultValue;
    }

    internal static int GetMaintenanceReminderDays(VehimapSettings settings) => GetReminderDays(settings, "maintenance_reminder_days", 31);

    internal static int GetMaintenanceReminderKm(VehimapSettings settings)
    {
        var raw = settings.GetValue("notifications", "maintenance_reminder_km", "1000");
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value is > 0 and <= 999999
            ? value
            : 1000;
    }

    internal static bool TryParseDueDate(string? text, out DateOnly date) =>
        VehicleDateService.TryGetDueDate(text, out date);

    internal static string BuildExpirationStatus(DateOnly dueDate, DateOnly today, int reminderDays) =>
        BuildExpirationStatusCore(
            dueDate,
            today,
            reminderDays,
            CreateDefaultLocalizer(),
            AppLocaleDefaultsService.GetCurrentCultureDefaults().ToCulturePreferences());

    private string BuildExpirationStatusText(DateOnly dueDate, DateOnly today, int reminderDays) =>
        BuildExpirationStatusCore(dueDate, today, reminderDays, _localizer, _culturePreferences);

    private static string BuildExpirationStatusCore(
        DateOnly dueDate,
        DateOnly today,
        int reminderDays,
        IAppLocalizer localizer,
        AppCulturePreferences culturePreferences)
    {
        if (dueDate < today)
        {
            return L(localizer, "Timeline.Status.Overdue");
        }

        var daysLeft = dueDate.DayNumber - today.DayNumber;
        if (daysLeft <= reminderDays)
        {
            return daysLeft < 1
                ? L(localizer, "Timeline.Status.Today")
                : PluralizationService.Format(localizer, culturePreferences, "Timeline.Status.DaysLeft", daysLeft, daysLeft);
        }

        return string.Empty;
    }

    private static int GetReminderDaysFromReminder(VehicleReminder reminder)
    {
        return int.TryParse(reminder.ReminderDays, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= 0
            ? value
            : 30;
    }

    // A service may be recorded without a matching history entry. Older readings cannot extend the interval.
    public static long RemainingServiceDistance(int intervalKm, int lastServiceOdometer, int currentOdometer) =>
        (long)lastServiceOdometer + intervalKm - Math.Max(lastServiceOdometer, currentOdometer);

    public static int? GetCurrentOdometer(VehimapDataSet dataSet, string vehicleId)
    {
        int? max = null;
        foreach (var entry in dataSet.HistoryEntries)
            if (entry.VehicleId == vehicleId) Include(entry.Odometer);
        foreach (var entry in dataSet.FuelEntries)
            if (entry.VehicleId == vehicleId) Include(entry.Odometer);
        return max;

        void Include(string value)
        {
            if (VehimapValueParser.TryParseOdometer(value, out var km) && (max is null || km > max))
                max = km;
        }
    }

    private static Dictionary<string, int?> BuildCurrentOdometerLookup(VehimapDataSet dataSet)
    {
        var result = new Dictionary<string, int?>(StringComparer.Ordinal);

        foreach (var vehicle in dataSet.Vehicles)
        {
            result[vehicle.Id] = null;
        }

        foreach (var entry in dataSet.HistoryEntries)
        {
            if (!VehimapValueParser.TryParseOdometer(entry.Odometer, out var odometer))
            {
                continue;
            }

            var current = result.GetValueOrDefault(entry.VehicleId);
            if (!current.HasValue || odometer > current.Value)
            {
                result[entry.VehicleId] = odometer;
            }
        }

        foreach (var entry in dataSet.FuelEntries)
        {
            if (!VehimapValueParser.TryParseOdometer(entry.Odometer, out var odometer))
            {
                continue;
            }

            var current = result.GetValueOrDefault(entry.VehicleId);
            if (!current.HasValue || odometer > current.Value)
            {
                result[entry.VehicleId] = odometer;
            }
        }

        return result;
    }

    private static bool TryParsePositiveInteger(string? text, out int value)
    {
        return int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0;
    }

    private static string BuildVehicleDetail(Vehicle vehicle) => JoinParts(vehicle.Plate, vehicle.MakeModel);

    private string FormatEventDate(DateOnly date) =>
        _dateFormatService.FormatDate(date, _culturePreferences);

    private string FormatCostStatus(string? value)
    {
        if (VehimapValueParser.TryParseMoney(value, out var money))
        {
            return LF("Timeline.Value.Cost", _numberFormatService.FormatMoney(money, _culturePreferences, _currency));
        }

        return string.IsNullOrWhiteSpace(value) ? L("Timeline.Value.NoCost") : value;
    }

    private string FormatFuelVolume(string? liters)
    {
        if (string.IsNullOrWhiteSpace(liters))
        {
            return string.Empty;
        }

        if (!VehimapValueParser.TryParseDecimalNumber(liters, out var parsed))
        {
            return liters.Trim();
        }

        var normalized = _unitFormatService.Normalize(_unitPreferences);
        var displayedVolume = _unitFormatService.ConvertVolumeFromLiters(parsed, normalized);
        var decimalPlaces = displayedVolume == Math.Round(displayedVolume, 0) ? 0 : 2;
        return _unitFormatService.FormatVolumeFromLiters(parsed, _culturePreferences, normalized, decimalPlaces);
    }

    private string FormatOdometerText(string? odometer)
    {
        if (!VehimapValueParser.TryParseOdometer(odometer, out var parsed))
        {
            return string.Empty;
        }

        return FormatDistance(parsed);
    }

    private string FormatReminderRepeatMode(string? repeatMode)
    {
        return string.IsNullOrWhiteSpace(repeatMode) ? L("Timeline.Value.NoRepeat") : LegacyKnownValueDisplayService.FormatReminderRepeatMode(repeatMode, _localizer);
    }

    private string FormatFuelType(string? fuelType) =>
        LegacyKnownValueDisplayService.FormatFuelType(fuelType, _localizer);

    private string FormatRecordType(string? recordType) =>
        LegacyKnownValueDisplayService.FormatRecordType(recordType, _localizer);

    private static string JoinParts(params string?[] parts)
    {
        return string.Join(" | ", parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));
    }

    private static string ValueOrFallback(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;

    private string FormatDistance(decimal kilometers) =>
        FormatDistance(_unitFormatService, _culturePreferences, _unitPreferences, kilometers);

    private static string FormatDistance(
        IAppUnitFormatService unitFormatService,
        AppCulturePreferences culturePreferences,
        AppUnitPreferences unitPreferences,
        decimal kilometers) =>
        unitFormatService.FormatDistanceFromKilometers(kilometers, culturePreferences, unitPreferences, decimalPlaces: 0);

    private static IAppLocalizer CreateDefaultLocalizer() =>
        new ResourceAppLocalizer();

    private string L(string key) => _localizer.GetString(key);

    private string LF(string key, params object?[] args) => _localizer.Format(key, args);

    private static string L(IAppLocalizer localizer, string key) => localizer.GetString(key);

    private static string LF(IAppLocalizer localizer, string key, params object?[] args) => localizer.Format(key, args);
}
