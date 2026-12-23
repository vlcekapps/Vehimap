// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class LegacyAuditServiceTests
{
    [Theory]
    [InlineData("9000", null)]
    [InlineData("14899", null)]
    [InlineData("14900", "Within 100 km")]
    [InlineData("15000", "Service now")]
    [InlineData("15001", "Over distance limit by 1 km")]
    public void Distance_only_maintenance_respects_threshold_without_fabricating_a_calendar_entry(string reading, string? expected)
    {
        var localizer = new ResourceAppLocalizer(CultureInfo.GetCultureInfo("en-US"));
        var data = new VehimapDataSet
        {
            Vehicles = [new Vehicle("v", "Test", "", "", "", "ABC", "", "", "", "01.01.2099", "", "")],
            FuelEntries = [new FuelEntry("f", "v", "05.04.2027", reading, "25", "40", true, "", "")],
            MaintenancePlans =
            [
                new MaintenancePlan("active", "v", "Filtr", "5000", "", "", "10000", true, ""),
                new MaintenancePlan("off", "v", "Off", "10", "", "", "100", false, "")
            ]
        };
        data.Settings.SetValue("notifications", "maintenance_reminder_km", "100");
        data.Settings.SetValue("app", "distance_unit", "km");
        var today = new DateOnly(2027, 4, 5);
        var service = new LegacyAuditService(new TestAttachmentService(), localizer);
        var audit = service.BuildAudit(new VehimapDataRoot("test", "data", true), data);
        var calendar = new LegacyCalendarExportService().BuildUpcomingCalendar(data, today, DateTimeOffset.UnixEpoch);
        Assert.Equal(1, calendar.SkippedMaintenanceCount);
        Assert.DoesNotContain(calendar.Items, item => item.Kind == "maintenance");
        if (expected is null)
        {
            Assert.Empty(audit);
            return;
        }

        var warning = Assert.Single(audit);
        Assert.Equal("active", warning.EntityId);
        Assert.Contains("Filtr", warning.Title);
        Assert.Equal(expected, warning.Message);
        var advisor = new LegacySmartAdvisorService(new LegacyTimelineService(localizer), new LegacyFuelAnalysisService(localizer), localizer);
        var recommendation = Assert.Single(advisor.BuildSmartAdvisor(data, audit, null, today).Items, item => item.EntityId == "active");
        Assert.Equal(ApplicationEntityKinds.Maintenance, recommendation.EntityKind);
        Assert.Null(recommendation.DueDate);

        data.MaintenancePlans[0] = data.MaintenancePlans[0] with { IntervalMonths = "12", LastServiceDate = "01.04.2027" };
        Assert.Empty(service.BuildAudit(new VehimapDataRoot("test", "data", true), data));
    }

    [Fact]
    public void BuildAudit_flags_missing_vehicle_fields_and_attachment_problems()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "vehimap-audit-" + Guid.NewGuid());
        var dataRoot = new VehimapDataRoot(tempRoot, Path.Combine(tempRoot, "data"), true);
        Directory.CreateDirectory(dataRoot.DataPath);

        try
        {
            var service = new LegacyAuditService(new TestAttachmentService());
            var dataSet = new VehimapDataSet
            {
                Vehicles =
                [
                    new Vehicle("veh_1", "Octavia", "Osobní vozidla", "", "Škoda Octavia", "", "2020", "110", "", "", "06/2026", "05/2026")
                ],
                Records =
                [
                    new VehicleRecord("rec_1", "veh_1", "Doklad", "Bez cesty", "", "01/2026", "02/2026", "1000", VehicleRecordAttachmentMode.External, "", ""),
                    new VehicleRecord("rec_2", "veh_1", "Doklad", "Managed", "", "03/2026", "04/2026", "bad", VehicleRecordAttachmentMode.Managed, "attachments/veh_1/chybi.pdf", ""),
                    new VehicleRecord("rec_3", "veh_1", "Doklad", "Rozsah", "", "05/2026", "04/2026", "500", VehicleRecordAttachmentMode.External, @"C:\missing.pdf", "")
                ]
            };

            var audit = service.BuildAudit(dataRoot, dataSet);
            var titles = audit.Select(item => item.Title).ToList();

            Assert.Contains("Chybí SPZ", titles);
            Assert.Contains("Chybí příští TK", titles);
            Assert.Contains("Neplatný rozsah zelené karty", titles);
            Assert.Contains("Doklad bez cesty", titles);
            Assert.Contains("Chybí spravovaná příloha", titles);
            Assert.Contains("Neplatná částka", titles);
            Assert.Contains("Neplatný rozsah platnosti", titles);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, true);
            }
        }
    }

    [Fact]
    public void BuildAudit_flags_odometer_regression_and_missing_maintenance_odometer()
    {
        var service = new LegacyAuditService(new TestAttachmentService());
        var dataSet = new VehimapDataSet
        {
            Vehicles =
            [
                new Vehicle("veh_1", "Passat", "Osobní vozidla", "", "Volkswagen Passat", "1AB2345", "2021", "110", "05/2025", "05/2027", "", ""),
                new Vehicle("veh_2", "Transit", "Nákladní vozidla", "", "Ford Transit", "2AB2345", "2020", "125", "05/2025", "05/2027", "", "")
            ],
            HistoryEntries =
            [
                new VehicleHistoryEntry("hist_1", "veh_1", "10.01.2026", "Servis", "12000", "", ""),
                new VehicleHistoryEntry("hist_2", "veh_1", "20.01.2026", "Servis", "11800", "", "")
            ],
            MaintenancePlans =
            [
                new MaintenancePlan("plan_1", "veh_2", "Olej", "15000", "", "", "", true, "")
            ]
        };

        var audit = service.BuildAudit(new VehimapDataRoot("C:\\vehimap", "C:\\vehimap\\data", true), dataSet);

        Assert.Contains(audit, item => item.Title == "Tachometr je nižší než dřívější záznam" && item.VehicleId == "veh_1" && item.Severity == AuditSeverity.Error);
        Assert.Contains(audit, item => item.Title == "Chybí použitelný tachometr" && item.VehicleId == "veh_2");
    }

    [Fact]
    public void BuildAudit_uses_localized_domain_messages()
    {
        var service = new LegacyAuditService(
            new TestAttachmentService(),
            new ResourceAppLocalizer(CultureInfo.GetCultureInfo("en-US")));
        var dataSet = new VehimapDataSet
        {
            Vehicles =
            [
                new Vehicle("veh_1", "Milena", "Cars", "", "Skoda 120", "", "1980", "37", "", "", "", "")
            ],
            Records =
            [
                new VehicleRecord("rec_1", "veh_1", "Document", "Insurance", "", "05/2026", "04/2026", "abc", VehicleRecordAttachmentMode.External, "", "")
            ],
            HistoryEntries =
            [
                new VehicleHistoryEntry("hist_1", "veh_1", "10.01.2026", "Service", "12000", "", ""),
                new VehicleHistoryEntry("hist_2", "veh_1", "20.01.2026", "Service", "11800", "", "")
            ]
        };

        var audit = service.BuildAudit(new VehimapDataRoot("C:\\vehimap", "C:\\vehimap\\data", true), dataSet);

        Assert.Contains(audit, item =>
            item.Category == "Vehicle"
            && item.Title == "Missing license plate"
            && item.Message.Contains("license plate", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(audit, item =>
            item.Category == "Document"
            && item.Title == "Invalid validity range");
        Assert.Contains(audit, item =>
            item.Category == "Costs"
            && item.Title == "Invalid amount"
            && item.Message.Contains("document", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(audit, item =>
            item.Category == "History"
            && item.Title == "Odometer is lower than an earlier record"
            && item.Message.Contains("11800", StringComparison.Ordinal));
    }

    private sealed class TestAttachmentService : IFileAttachmentService
    {
        public string ResolveManagedAttachmentPath(VehimapDataRoot dataRoot, string relativePath)
        {
            return Path.Combine(dataRoot.DataPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
