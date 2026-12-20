// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Services;

public sealed class LegacyCostAnalysisService : ICostAnalysisService
{
    private readonly IAppLocalizer _localizer;
    private readonly IAppDateFormatService _dateFormatService;
    private AppCulturePreferences _culturePreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToCulturePreferences();

    public LegacyCostAnalysisService(IAppLocalizer? localizer = null, IAppDateFormatService? dateFormatService = null)
    {
        _localizer = localizer ?? new ResourceAppLocalizer();
        _dateFormatService = dateFormatService ?? new AppDateFormatService();
    }

    public void ApplySupportedSettings(DesktopSupportedSettingsSnapshot settings)
    {
        _culturePreferences = new AppCulturePreferences(
            settings.Language,
            settings.ThousandsSeparator,
            settings.DecimalSeparator);
    }

    public CostAnalysisSummary BuildYearToDateSummary(VehimapDataSet dataSet, DateOnly today)
    {
        var currentStart = new DateOnly(today.Year, 1, 1);
        return BuildPeriodSummary(dataSet, currentStart, today);
    }

    public CostAnalysisSummary BuildPeriodSummary(VehimapDataSet dataSet, DateOnly periodStart, DateOnly periodEnd)
    {
        if (periodEnd < periodStart)
        {
            (periodStart, periodEnd) = (periodEnd, periodStart);
        }

        var current = BuildPeriodTotals(dataSet, periodStart, periodEnd);
        CostAnalysisSummary? previous = null;
        if (periodStart.Year > 1)
        {
            var previousStart = periodStart.AddYears(-1);
            var previousEnd = previousStart.AddDays(periodEnd.DayNumber - periodStart.DayNumber);
            previous = BuildPeriodTotals(dataSet, previousStart, previousEnd);
        }

        return new CostAnalysisSummary(
            BuildPeriodLabel(periodStart, periodEnd),
            periodStart,
            periodEnd,
            current.TotalCost,
            current.DistanceKm,
            current.CostPerKm,
            previous?.TotalCost,
            previous?.CostPerKm,
            AnalysisMath.Add(current.TotalCost, -(previous?.TotalCost)),
            AnalysisMath.Add(current.CostPerKm, -(previous?.CostPerKm)),
            current.ActiveVehicleCount,
            current.ActiveWithoutCostCount,
            current.CostPerKmUnavailableCount,
            current.Vehicles);
    }

