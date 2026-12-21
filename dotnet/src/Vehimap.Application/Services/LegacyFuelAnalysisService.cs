// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Services;

public sealed class LegacyFuelAnalysisService : IFuelAnalysisService
{
    private const decimal ConsumptionOutlierHighMultiplier = 1.4m;
    private const decimal ConsumptionOutlierLowMultiplier = 0.6m;
    private const decimal PriceOutlierHighMultiplier = 1.3m;
    private const decimal PriceOutlierLowMultiplier = 0.7m;

    private readonly IAppLocalizer _localizer;
    private readonly IAppNumberFormatService _numberFormatService;
    private readonly IAppUnitFormatService _unitFormatService;
    private readonly IAppDateFormatService _dateFormatService;
    private AppCulturePreferences _culturePreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToCulturePreferences();
    private AppUnitPreferences _unitPreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToUnitPreferences();

    public LegacyFuelAnalysisService()
        : this(new ResourceAppLocalizer())
    {
    }

    public LegacyFuelAnalysisService(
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
    }

    public FuelAnalysisSummary BuildVehicleFuelAnalysis(VehimapDataSet dataSet, string vehicleId)
    {
        ArgumentNullException.ThrowIfNull(dataSet);

        return Analyze(vehicleId, dataSet.FuelEntries.Where(item => item.VehicleId == vehicleId));
    }

    public IEnumerable<(Vehicle Vehicle, FuelAnalysisWarning Warning)> BuildFleetWarnings(VehimapDataSet dataSet)
    {
        var entries = dataSet.FuelEntries.ToLookup(item => item.VehicleId, StringComparer.Ordinal);
        foreach (var vehicle in dataSet.Vehicles)
        {
            foreach (var warning in Analyze(vehicle.Id, entries[vehicle.Id]).Warnings)
                yield return (vehicle, warning);
        }
    }

