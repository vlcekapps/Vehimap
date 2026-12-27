// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application;
using Vehimap.Application.Models;
using Vehimap.Desktop.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class DesktopCostExportServiceTests
{
    [Fact]
    public void Build_fleet_summary_tsv_exports_cost_breakdown()
    {
        var service = new DesktopCostExportService();
        var summary = BuildSummary();

        var content = service.BuildFleetSummaryTsv(summary);

        Assert.Contains("Vozidlo\tKategorie\tPalivo\tHistorie\tDoklady\tCelkem\tUjeto\tCena / vzdálenost\tStav", content);
        Assert.Contains("Milena\tOsobní vozidla\t350,00 Kč\t150,00 Kč\t200,00 Kč\t700,00 Kč\t150,0 km\t4,67 Kč/km\tV pořádku", content);
    }

    [Fact]
    public void Build_vehicle_detail_tsv_exports_period_items()
    {
        var service = new DesktopCostExportService();
        var dataSet = BuildDataSet();

        var content = service.BuildVehicleDetailTsv(dataSet, "veh_1", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        Assert.Contains("Tankování", content);
        Assert.Contains("Historie a servis", content);
        Assert.Contains("Doklady a pojištění", content);
        Assert.Contains("Natural 95", content);
        Assert.Contains("Povinné ručení", content);
        Assert.Contains("Množství: 42,00 l", content);
        Assert.Contains("Tachometr: 10150 km", content);
    }

    [Fact]
    public void Build_vehicle_report_html_escapes_values_and_contains_detail_rows()
    {
        var service = new DesktopCostExportService();
        var dataSet = BuildDataSet();
        dataSet.Vehicles[0] = dataSet.Vehicles[0] with { Name = "Milena <test>" };

        var html = service.BuildVehicleReportHtml(dataSet, BuildSummary(), "veh_1", new DateTime(2026, 6, 19, 20, 0, 0));

        Assert.Contains("Milena &lt;test&gt;", html);
        Assert.Contains("Souhrn obdob&#237;", html);
        Assert.Equal(2, html.Split("<table aria-label=\"").Length - 1);
        Assert.Equal(8, html.Split("<th scope=\"col\">").Length - 1);
        Assert.Contains("Natural 95", html);
        Assert.Contains("Povinn", html);
    }

    [Fact]
    public void Build_vehicle_report_html_formats_money_with_selected_currency()
    {
        var service = new DesktopCostExportService();
        service.ApplySupportedSettings(new DesktopSupportedSettingsSnapshot(
            30,
            30,
            31,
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

        var html = service.BuildVehicleReportHtml(BuildDataSet(), BuildSummary(), "veh_1", new DateTime(2026, 6, 19, 20, 0, 0));

        Assert.Contains("$700.00", html);
        Assert.Contains("93.2 mi", html);
        Assert.Contains("$7.51/mi", html);
        Assert.Contains("From 1/1/2026 to 12/31/2026", html);
        Assert.Contains("6/19/2026 8:00 PM", html);
        Assert.DoesNotContain("Kč", html);
    }

    [Fact]
    public void Build_tsv_exports_use_selected_language_currency_and_units()
    {
        var service = new DesktopCostExportService();
        service.ApplySupportedSettings(new DesktopSupportedSettingsSnapshot(
            30,
            30,
            31,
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

        var fleet = service.BuildFleetSummaryTsv(BuildSummary());
        var detail = service.BuildVehicleDetailTsv(BuildDataSet(), "veh_1", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        Assert.Contains("Vehicle\tCategory\tFuel\tHistory\tDocuments\tTotal\tDistance\tCost / distance\tStatus", fleet);
        Assert.Contains("$700.00", fleet);
        Assert.Contains("93.2 mi", fleet);
        Assert.Contains("$7.51/mi", fleet);
        Assert.Contains("Fuel\t", detail);
        Assert.Contains("Volume: 11.10 US gal", detail);
        Assert.Contains("Odometer: 6,307 mi", detail);
        Assert.DoesNotContain("Kč", fleet);
        Assert.DoesNotContain("Kč", detail);
        Assert.Contains("1/15/2026", detail);
        Assert.Contains("1/10/2026", detail);
        Assert.Contains("03/2026", detail);
        Assert.DoesNotContain("15.01.2026", detail);
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("\t +1")]
    [InlineData("\r\n-1")]
    [InlineData("\uFEFF@sample")]
    [InlineData("\"quoted\"")]
    public void Spreadsheet_cells_stay_literal_and_private_paths_are_not_published(string input)
    {
        var service = new DesktopCostExportService();
        var data = BuildDataSet();
        data.Vehicles[0] = data.Vehicles[0] with { Name = input };
        data.Records[0] = data.Records[0] with { Title = input, Note = input, ValidTo = "invalid", ValidFrom = "03/2026" };
        var summary = BuildSummary();
        var fleet = service.BuildFleetSummaryTsv(summary with { Vehicles = [summary.Vehicles[0] with { VehicleName = input }] });
        var detail = service.BuildVehicleDetailTsv(data, "veh_1", summary.PeriodStart, summary.PeriodEnd);
        var html = service.BuildVehicleReportHtml(data, summary, "veh_1", DateTime.Today);
        Assert.StartsWith("'", fleet.Split('\n')[1]);
        var row = detail.Split('\n')[1].Split('\t');
        Assert.Equal(8, row.Length);
        Assert.StartsWith("'", row[0]);
        Assert.StartsWith("'", row[4]);
        Assert.StartsWith("'", row[7]);
        Assert.Equal("03/2026", row[2]);
        foreach (var export in new[] { detail, html })
        {
            Assert.Contains("pojistka.pdf", export);
            Assert.DoesNotContain("doklady\\", export);
        }
        Assert.Equal(input, data.Records[0].Note);
    }

    [Fact]
    public void Suggested_export_file_names_follow_the_active_language()
    {
        var service = new DesktopCostExportService();
        var summary = BuildSummary();
        var dataSet = BuildDataSet();
        var start = new DateOnly(2026, 1, 1);
        var end = new DateOnly(2026, 12, 31);

        Assert.Equal("vehimap-naklady-souhrn-2026-01-01-2026-12-31.tsv", service.BuildFleetSummaryFileName(summary));
        Assert.Equal("Milena-naklady-detail-2026-01-01-2026-12-31.tsv", service.BuildVehicleDetailFileName(dataSet, "veh_1", start, end));
        Assert.Equal("Milena-naklady-sestava-2026-01-01-2026-12-31.html", service.BuildVehicleReportFileName(dataSet, "veh_1", start, end));

        service.ApplySupportedSettings(new DesktopSupportedSettingsSnapshot(
            30,
            30,
            31,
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

        Assert.Equal("vehimap-cost-summary-2026-01-01-2026-12-31.tsv", service.BuildFleetSummaryFileName(summary));
        Assert.Equal("Milena-cost-detail-2026-01-01-2026-12-31.tsv", service.BuildVehicleDetailFileName(dataSet, "veh_1", start, end));
        Assert.Equal("Milena-cost-report-2026-01-01-2026-12-31.html", service.BuildVehicleReportFileName(dataSet, "veh_1", start, end));
    }

    private static CostAnalysisSummary BuildSummary()
    {
        return new CostAnalysisSummary(
            "Od 01.01.2026 do 31.12.2026",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31),
            700m,
            150,
            4.6667m,
            0m,
            null,
            700m,
            null,
            1,
            0,
            0,
            [
                new VehicleCostBreakdown("veh_1", "Milena", "Osobní vozidla", 350m, 150m, 200m, 700m, 150, 4.6667m, "V pořádku")
            ]);
    }

    private static VehimapDataSet BuildDataSet()
    {
        return new VehimapDataSet
        {
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Osobní vozidla", "", "Škoda 120L", "1AB2345", "1988", "43", "", "08/2026", "", "06/2026")
            ],
            FuelEntries =
            [
                new FuelEntry("fuel_1", "veh_1", "15.01.2026", "10150", "42", "350", true, "Natural 95", "Plná")
            ],
            HistoryEntries =
            [
                new VehicleHistoryEntry("hist_1", "veh_1", "10.01.2026", "Servis", "10000", "150", "Olej")
            ],
            Records =
            [
                new VehicleRecord("rec_1", "veh_1", "Povinné ručení", "Povinné ručení", "Kooperativa", "", "03/2026", "200", VehicleRecordAttachmentMode.External, @"C:\doklady\pojistka.pdf", "Smlouva")
            ]
        };
    }
}
