// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Services;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class AnalysisBoundaryTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);
    private static readonly string Max = decimal.MaxValue.ToString(CultureInfo.InvariantCulture);
    private static readonly Vehicle Car = new("a", "Test", "", "", "", "", "", "", "", "", "", "");
    private static readonly DesktopSupportedSettingsSnapshot Miles = new(
        30, 30, 30, 1000, false, false, false, false, 1, 30, "en-US", "comma", "dot", "mi", "us_gal", "USD");

    private static FuelEntry Fuel(int day, int odometer, string volume, string cost, bool full = true) =>
        new($"f{day}", Car.Id, $"{day}.1.2026", odometer.ToString(CultureInfo.InvariantCulture), volume, cost, full, "", "");

    [Theory]
    [InlineData("cs-CZ", "nedostupné", "číselný rozsah")]
    [InlineData("en-US", "unavailable", "numeric range")]
    public void Unrepresentable_costs_do_not_become_partial_totals_or_zero(string language, string unavailable, string warning)
    {
        var strings = new ResourceAppLocalizer(CultureInfo.GetCultureInfo(language));
        var data = new VehimapDataSet
        {
            Vehicles = [Car, Car with { Id = "b" }],
            HistoryEntries =
            [
                new("h1", "a", "1.1.2026", "", "1", Max, ""),
                new("h2", "a", "2.1.2026", "", "2", "0.01", ""),
                new("h3", "b", "1.1.2026", "", "0", "50", "")
            ],
            FuelEntries = [Fuel(3, 10, "15.5", "20")]
        };
        var costs = new LegacyCostAnalysisService(strings).BuildYearToDateSummary(data, Today);
        var row = costs.Vehicles.Single(item => item.VehicleId == "a");
        Assert.Null(row.HistoryCost);
        Assert.Null(row.TotalCost);
        Assert.Null(row.CostPerKm);
        Assert.Equal(20m, row.FuelCost);
        Assert.Contains(warning, row.Status);
        Assert.Equal(50m, costs.Vehicles.Single(item => item.VehicleId == "b").TotalCost);
        Assert.Null(costs.TotalCost);
        Assert.Null(costs.TotalCostDifference);
        Assert.Null(costs.CostPerKm);
        var projection = new DesktopProjectionService(strings);
        Assert.Contains(unavailable, projection.BuildCostSummary(costs));
        Assert.Contains(unavailable, projection.BuildCostComparison(costs));
        Assert.Equal(unavailable, projection.BuildDashboardCostVehicles(costs).Single(item => item.VehicleId == "a").TotalCost);
        var export = new DesktopCostExportService(strings);
        Assert.Contains(unavailable, export.BuildFleetSummaryTsv(costs));
        Assert.Contains(unavailable, System.Net.WebUtility.HtmlDecode(export.BuildVehicleReportHtml(data, costs, "a", DateTime.Today)));
        var book = new LegacyServiceBookService(strings).BuildVehicleServiceBook(data, "a", Today);
        Assert.Null(book.TotalHistoryCost);
        Assert.Equal(2, book.HistoryEntries.Count);
    }

    [Fact]
    public void Fleet_distance_is_not_limited_to_one_odometer_and_year_one_has_no_comparison()
    {
        var data = new VehimapDataSet
        {
            Vehicles = [Car, Car with { Id = "b" }],
            HistoryEntries =
            [
                new("a1", "a", "1.1.2026", "", "0", "1", ""),
                new("a2", "a", "2.1.2026", "", "2147483647", "1", ""),
                new("b1", "b", "1.1.2026", "", "0", "1", ""),
                new("b2", "b", "2.1.2026", "", "2147483647", "1", "")
            ]
        };
        var summary = new LegacyCostAnalysisService().BuildPeriodSummary(data, DateOnly.MaxValue, DateOnly.MinValue);
        Assert.Equal(2L * int.MaxValue, summary.DistanceKm);
        Assert.Equal(4m / (2L * int.MaxValue), summary.CostPerKm);
        Assert.Null(summary.PreviousTotalCost);
        Assert.Null(summary.TotalCostDifference);
    }

    [Fact]
    public void Overflow_in_yearly_comparison_does_not_hide_individual_periods()
    {
        var data = new VehimapDataSet
        {
            Vehicles = [Car],
            HistoryEntries = [new("h", "a", "1.1.2025", "", "", "-1", "")],
            FuelEntries = [Fuel(1, 0, "10", Max)]
        };
        var summary = new LegacyCostAnalysisService().BuildYearToDateSummary(data, Today);
        Assert.Equal(decimal.MaxValue, summary.TotalCost);
        Assert.Equal(-1m, summary.PreviousTotalCost);
        Assert.Null(summary.TotalCostDifference);
    }

    [Fact]
    public void Fuel_overflows_do_not_produce_misleading_averages_or_hide_other_segments()
    {
        var data = new VehimapDataSet
        {
            Vehicles = [Car],
            FuelEntries =
            [
                Fuel(1, 0, "10", Max), Fuel(2, 1, Max, Max, false), Fuel(3, 2, Max, Max),
                Fuel(4, 3, Max, "1"), Fuel(5, 103, "3.12", "100")
            ]
        };
        var summary = new LegacyFuelAnalysisService().BuildVehicleFuelAnalysis(data, "a");
        Assert.Null(summary.TotalLiters);
        Assert.Null(summary.TotalCost);
        Assert.Null(summary.AverageConsumptionLitersPer100Km);
        Assert.Null(summary.AveragePricePerLiter);
        Assert.Null(summary.BestConsumptionSegment);
        Assert.Null(summary.WorstConsumptionSegment);
        Assert.Equal(3.12m, Assert.Single(summary.ConsumptionSegments).ConsumptionLitersPer100Km);
        Assert.Null(Assert.Single(summary.GroupSummaries).TotalCost);
        Assert.Contains(summary.Warnings, warning => warning.Id == "fuel-analysis-range");
        var view = new DesktopProjectionService().BuildFuelAnalysis(summary);
        Assert.Single(view.ConsumptionSegments);
        Assert.Single(view.GroupSummaries);
    }

    [Fact]
    public void Miles_and_gallons_handle_unrepresentable_price_rate_and_mpg()
    {
        var strings = new ResourceAppLocalizer(CultureInfo.GetCultureInfo("en-US"));
        var projection = new DesktopProjectionService(strings);
        projection.ApplySupportedSettings(Miles);
        var data = new VehimapDataSet
        {
            Vehicles = [Car],
            FuelEntries = [Fuel(1, 0, "1", "0"), Fuel(2, 1, "1", Max)]
        };
        var costs = new LegacyCostAnalysisService(strings).BuildYearToDateSummary(data, Today);
        Assert.Equal(decimal.MaxValue, costs.CostPerKm);
        Assert.Equal("unavailable", Assert.Single(projection.BuildDashboardCostVehicles(costs)).CostPerDistance);
        Assert.Contains("unavailable", projection.BuildCostComparison(costs));
        var export = new DesktopCostExportService(strings);
        export.ApplySupportedSettings(Miles);
        Assert.Contains("unavailable", export.BuildFleetSummaryTsv(costs));
        var service = new LegacyFuelAnalysisService(strings);
        var fuel = service.BuildVehicleFuelAnalysis(data, "a");
        var segment = Assert.Single(projection.BuildFuelAnalysis(fuel).ConsumptionSegments);
        Assert.Equal(strings.GetString("FuelAnalysis.Value.PricePerVolumeUnavailable"), segment.PricePerVolume);
        var tiny = new VehimapDataSet
        {
            Vehicles = [Car],
            FuelEntries = [Fuel(1, 0, "1", "1"), Fuel(2, 100, "0.0000000000000000000000000001", "100")]
        };
        var analysis = service.BuildVehicleFuelAnalysis(tiny, "a");
        Assert.Null(Assert.Single(analysis.ConsumptionSegments).PricePerLiter);
        Assert.Equal(strings.GetString("FuelAnalysis.Value.ConsumptionUnavailable"),
            Assert.Single(projection.BuildFuelAnalysis(analysis).ConsumptionSegments).Consumption);
    }

    [Fact]
    public void Reset_odometer_does_not_overflow_the_combined_distance_of_valid_segments()
    {
        var data = new VehimapDataSet
        {
            Vehicles = [Car],
            FuelEntries = Enumerable.Range(1, 6)
                .Select(day => Fuel(day, day % 2 == 0 ? int.MaxValue : 0, "1", "1")).ToList()
        };
        var fuel = new LegacyFuelAnalysisService().BuildVehicleFuelAnalysis(data, "a");
        Assert.Equal(3, fuel.ConsumptionSegments.Count);
        Assert.Equal(100m / int.MaxValue, fuel.AverageConsumptionLitersPer100Km);
    }

    [Fact]
    public void Ambiguous_days_in_a_large_history_invalidate_only_the_two_adjacent_windows()
    {
        var entries = new List<FuelEntry>();
        var start = new DateOnly(2000, 1, 1);
        for (var index = 0; index <= 12_000; index++)
        {
            var entry = Fuel(index, index * 100, "3.12", "125") with
            {
                EntryDate = start.AddDays(index).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            };
            entries.Add(entry);
            if (index % 3 == 1)
                entries.Add(entry with { Id = $"extra{index}", Odometer = "", FullTank = false });
        }

        entries.Reverse();
        var result = new LegacyFuelAnalysisService().BuildVehicleFuelAnalysis(
            new VehimapDataSet { Vehicles = [Car], FuelEntries = entries }, "a");
        Assert.Equal(16_001, result.EntryCount);
        Assert.Equal(4_000, result.ConsumptionSegments.Count);
        Assert.All(result.ConsumptionSegments, segment => Assert.Equal(0, segment.EndOdometer % 300));
        Assert.Equal(3.12m, result.AverageConsumptionLitersPer100Km);
        Assert.Equal(16_001 * 125m, result.TotalCost);
    }

    [Theory]
    [InlineData("us_gal", "3.785411784")]
    [InlineData("imp_gal", "4.54609")]
    public void Volume_validation_handles_rounded_conversion_limit(string unit, string factorText)
    {
        var factor = decimal.Parse(factorText, CultureInfo.InvariantCulture);
        var boundary = decimal.MaxValue / factor;
        var preferences = new AppUnitPreferences("mi", unit);
        Assert.True(AppUnitFormatService.TryConvertLiters(boundary - 1, preferences, out _));
        Assert.False(AppUnitFormatService.TryConvertLiters(boundary + 1, preferences, out _));
        var valid = AppUnitFormatService.TryConvertLiters(boundary, preferences, out var liters);
        if (valid) Assert.Equal(boundary * factor, liters);
        else Assert.Throws<OverflowException>(() => boundary * factor);
    }

    [Fact]
    public void Maximum_lead_time_and_last_calendar_date_do_not_require_a_year_10000()
    {
        var data = new VehimapDataSet
        {
            Vehicles = [Car],
            Reminders = [new("r", "a", "Test", "31.12.9999", "2147483647", "", "")]
        };
        var item = Assert.Single(new LegacyTimelineService().BuildVehicleTimeline(data, "a", Today));
        Assert.NotEmpty(item.Status);
        var calendar = new LegacyCalendarExportService().BuildUpcomingCalendar(data, Today, DateTimeOffset.UtcNow);
        Assert.Contains("DTSTART;VALUE=DATE:99991231", calendar.IcsContent);
        Assert.DoesNotContain("DTEND", calendar.IcsContent);
    }
}
