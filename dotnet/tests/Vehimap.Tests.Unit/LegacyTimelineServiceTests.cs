// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class LegacyTimelineServiceTests
{
    [Fact]
    public void Missing_or_invalid_reminder_preferences_match_settings_at_day_30_and_31()
    {
        var data = new VehimapDataSet
        {
            Vehicles = [new Vehicle("v", "Test", "", "", "", "", "", "", "", "31.01.2028", "", "01/2028")]
        };
        data.Settings.SetValue("notifications", "technical_reminder_days", "-5");
        var service = new LegacyTimelineService();
        var today = new DateOnly(2028, 1, 1);

        Assert.All(service.BuildFleetDeadlines(data, today.AddDays(-1))["v"], item =>
        {
            Assert.Equal(DeadlineAttention.None, item.Attention);
            Assert.Empty(item.Status);
        });
        Assert.All(service.BuildFleetDeadlines(data, today)["v"], item => Assert.Equal(DeadlineAttention.Upcoming, item.Attention));
        Assert.All(service.BuildFleetDeadlines(data, today.AddDays(30))["v"], item => Assert.Equal(DeadlineAttention.DueNow, item.Attention));
        Assert.All(service.BuildFleetDeadlines(data, today.AddDays(31))["v"], item => Assert.Equal(DeadlineAttention.Overdue, item.Attention));
    }

    [Fact]
    public void Calendar_deadline_and_distance_alert_are_independent_and_export_uses_selected_units()
    {
        var data = new VehimapDataSet
        {
            Vehicles = [new Vehicle("v", "Test", "", "", "", "", "", "", "", "", "", "")],
            HistoryEntries = [new VehicleHistoryEntry("h", "v", "01.01.2027", "Service", "1609", "", "")],
            MaintenancePlans = [new MaintenancePlan("p", "v", "Oil", "609", "12", "01.01.2027", "1000", true, "")]
        };
        data.Settings.SetValue("app", "language", "en-US");
        data.Settings.SetValue("app", "distance_unit", "mi");
        data.Settings.SetValue("app", "thousands_separator", "none");
        var localizer = new ResourceAppLocalizer(CultureInfo.GetCultureInfo("en-US"));
        var service = new LegacyTimelineService(localizer);
        var today = new DateOnly(2027, 4, 1);
        var due = Assert.Single(service.BuildFleetDeadlines(data, today)["v"]);
        Assert.Equal(DeadlineAttention.DueNow, due.Attention);
        Assert.Equal("Service now", due.Status);
        Assert.True(due.IsFuture);
        var calendar = new LegacyCalendarExportService(service, localizer).BuildUpcomingCalendar(data, today, DateTimeOffset.UnixEpoch);
        Assert.Contains("1000 mi", Assert.Single(calendar.Items).Description);
        Assert.Contains("DTSTART;VALUE=DATE:20280101", calendar.IcsContent);
    }

    [Fact]
    public void BuildVehicleTimeline_combines_multiple_sources_and_sorts_future_before_past()
    {
        var today = new DateOnly(2026, 4, 1);
        var service = new LegacyTimelineService();
        var dataSet = new VehimapDataSet
        {
            Settings =
            {
                Sections =
                {
                    ["notifications"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["technical_reminder_days"] = "31",
                        ["green_card_reminder_days"] = "31",
                        ["maintenance_reminder_days"] = "31",
                        ["maintenance_reminder_km"] = "1000"
                    }
                }
            },
            Vehicles =
            [
                new Vehicle("veh_1", "Octavia", "Osobní vozidla", "", "Škoda Octavia", "1AB2345", "2020", "110", "", "05/2026", "", "06/2026")
            ],
            HistoryEntries =
            [
                new VehicleHistoryEntry("hist_1", "veh_1", "10.03.2026", "Servis", "12000", "100", "Kontrola")
            ],
            FuelEntries =
            [
                new FuelEntry("fuel_1", "veh_1", "28.03.2026", "12450", "40", "300", true, "Diesel", "", "Shell FuelSave Diesel", "Shell Station 42")
            ],
            Reminders =
            [
                new VehicleReminder("rem_1", "veh_1", "Přezutí", "05.04.2026", "14", "ročně", "Objednat pneuservis")
            ],
            Records =
            [
                new VehicleRecord("rec_1", "veh_1", "Doklad", "Pojištění", "", "", "04/2026", "200", VehicleRecordAttachmentMode.External, "", "")
            ],
            MaintenancePlans =
            [
                new MaintenancePlan("plan_1", "veh_1", "Olej", "15000", "12", "15.04.2025", "10000", true, "Roční výměna")
            ]
        };

        var timeline = service.BuildVehicleTimeline(dataSet, "veh_1", today);

        Assert.Contains(timeline, item => item.Kind == "technical");
        Assert.Contains(timeline, item => item.Kind == "green");
        Assert.Contains(timeline, item => item.Kind == "custom");
        Assert.Contains(timeline, item => item.Kind == "record");
        Assert.Contains(timeline, item => item.Kind == "maintenance");
        Assert.Contains(timeline, item => item.Kind == "fuel");
        Assert.Contains(timeline, item => item.Kind == "history");
        Assert.Contains("Shell FuelSave Diesel", timeline.First(item => item.Kind == "fuel").Detail, StringComparison.Ordinal);
        Assert.Contains("Shell Station 42", timeline.First(item => item.Kind == "fuel").Detail, StringComparison.Ordinal);

        Assert.True(timeline[0].IsFuture);
        Assert.True(timeline.TakeWhile(item => item.IsFuture).SequenceEqual(timeline.Where(item => item.IsFuture).OrderBy(item => item.Date)));
        Assert.Equal("05.04.2026", timeline.First(item => item.Kind == "custom").DateText);
        Assert.Equal("Za 14 dní", timeline.First(item => item.Kind == "maintenance").Status);
    }

    [Fact]
    public void BuildVehicleTimeline_uses_localized_domain_messages()
    {
        var today = new DateOnly(2026, 4, 1);
        var localizer = new ResourceAppLocalizer(CultureInfo.GetCultureInfo("en-US"));
        var service = new LegacyTimelineService(localizer);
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
        var dataSet = new VehimapDataSet
        {
            Settings =
            {
                Sections =
                {
                    ["notifications"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["technical_reminder_days"] = "31",
                        ["maintenance_reminder_days"] = "31",
                        ["maintenance_reminder_km"] = "1000"
                    }
                }
            },
            Vehicles =
            [
                new Vehicle("veh_1", "Octavia", "Cars", "", "Skoda Octavia", "1AB2345", "2020", "110", "", "03/2026", "", "")
            ],
            HistoryEntries =
            [
                new VehicleHistoryEntry("hist_1", "veh_1", "10.03.2026", "", "12000", "100", "")
            ],
            FuelEntries =
            [
                new FuelEntry("fuel_1", "veh_1", "28.03.2026", "12450", "40", "300", true, "Diesel", "")
            ],
            Records =
            [
                new VehicleRecord("rec_1", "veh_1", "", "", "", "", "04/2026", "", VehicleRecordAttachmentMode.External, "", "")
            ],
            MaintenancePlans =
            [
                new MaintenancePlan("plan_1", "veh_1", "", "13000", "12", "15.04.2025", "10000", true, "")
            ]
        };

        var timeline = service.BuildVehicleTimeline(dataSet, "veh_1", today);

        var technical = timeline.First(item => item.Kind == "technical");
        Assert.Equal("Technical inspection", technical.KindLabel);
        Assert.Equal("Next technical inspection", technical.Title);
        Assert.Equal("Overdue", technical.Status);

        var maintenance = timeline.First(item => item.Kind == "maintenance");
        Assert.Equal("Maintenance plan", maintenance.KindLabel);
        Assert.Equal("Service task", maintenance.Title);
        Assert.Equal("4/15/2026 | 14,292 mi", maintenance.Detail);
        Assert.Equal("In 14 days", maintenance.Status);

        var record = timeline.First(item => item.Kind == "record");
        Assert.Equal("Document", record.KindLabel);
        Assert.Equal("Document: Untitled", record.Title);

        var history = timeline.First(item => item.Kind == "history");
        Assert.Equal("History", history.KindLabel);
        Assert.Equal("History", history.Title);
        Assert.Contains("7,456 mi", history.Detail, StringComparison.Ordinal);

        var fuel = timeline.First(item => item.Kind == "fuel");
        Assert.Equal("Fuel", fuel.KindLabel);
        Assert.Equal("Fuel", fuel.Title);
        Assert.Contains("7,736 mi", fuel.Detail, StringComparison.Ordinal);
        Assert.Contains("10.57 US gal", fuel.Detail, StringComparison.Ordinal);
        Assert.Equal("$300.00", fuel.Status);
    }
}