    private FuelAnalysisSummary Analyze(string vehicleId, IEnumerable<FuelEntry> entries)
    {
        var warnings = new List<FuelAnalysisWarning>();
        var parsedEntries = entries
            .Select(item => ParseEntry(item, warnings))
            .ToList();

        AddOdometerRegressionWarnings(parsedEntries, warnings);
        var segments = BuildConsumptionSegments(parsedEntries, warnings, out var incompleteConsumption);
        AddAvailabilityWarning(parsedEntries.Count, parsedEntries, segments, warnings);
        AddPriceOutlierWarnings(parsedEntries, warnings);

        var totalLiters = AnalysisMath.Sum(parsedEntries, item => item.Liters ?? 0m);
        var totalCost = AnalysisMath.Sum(parsedEntries, item => item.TotalCost ?? 0m);
        var averagePrice = CalculateAveragePrice(parsedEntries);
        var totalSegmentDistance = segments.Sum(item => (long)item.DistanceKm);
        var totalSegmentLiters = AnalysisMath.Sum(segments, item => item.Liters);
        var averageConsumption = incompleteConsumption ? null : Consumption(totalSegmentLiters, totalSegmentDistance);
        if (averageConsumption is decimal average)
            AddConsumptionOutlierWarnings(segments, average, warnings);
        if (incompleteConsumption || totalLiters is null || totalCost is null
            || (segments.Count > 0 && averageConsumption is null)
            || (averagePrice is null && parsedEntries.Any(item => item.Liters.HasValue && item.TotalCost.HasValue)))
        {
            warnings.Add(new FuelAnalysisWarning("fuel-analysis-range", null, FuelAnalysisWarningSeverity.Warning,
                L("FuelAnalysis.Warning.OutOfRange.Title"), L("FuelAnalysis.Warning.OutOfRange.Description")));
        }
        var bestSegment = incompleteConsumption ? null : segments.MinBy(item => item.ConsumptionLitersPer100Km);
        var worstSegment = incompleteConsumption ? null : segments.MaxBy(item => item.ConsumptionLitersPer100Km);

        return new FuelAnalysisSummary(
            vehicleId,
            parsedEntries.Count,
            totalLiters,
            totalCost,
            averagePrice,
            averageConsumption,
            bestSegment,
            worstSegment,
            BuildStatus(parsedEntries.Count, segments.Count),
            segments,
            BuildGroupSummaries(parsedEntries),
            warnings
                .OrderByDescending(item => item.Severity)
                .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.Id, StringComparer.Ordinal)
                .ToList());
    }

    private ParsedFuelEntry ParseEntry(FuelEntry entry, ICollection<FuelAnalysisWarning> warnings)
    {
        DateOnly? date = null;
        if (VehimapValueParser.TryParseEventDate(entry.EntryDate, out var parsedDate))
        {
            date = parsedDate;
        }

        int? odometer = null;
        if (VehimapValueParser.TryParseOdometer(entry.Odometer, out var parsedOdometer))
        {
            odometer = parsedOdometer;
        }
        else if (!string.IsNullOrWhiteSpace(entry.Odometer))
        {
            warnings.Add(new FuelAnalysisWarning(
                $"fuel-analysis-odometer-{entry.Id}",
                entry.Id,
                FuelAnalysisWarningSeverity.Warning,
                L("FuelAnalysis.Warning.OdometerInvalid.Title"),
                LF("FuelAnalysis.Warning.OdometerInvalid.Description", FormatEntryDate(entry))));
        }

        decimal? liters = null;
        if (VehimapValueParser.TryParseDecimalNumber(entry.Liters, out var parsedLiters) && parsedLiters > 0m)
        {
            liters = parsedLiters;
        }
        else if (!string.IsNullOrWhiteSpace(entry.Liters))
        {
            warnings.Add(new FuelAnalysisWarning(
                $"fuel-analysis-amount-{entry.Id}",
                entry.Id,
                FuelAnalysisWarningSeverity.Warning,
                L("FuelAnalysis.Warning.FuelAmountInvalid.Title"),
                LF("FuelAnalysis.Warning.FuelAmountInvalid.Description", FormatEntryDate(entry))));
        }

        decimal? totalCost = null;
        if (VehimapValueParser.TryParseMoney(entry.TotalCost, out var parsedTotalCost) && parsedTotalCost >= 0m)
        {
            totalCost = parsedTotalCost;
        }
        else if (!string.IsNullOrWhiteSpace(entry.TotalCost))
        {
            warnings.Add(new FuelAnalysisWarning(
                $"fuel-analysis-cost-{entry.Id}",
                entry.Id,
                FuelAnalysisWarningSeverity.Warning,
                L("FuelAnalysis.Warning.CostInvalid.Title"),
                LF("FuelAnalysis.Warning.CostInvalid.Description", FormatEntryDate(entry))));
        }

        return new ParsedFuelEntry(entry, date, odometer, liters, totalCost);
    }

    private void AddOdometerRegressionWarnings(
        IReadOnlyList<ParsedFuelEntry> parsedEntries,
        ICollection<FuelAnalysisWarning> warnings)
    {
        ParsedFuelEntry? previous = null;
        foreach (var current in parsedEntries
                     .Where(item => item.Date.HasValue && item.Odometer.HasValue)
                     .OrderBy(item => item.Date!.Value)
                     .ThenBy(item => item.Odometer!.Value)
                     .ThenBy(item => item.Entry.Id, StringComparer.Ordinal))
        {
            if (previous is not null && current.Odometer!.Value < previous.Odometer!.Value)
            {
                warnings.Add(new FuelAnalysisWarning(
                    $"fuel-analysis-odometer-regression-{current.Entry.Id}",
                    current.Entry.Id,
                    FuelAnalysisWarningSeverity.Warning,
                    L("FuelAnalysis.Warning.OdometerRegression.Title"),
                    LF(
                        "FuelAnalysis.Warning.OdometerRegression.Description",
                        FormatEntryDate(current.Entry),
                        FormatOdometer(current.Odometer.Value),
                        FormatOdometer(previous.Odometer.Value))));
            }

            previous = current;
        }
    }

    private static decimal? Consumption(decimal? liters, long distance)
    {
        if (distance <= 0) return null;
        // Scale first for tiny volumes, but divide first when scaling would overflow.
        return AnalysisMath.Multiply(liters, 100m) is decimal scaled
            ? AnalysisMath.Divide(scaled, distance)
            : AnalysisMath.Multiply(AnalysisMath.Divide(liters, distance), 100m);
    }

    private IReadOnlyList<FuelConsumptionSegment> BuildConsumptionSegments(
        IReadOnlyList<ParsedFuelEntry> parsedEntries,
        ICollection<FuelAnalysisWarning> warnings,
        out bool incompleteConsumption)
    {
        incompleteConsumption = false;
        var segments = new List<FuelConsumptionSegment>();
        // An undated purchase cannot safely be placed outside any full-tank interval.
        if (parsedEntries.Any(item => !item.Date.HasValue))
        {
            return segments;
        }

        var ambiguousDates = parsedEntries
            .GroupBy(item => item.Date!.Value)
            .Where(group => group.Count() > 1 && group.Any(item => !item.Odometer.HasValue))
            .Select(group => group.Key)
            .ToHashSet();
        var orderedEntries = parsedEntries
            .OrderBy(item => item.Date!.Value)
            .ThenBy(item => item.Odometer)
            .ThenBy(item => item.Entry.Id, StringComparer.Ordinal)
            .ToList();

        ParsedFuelEntry? previousSample = null;
        ParsedFuelEntry? lastFullTank = null;
        decimal? windowLiters = 0m;
        decimal? windowCost = 0m;
        var windowHasMissingLiters = false;
        var windowHasMissingCost = false;
        var windowHasOdometerRegression = false;
        var hasAmbiguousOrder = false;

        foreach (var sample in orderedEntries)
        {
            // Samples are date-ordered. A shared full-tank boundary belongs to both windows.
            var ambiguousDay = ambiguousDates.Contains(sample.Date!.Value);
            hasAmbiguousOrder |= ambiguousDay;
            if (sample.Odometer.HasValue && previousSample is not null && sample.Odometer.Value < previousSample.Odometer!.Value)
            {
                windowHasOdometerRegression = true;
            }

            if (sample.Odometer.HasValue)
            {
                previousSample = sample;
            }

            if (lastFullTank is null)
            {
                if (sample.Entry.FullTank && sample.Odometer.HasValue)
                {
                    lastFullTank = sample;
                    hasAmbiguousOrder = ambiguousDay;
                    windowLiters = 0m;
                    windowCost = 0m;
                    windowHasMissingLiters = false;
                    windowHasMissingCost = false;
                    windowHasOdometerRegression = false;
                }

                continue;
            }

            if (sample.Liters.HasValue)
            {
                windowLiters = AnalysisMath.Add(windowLiters, sample.Liters);
            }
            else
            {
                windowHasMissingLiters = true;
            }

            if (sample.TotalCost.HasValue)
            {
                windowCost = AnalysisMath.Add(windowCost, sample.TotalCost);
            }
            else
            {
                windowHasMissingCost = true;
            }

            if (!sample.Entry.FullTank || !sample.Odometer.HasValue)
            {
                continue;
            }

            var distance = sample.Odometer!.Value - lastFullTank.Odometer!.Value;
            if (distance > 0 && !windowHasMissingLiters && !windowHasOdometerRegression && !hasAmbiguousOrder)
            {
                if (windowLiters is not decimal liters || Consumption(liters, distance) is not decimal consumption)
                {
                    incompleteConsumption = true;
                }
                else
                {
                    segments.Add(new FuelConsumptionSegment(
                        $"fuel-segment-{lastFullTank.Entry.Id}-{sample.Entry.Id}",
                        lastFullTank.Entry.Id,
                        sample.Entry.Id,
                        lastFullTank.Date!.Value,
                        sample.Date!.Value,
                        lastFullTank.Odometer.Value,
                        sample.Odometer.Value,
                        distance,
                        liters,
                        windowCost,
                        consumption,
                        !windowHasMissingCost ? AnalysisMath.Divide(windowCost, liters) : null,
                        !windowHasMissingCost ? AnalysisMath.Divide(windowCost, distance) : null));
                }
            }
            else if (distance <= 0)
            {
                warnings.Add(new FuelAnalysisWarning(
                    $"fuel-analysis-segment-distance-{sample.Entry.Id}",
                    sample.Entry.Id,
                    FuelAnalysisWarningSeverity.Warning,
                    L("FuelAnalysis.Warning.SegmentUnavailable.Title"),
                    LF("FuelAnalysis.Warning.SegmentUnavailable.Description", FormatEntryDate(sample.Entry))));
            }

            lastFullTank = sample;
            hasAmbiguousOrder = ambiguousDay;
            windowLiters = 0m;
            windowCost = 0m;
            windowHasMissingLiters = false;
            windowHasMissingCost = false;
            windowHasOdometerRegression = false;
        }

        return segments;
    }

    private void AddAvailabilityWarning(
        int entryCount,
        IReadOnlyList<ParsedFuelEntry> parsedEntries,
        IReadOnlyList<FuelConsumptionSegment> segments,
        ICollection<FuelAnalysisWarning> warnings)
    {
        if (entryCount == 0 || segments.Count > 0)
        {
            return;
        }

        var fullTankWithOdometerCount = parsedEntries.Count(item => item.Entry.FullTank && item.Date.HasValue && item.Odometer.HasValue);
        var description = fullTankWithOdometerCount < 2
            ? L("FuelAnalysis.Warning.ConsumptionUnavailable.Description.FullTanks")
            : L("FuelAnalysis.Warning.ConsumptionUnavailable.Description.InvalidSegments");

        warnings.Add(new FuelAnalysisWarning(
            "fuel-analysis-consumption-unavailable",
            null,
            FuelAnalysisWarningSeverity.Info,
            L("FuelAnalysis.Warning.ConsumptionUnavailable.Title"),
            description));
    }

    private void AddConsumptionOutlierWarnings(
        IReadOnlyList<FuelConsumptionSegment> segments,
        decimal average,
        ICollection<FuelAnalysisWarning> warnings)
    {
        if (segments.Count < 3)
        {
            return;
        }

        var high = AnalysisMath.Multiply(average, ConsumptionOutlierHighMultiplier);
        var low = AnalysisMath.Multiply(average, ConsumptionOutlierLowMultiplier);
        foreach (var segment in segments)
        {
            if (segment.ConsumptionLitersPer100Km > high)
            {
                warnings.Add(new FuelAnalysisWarning(
                    $"fuel-analysis-consumption-high-{segment.EndFuelEntryId}",
                    segment.EndFuelEntryId,
                    FuelAnalysisWarningSeverity.Info,
                    L("FuelAnalysis.Warning.ConsumptionHigh.Title"),
                    LF("FuelAnalysis.Warning.ConsumptionHigh.Description", FormatDate(segment.EndDate))));
            }
            else if (segment.ConsumptionLitersPer100Km < low)
            {
                warnings.Add(new FuelAnalysisWarning(
                    $"fuel-analysis-consumption-low-{segment.EndFuelEntryId}",
                    segment.EndFuelEntryId,
                    FuelAnalysisWarningSeverity.Info,
                    L("FuelAnalysis.Warning.ConsumptionLow.Title"),
                    LF("FuelAnalysis.Warning.ConsumptionLow.Description", FormatDate(segment.EndDate))));
            }
        }
    }

    private void AddPriceOutlierWarnings(
        IReadOnlyList<ParsedFuelEntry> parsedEntries,
        ICollection<FuelAnalysisWarning> warnings)
    {
        var priceSamples = parsedEntries
            .Where(item => item.PricePerLiter.HasValue)
            .ToList();
        if (priceSamples.Count < 5)
        {
            return;
        }

        if (CalculateAveragePrice(priceSamples) is not decimal average || average <= 0)
        {
            return;
        }

        var high = AnalysisMath.Multiply(average, PriceOutlierHighMultiplier);
        var low = AnalysisMath.Multiply(average, PriceOutlierLowMultiplier);
        foreach (var sample in priceSamples)
        {
            if (sample.PricePerLiter > high)
            {
                warnings.Add(new FuelAnalysisWarning(
                    $"fuel-analysis-price-high-{sample.Entry.Id}",
                    sample.Entry.Id,
                    FuelAnalysisWarningSeverity.Info,
                    L("FuelAnalysis.Warning.PriceHigh.Title"),
                    LF("FuelAnalysis.Warning.PriceHigh.Description", FormatEntryDate(sample.Entry))));
            }
            else if (sample.PricePerLiter < low)
            {
                warnings.Add(new FuelAnalysisWarning(
                    $"fuel-analysis-price-low-{sample.Entry.Id}",
                    sample.Entry.Id,
                    FuelAnalysisWarningSeverity.Info,
                    L("FuelAnalysis.Warning.PriceLow.Title"),
                    LF("FuelAnalysis.Warning.PriceLow.Description", FormatEntryDate(sample.Entry))));
            }
        }
    }

    private IReadOnlyList<FuelGroupSummary> BuildGroupSummaries(IReadOnlyList<ParsedFuelEntry> parsedEntries)
    {
        return parsedEntries
            .GroupBy(item => new
            {
                Station = NormalizeGroupValue(item.Entry.Station, L("FuelAnalysis.Group.UnknownStation")),
                FuelType = NormalizeGroupValue(item.Entry.FuelType, L("FuelAnalysis.Group.UnknownFuelType")),
                FuelDetail = NormalizeGroupValue(item.Entry.FuelDetail, L("FuelAnalysis.Group.UnknownFuelDetail"))
            })
            .Select(group =>
            {
                var totalLiters = AnalysisMath.Sum(group, item => item.Liters ?? 0m);
                var totalCost = AnalysisMath.Sum(group, item => item.TotalCost ?? 0m);
                var latest = group
                    .OrderByDescending(item => item.Date.HasValue)
                    .ThenByDescending(item => item.Date)
                    .ThenByDescending(item => item.Odometer.HasValue)
                    .ThenByDescending(item => item.Odometer)
                    .ThenBy(item => item.Entry.Id, StringComparer.Ordinal)
                    .First();

                return new FuelGroupSummary(
                    $"fuel-group-{group.Key.Station}-{group.Key.FuelType}-{group.Key.FuelDetail}",
                    latest.Entry.Id,
                    group.Key.Station,
                    group.Key.FuelType,
                    group.Key.FuelDetail,
                    group.Count(),
                    totalLiters,
                    totalCost,
                    CalculateAveragePrice(group),
                    latest.Date);
            })
            .OrderByDescending(item => item.TotalCost)
            .ThenByDescending(item => item.EntryCount)
            .ThenBy(item => item.Station, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.FuelType, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static decimal? CalculateAveragePrice(IEnumerable<ParsedFuelEntry> entries)
    {
        // Missing prices/volumes are unknown, not free fuel or a zero-volume purchase.
        var samples = entries.Where(item => item.Liters is > 0m && item.TotalCost.HasValue).ToArray();
        return AnalysisMath.Divide(AnalysisMath.Sum(samples, item => item.TotalCost), AnalysisMath.Sum(samples, item => item.Liters));
    }

    private string BuildStatus(int entryCount, int segmentCount)
    {
        if (entryCount == 0)
        {
            return L("FuelAnalysis.Status.NoEntries");
        }

        if (segmentCount == 0)
        {
            return L("FuelAnalysis.Status.Unavailable");
        }

        return segmentCount == 1
            ? L("FuelAnalysis.Status.OneSegment")
            : LF("FuelAnalysis.Status.ManySegments", segmentCount);
    }

    private static string NormalizeGroupValue(string? value, string fallback)
    {
        var normalized = (value ?? string.Empty).Trim();
        return string.IsNullOrWhiteSpace(normalized) ? fallback : normalized;
    }

    private string FormatEntryDate(FuelEntry entry) =>
        string.IsNullOrWhiteSpace(entry.EntryDate)
            ? L("Common.NoDate")
            : VehimapValueParser.TryParseEventDate(entry.EntryDate, out var date) ? FormatDate(date) : entry.EntryDate;

    private string FormatDate(DateOnly value) =>
        _dateFormatService.FormatDate(value, _culturePreferences);

    private string L(string key) => _localizer.GetString(key);

    private string LF(string key, params object?[] args) => _localizer.Format(key, args);

    private string FormatOdometer(int odometerKm) =>
        _unitFormatService.FormatDistanceFromKilometers(odometerKm, _culturePreferences, _unitPreferences, decimalPlaces: 0);

    private sealed record ParsedFuelEntry(
        FuelEntry Entry,
        DateOnly? Date,
        int? Odometer,
        decimal? Liters,
        decimal? TotalCost)
    {
        public decimal? PricePerLiter =>
            Liters is > 0m && TotalCost is > 0m
                ? AnalysisMath.Divide(TotalCost, Liters)
                : null;
    }
}
