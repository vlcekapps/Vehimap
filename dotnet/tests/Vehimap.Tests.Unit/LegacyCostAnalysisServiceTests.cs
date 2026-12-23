// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class LegacyCostAnalysisServiceTests
{
    [Fact]
    public void Fleet_rate_is_not_computed_from_costs_and_mileage_of_different_vehicles()
    {
        var car = new Vehicle("a", "One", "", "", "", "", "", "", "", "", "", "");
        var data = new VehimapDataSet
        {
            Vehicles = [car, car with { Id = "b", Name = "Two" }],
            HistoryEntries =
            [
                new("h1", "a", "1.1.2026", "Service", "100", "100", ""),
                new("h2", "a", "2.1.2026", "Service", "200", "", ""),
                new("h3", "b", "1.1.2026", "Service", "100", "200", "")
            ]
        };
        var service = new LegacyCostAnalysisService();
        var end = new DateOnly(2026, 2, 1);
        var partial = service.BuildYearToDateSummary(data, end);
        Assert.Equal(300m, partial.TotalCost);
        Assert.Equal(100, partial.DistanceKm);
        Assert.Equal(1m, partial.Vehicles.Single(row => row.VehicleId == "a").CostPerKm);
        Assert.Equal(1, partial.CostPerKmUnavailableCount);
        Assert.Null(partial.CostPerKm);
        Assert.Null(partial.CostPerKmDifference);

        data.HistoryEntries.Add(new("h4", "b", "2.1.2026", "Service", "150", "", ""));
        var complete = service.BuildYearToDateSummary(data, end);
        Assert.Equal(2m, complete.CostPerKm);
        Assert.Equal(0, complete.CostPerKmUnavailableCount);

        data.HistoryEntries[3] = data.HistoryEntries[3] with { Odometer = "90" };
        Assert.Null(service.BuildYearToDateSummary(data, end).CostPerKm);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("0", true)]
    public void Distance_is_independent_of_cost_and_explicit_zero_is_not_missing(string price, bool hasPrice)
    {
        var data = new VehimapDataSet
        {
            Vehicles = [new("v", "One", "", "", "", "", "", "", "", "", "", "")],
            FuelEntries =
            [
                new("1", "v", "1.1.2026", "100", "10", price, true, "", ""),
                new("2", "v", "2.1.2026", "200", "10", "", true, "", "")
            ]
        };

        var summary = new LegacyCostAnalysisService().BuildYearToDateSummary(data, new DateOnly(2026, 2, 1));
        Assert.Equal(100, summary.DistanceKm);
        Assert.Equal(hasPrice ? 0 : 1, summary.ActiveWithoutCostCount);
        Assert.Equal(hasPrice ? 0m : (decimal?)null, summary.CostPerKm);
        Assert.Equal(summary.CostPerKm, Assert.Single(summary.Vehicles).CostPerKm);
    }

    [Fact]
    public void BuildYearToDateSummary_calculates_costs_distance_and_cost_per_km()
    {
        var today = new DateOnly(2026, 4, 1);
        var service = new LegacyCostAnalysisService();
        var dataSet = new VehimapDataSet
        {
            Vehicles =
            [
                new Vehicle("veh_1", "Octavia", "Osobní vozidla", "", "Škoda Octavia", "1AB2345", "2020", "110", "", "05/2027", "", "")
            ],
            FuelEntries =
            [
                new FuelEntry("fuel_1", "veh_1", "10.01.2026", "10000", "40", "300", true, "Diesel", "")
            ],
            HistoryEntries =
            [
                new VehicleHistoryEntry("hist_1", "veh_1", "20.02.2026", "Servis", "10400", "100", "")
            ],
            Records =
            [
                new VehicleRecord("rec_1", "veh_1", "Doklad", "Pojištění", "", "", "03/2026", "200", VehicleRecordAttachmentMode.External, "", "")
            ]
        };

        var summary = service.BuildYearToDateSummary(dataSet, today);

        Assert.Equal(600m, summary.TotalCost);
        Assert.Equal(400, summary.DistanceKm);
        Assert.Equal(1.5m, summary.CostPerKm);
        Assert.Equal(1, summary.ActiveVehicleCount);
        Assert.Single(summary.Vehicles);
        Assert.Equal("V pořádku", summary.Vehicles[0].Status);
    }

    [Fact]
    public void BuildYearToDateSummary_marks_cost_per_km_unavailable_for_regression()
    {
        var today = new DateOnly(2026, 4, 1);
        var service = new LegacyCostAnalysisService();
        var dataSet = new VehimapDataSet
        {
            Vehicles =
            [
                new Vehicle("veh_1", "Passat", "Osobní vozidla", "", "Volkswagen Passat", "1AB2345", "2021", "110", "", "05/2027", "", "")
            ],
            FuelEntries =
            [
                new FuelEntry("fuel_1", "veh_1", "10.01.2026", "15000", "40", "300", true, "Nafta", ""),
                new FuelEntry("fuel_2", "veh_1", "15.02.2026", "14900", "42", "350", true, "Nafta", "")
            ]
        };

        var summary = service.BuildYearToDateSummary(dataSet, today);

        Assert.Null(summary.CostPerKm);
        Assert.Equal(1, summary.CostPerKmUnavailableCount);
        Assert.Single(summary.Vehicles);
        Assert.Equal("Nekonzistentní tachometr", summary.Vehicles[0].Status);
        Assert.Null(summary.Vehicles[0].CostPerKm);
    }

    [Fact]
    public void BuildPeriodSummary_filters_requested_range_and_compares_same_period_last_year()
    {
        var service = new LegacyCostAnalysisService();
        var dataSet = new VehimapDataSet
        {
            Vehicles =
            [
                new Vehicle("veh_1", "Octavia", "Osobní vozidla", "", "Škoda Octavia", "1AB2345", "2020", "110", "", "05/2027", "", "")
            ],
            HistoryEntries =
            [
                new VehicleHistoryEntry("hist_1", "veh_1", "10.02.2026", "Servis", "10000", "100", ""),
                new VehicleHistoryEntry("hist_2", "veh_1", "20.02.2026", "Servis", "10100", "200", ""),
                new VehicleHistoryEntry("hist_3", "veh_1", "10.03.2026", "Servis", "10200", "900", ""),
                new VehicleHistoryEntry("hist_4", "veh_1", "10.02.2025", "Servis", "9000", "50", ""),
                new VehicleHistoryEntry("hist_5", "veh_1", "20.02.2025", "Servis", "9050", "50", "")
            ]
        };

        var summary = service.BuildPeriodSummary(dataSet, new DateOnly(2026, 2, 28), new DateOnly(2026, 2, 1));

        Assert.Equal(new DateOnly(2026, 2, 1), summary.PeriodStart);
        Assert.Equal(new DateOnly(2026, 2, 28), summary.PeriodEnd);
        Assert.Equal(300m, summary.TotalCost);
        Assert.Equal(100, summary.DistanceKm);
        Assert.Equal(3m, summary.CostPerKm);
        Assert.Equal(100m, summary.PreviousTotalCost);
        Assert.Equal(200m, summary.TotalCostDifference);
        Assert.Single(summary.Vehicles);
    }

    [Fact]
    public void BuildPeriodSummary_uses_supplied_localizer_for_period_and_statuses()
    {
        var service = new LegacyCostAnalysisService(new ResourceAppLocalizer(CultureInfo.GetCultureInfo("en-US")));
        service.ApplySupportedSettings(new DesktopSupportedSettingsSnapshot(
            30,
            30,
            30,
            1000,
            false,
            false,
            false,
            false,
            1,
            30,
            "en-US",
            "comma",
            "dot",
            "mi",
            "us_gal",
            "USD"));
        var dataSet = new VehimapDataSet
        {
            Vehicles =
            [
                new Vehicle("veh_1", "Octavia", "Passenger cars", "", "Skoda Octavia", "1AB2345", "2020", "110", "", "05/2027", "", "")
            ],
            HistoryEntries =
            [
                new VehicleHistoryEntry("hist_1", "veh_1", "10.02.2026", "Service", "10000", "100", ""),
                new VehicleHistoryEntry("hist_2", "veh_1", "20.02.2026", "Service", "10100", "200", "")
            ]
        };

        var summary = service.BuildPeriodSummary(dataSet, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));

        Assert.Equal("From 2/1/2026 to 2/28/2026", summary.PeriodLabel);
        Assert.Single(summary.Vehicles);
        Assert.Equal("OK", summary.Vehicles[0].Status);
    }
}