    private CostAnalysisSummary BuildPeriodTotals(VehimapDataSet dataSet, DateOnly periodStart, DateOnly periodEnd)
    {
        var metaByVehicleId = dataSet.VehicleMetaEntries
            .GroupBy(item => item.VehicleId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var vehicleRows = dataSet.Vehicles.ToDictionary(
            vehicle => vehicle.Id,
            vehicle => new VehicleCostAccumulator(vehicle, IsVehicleInactive(vehicle, metaByVehicleId)),
            StringComparer.Ordinal);

        foreach (var entry in dataSet.FuelEntries)
        {
            if (!vehicleRows.TryGetValue(entry.VehicleId, out var row))
            {
                continue;
            }

            if (VehimapValueParser.TryParseEventDate(entry.EntryDate, out var date)
                && VehimapValueParser.TryParseOdometer(entry.Odometer, out var odometer)
                && date >= periodStart
                && date <= periodEnd)
            {
                row.OdometerSamples.Add(new OdometerPeriodSample(date, odometer));
            }

            if (!string.IsNullOrWhiteSpace(entry.TotalCost)
                && VehimapValueParser.TryParseEventDate(entry.EntryDate, out date)
                && date >= periodStart
                && date <= periodEnd
                && VehimapValueParser.TryParseMoney(entry.TotalCost, out var amount))
            {
                row.FuelCost = AnalysisMath.Add(row.FuelCost, amount);
            }
        }

        foreach (var entry in dataSet.HistoryEntries)
        {
            if (!vehicleRows.TryGetValue(entry.VehicleId, out var row))
            {
                continue;
            }

            if (VehimapValueParser.TryParseEventDate(entry.EventDate, out var date)
                && VehimapValueParser.TryParseOdometer(entry.Odometer, out var odometer)
                && date >= periodStart
                && date <= periodEnd)
            {
                row.OdometerSamples.Add(new OdometerPeriodSample(date, odometer));
            }

            if (!string.IsNullOrWhiteSpace(entry.Cost)
                && VehimapValueParser.TryParseEventDate(entry.EventDate, out date)
                && date >= periodStart
                && date <= periodEnd
                && VehimapValueParser.TryParseMoney(entry.Cost, out var amount))
            {
                row.HistoryCost = AnalysisMath.Add(row.HistoryCost, amount);
            }
        }

        foreach (var entry in dataSet.Records)
        {
            if (!vehicleRows.TryGetValue(entry.VehicleId, out var row))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(entry.Price)
                && VehimapValueParser.TryResolveRecordDate(entry, out var date)
                && date >= periodStart
                && date <= periodEnd
                && VehimapValueParser.TryParseMoney(entry.Price, out var amount))
            {
                row.RecordCost = AnalysisMath.Add(row.RecordCost, amount);
            }
        }

        var rows = vehicleRows.Values
            .Select(BuildVehicleBreakdown)
            .OrderByDescending(item => item.TotalCost)
            .ThenBy(item => item.VehicleName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var totalCost = AnalysisMath.Sum(rows, item => item.TotalCost);
        long? totalDistance = rows.Any(item => item.DistanceKm.HasValue)
            ? rows.Sum(item => (long)item.DistanceKm.GetValueOrDefault()) : null;
        var totalCostPerKm = AnalysisMath.Divide(totalCost, totalDistance);
        var activeVehicles = vehicleRows.Values.Count(item => !item.IsInactive);
        var activeWithoutCost = vehicleRows.Values.Count(item => !item.IsInactive && item.TotalCost <= 0m);
        var unavailableCostPerKm = rows.Count(item => !item.TotalCost.HasValue || item.TotalCost > 0m && !item.CostPerKm.HasValue);

        return new CostAnalysisSummary(
            BuildPeriodLabel(periodStart, periodEnd),
            periodStart,
            periodEnd,
            totalCost,
            totalDistance,
            totalCostPerKm,
            0m,
            null,
            0m,
            null,
            activeVehicles,
            activeWithoutCost,
            unavailableCostPerKm,
            rows);
    }

    private VehicleCostBreakdown BuildVehicleBreakdown(VehicleCostAccumulator row)
    {
        var total = row.TotalCost;
        var orderedSamples = row.OdometerSamples
            .OrderBy(item => item.Date)
            .ThenBy(item => item.Odometer)
            .ToList();

        var hasRegression = false;
        for (var index = 1; index < orderedSamples.Count; index++)
        {
            if (orderedSamples[index].Odometer < orderedSamples[index - 1].Odometer)
            {
                hasRegression = true;
                break;
            }
        }

        int? distanceKm = null;
        decimal? costPerKm = null;
        string status;

        if (total <= 0m && !row.IsInactive)
        {
            status = L("CostAnalysis.Status.NoCost");
        }
        else if (hasRegression)
        {
            status = L("CostAnalysis.Status.OdometerRegression");
        }
        else if (orderedSamples.Count < 2)
        {
            status = total > 0m
                ? L("CostAnalysis.Status.MissingDistanceWithCost")
                : L("CostAnalysis.Status.NoDistance");
        }
        else
        {
            var first = orderedSamples.First().Odometer;
            var last = orderedSamples.Last().Odometer;
            distanceKm = Math.Max(0, last - first);
            if (distanceKm > 0)
            {
                costPerKm = AnalysisMath.Divide(total, distanceKm);
                status = L("CostAnalysis.Status.Ok");
            }
            else
            {
                status = total > 0m
                    ? L("CostAnalysis.Status.ZeroDistanceWithCost")
                    : L("CostAnalysis.Status.NoMovement");
            }
        }

        if (!total.HasValue)
        {
            status = L("CostAnalysis.Status.OutOfRange");
        }
        else if (row.IsInactive && total <= 0m)
        {
            status = L("CostAnalysis.Status.Inactive");
        }

        return new VehicleCostBreakdown(
            row.Vehicle.Id,
            row.Vehicle.Name,
            row.Vehicle.Category,
            row.FuelCost,
            row.HistoryCost,
            row.RecordCost,
            total,
            distanceKm,
            costPerKm,
            status);
    }

    private string BuildPeriodLabel(DateOnly start, DateOnly end) =>
        LF("CostAnalysis.PeriodLabel", FormatPeriodDate(start), FormatPeriodDate(end));

    private string FormatPeriodDate(DateOnly date) =>
        _dateFormatService.FormatDate(date, _culturePreferences);

    private string L(string key) => _localizer.GetString(key);

    private string LF(string key, params object?[] args) => _localizer.Format(key, args);

    private static bool IsVehicleInactive(Vehicle vehicle, IReadOnlyDictionary<string, VehicleMeta> metaByVehicleId)
    {
        var state = metaByVehicleId.TryGetValue(vehicle.Id, out var meta)
            ? (meta.State ?? string.Empty).Trim()
            : string.Empty;

        return state.Equals("Archiv", StringComparison.OrdinalIgnoreCase)
               || state.Equals("Odstaveno", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class VehicleCostAccumulator
    {
        public VehicleCostAccumulator(Vehicle vehicle, bool isInactive)
        {
            Vehicle = vehicle;
            IsInactive = isInactive;
        }

        public Vehicle Vehicle { get; }

        public bool IsInactive { get; }

        public decimal? FuelCost { get; set; } = 0m;

        public decimal? HistoryCost { get; set; } = 0m;

        public decimal? RecordCost { get; set; } = 0m;

        public decimal? TotalCost => AnalysisMath.Add(AnalysisMath.Add(FuelCost, HistoryCost), RecordCost);

        public List<OdometerPeriodSample> OdometerSamples { get; } = [];
    }

    private sealed record OdometerPeriodSample(DateOnly Date, int Odometer);
}
