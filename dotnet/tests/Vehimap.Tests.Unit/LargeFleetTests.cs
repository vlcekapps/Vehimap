// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Fact]
    public void Fleet_fuel_warnings_match_individual_analysis_including_vehicles_without_fuel()
    {
        var data = CreateFleet(5);
        data.FuelEntries.RemoveAll(item => item.VehicleId == "v0001");
        data.FuelEntries[0] = data.FuelEntries[0] with { Liters = "invalid" };
        var service = new LegacyFuelAnalysisService();
        var warnings = service.BuildFleetWarnings(data).ToList();
        Assert.Contains(warnings, item => item.Vehicle.Id == "v0000" && item.Warning.FuelEntryId == "v0000-f0");
        Assert.Equal(data.Vehicles.SelectMany(v => service.BuildVehicleFuelAnalysis(data, v.Id).Warnings
            .Select(w => (v, w))), warnings);
    }

    [Fact]
    public void Fleet_repair_links_must_be_unique_and_belong_to_the_correct_vehicle()
    {
        var data = CreateFleet(5);
        var completed = data.Repairs[0] with { State = VehicleRepair.Repaired, HistoryEntryId = "v0000-h1" };
        data.Repairs[0] = completed;
        VehicleRepairService.ValidateReferences(data);
        data.Repairs[0] = completed with { HistoryEntryId = "v0001-h1" };
        Assert.Throws<InvalidDataException>(() => VehicleRepairService.ValidateReferences(data));
        data.Repairs[0] = completed;
        data.Repairs.Add(completed with { Id = "duplicate-link" });
        Assert.Throws<InvalidDataException>(() => VehicleRepairService.ValidateReferences(data));
    }

    [Fact]
    public void Fleet_deadlines_match_individual_timelines_and_refresh_after_a_change()
    {
        var data = CreateFleet(5);
        var service = new LegacyTimelineService();
        var today = new DateOnly(2025, 6, 1);
        data.Records[0] = data.Records[0] with { ValidTo = "2025-06-02" };
        data.FuelEntries.Add(new("extra", "v0000", "2025-05-01", "50000", "3.12", "125", false, "Benzin", ""));
        var deadlines = service.BuildFleetDeadlines(data, today);
        Assert.Equal(50000, LegacyTimelineService.GetCurrentOdometer(data, "v0000"));
        Assert.Equal(25001, LegacyTimelineService.GetCurrentOdometer(data, "v0001"));
        foreach (var vehicle in data.Vehicles)
        {
            var full = service.BuildVehicleTimeline(data, vehicle.Id, today);
            Assert.Contains(full, i => i.Kind == "fuel");
            Assert.Contains(full, i => i.Kind == "history");
            Assert.Equal(full.Where(i => i.Kind is not ("history" or "fuel")), deadlines[vehicle.Id]);
        }
        Assert.Contains(deadlines["v0000"], i => i.Kind == "record");
        Assert.DoesNotContain(deadlines["v0001"], i => i.Kind is "record" or "maintenance");
        data.Records.Clear();
        Assert.DoesNotContain(service.BuildFleetDeadlines(data, today)["v0000"], i => i.Kind == "record");
    }

    [Fact]
    public async Task Large_fleet_survives_guarded_edits_restore_and_vehicle_switches()
    {
        var count = int.Parse(Environment.GetEnvironmentVariable("VEHIMAP_TEST_FLEET_SIZE") ?? "5", CultureInfo.InvariantCulture);
        Assert.InRange(count, 5, 2000);
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        var restored = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "restored"), true);
        var path = Path.Combine(_tempRoot, "fleet.vehimapbak");
        var store = new SqliteVehimapDataStore();
        var backups = new SqliteBackupService();
        var source = CreateFleet(count);
        var measurements = new List<object>();
        long start = 0, bytes = 0;
        Start();
        await store.SaveAsync(root, source);
        Stop("FirstSave");
        Start();
        var edit = await store.LoadAsync(root);
        Stop("Load");
        AssertFleet(source, edit);
        edit.HistoryEntries[^1] = edit.HistoryEntries[^1] with { Note = "Změna\nna konci" };
        edit.FuelEntries[0] = edit.FuelEntries[0] with { FullTank = false, Liters = "3.12" };
        Start();
        await store.SaveAsync(root, edit);
        Stop("GuardedSave");
        AssertFleet(edit, await store.LoadAsync(root));

        Start();
        await backups.ExportAsync(path, root, edit);
        Stop("Export");
        Start();
        var bundle = await backups.ImportAsync(path);
        Stop("Import");
        Start();
        await backups.RestoreAsync(restored, bundle);
        Stop("Restore");
        AssertFleet(edit, await store.LoadAsync(restored));
        Start();
        var vm = CreateViewModel(restored, store);
        Stop("ShellLoad");
        Assert.Equal(count, vm.Vehicles.Count);
        Start();
        foreach (var index in new[] { count - 1, 0, count / 2, 1, count - 1 })
        {
            var vehicle = vm.Vehicles[index];
            vm.SelectedVehicle = vehicle;
            Assert.Equal(20, vm.HistoryWorkspace.SelectedVehicleHistory.Count);
            Assert.Equal(50, vm.FuelWorkspace.SelectedVehicleFuel.Count);
            Assert.All(vm.HistoryWorkspace.SelectedVehicleHistory, h => Assert.StartsWith(vehicle.Id + "-h", h.Id));
            Assert.All(vm.FuelWorkspace.SelectedVehicleFuel, f => Assert.StartsWith(vehicle.Id + "-f", f.Id));
        }
        Stop("FiveVehicleSwitches");

        if (Environment.GetEnvironmentVariable("VEHIMAP_TEST_FLEET_REPORT") is { Length: > 0 } report)
        {
            using var process = Process.GetCurrentProcess();
            var result = new
            {
                Vehicles = count, History = source.HistoryEntries.Count, Fuel = source.FuelEntries.Count,
                DatabaseBytes = new FileInfo(SqliteVehimapDataStore.GetDatabasePath(restored)).Length,
                BackupBytes = new FileInfo(path).Length, ProcessPeakWorkingSetBytes = process.PeakWorkingSet64,
                Measurements = measurements
            };
            using var stream = new FileStream(report, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(stream, result, new JsonSerializerOptions { WriteIndented = true });
        }

        void Start()
        {
            bytes = GC.GetTotalAllocatedBytes(precise: true);
            start = Stopwatch.GetTimestamp();
        }

        void Stop(string phase)
        {
            var elapsed = Stopwatch.GetElapsedTime(start);
            var allocated = GC.GetTotalAllocatedBytes(precise: true) - bytes;
            measurements.Add(new { Phase = phase, Milliseconds = Math.Round(elapsed.TotalMilliseconds, 1), AllocatedBytes = allocated });
        }
    }

    private static VehimapDataSet CreateFleet(int count)
    {
        var data = new VehimapDataSet();
        ConfigureUnits(data, "mi", "us_gal");
        var dates = Enumerable.Range(0, 50).Select(i => new DateOnly(2025, 1, 1).AddDays(i * 5)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray();
        for (var i = 0; i < count; i++)
        {
            var id = $"v{i:D4}";
            data.Vehicles.Add(new(id, $"Vůz {i:D4}", "Osobní vozidla", "", "Škoda", $"1AB{i:D4}", "2020", "80",
                "2024-06-01", "2026-06-01", "2025-01-01", "2026-01-01"));
            data.VehicleMetaEntries.Add(new(id, "Běžný provoz", id, "", "", "", ""));
            data.Records.Add(new(id + "-d", id, "Doklad", "Faktura", "", dates[1], "", "1200",
                VehicleRecordAttachmentMode.External, "", id));
            data.Reminders.Add(new(id + "-r", id, "Kontrola", dates[48], "7", "Neopakovat", ""));
            data.MaintenancePlans.Add(new(id + "-m", id, "Olej", "15000", "12", dates[0], "500", i % 2 == 0, ""));
            data.Repairs.Add(new(id + "-p", id, "Oprava", "", dates[0], dates[1], i % 10, VehicleRepair.Waiting, "", "", []));
            for (var j = 0; j < dates.Length; j++)
            {
                var km = (i + 500 * (j + 1)).ToString(CultureInfo.InvariantCulture);
                data.FuelEntries.Add(new($"{id}-f{j}", id, dates[j], km, "39.85", "1550.49", j % 3 == 0,
                    "Benzin", id, "95", j % 2 == 0 ? "" : "Čerpací stanice"));
                if (j < 20)
                    data.HistoryEntries.Add(new($"{id}-h{j}", id, dates[j], "Servis", km, "1000", $"Poznámka {i}/{j}"));
            }
        }
        return data;
    }

    private static void AssertFleet(VehimapDataSet expected, VehimapDataSet actual)
    {
        Assert.Equal(expected.Settings.Sections, actual.Settings.Sections);
        Assert.True(expected.Vehicles.SequenceEqual(actual.Vehicles));
        Assert.True(expected.VehicleMetaEntries.SequenceEqual(actual.VehicleMetaEntries));
        Assert.True(expected.FuelEntries.SequenceEqual(actual.FuelEntries));
        Assert.True(expected.HistoryEntries.SequenceEqual(actual.HistoryEntries));
        Assert.True(expected.Reminders.SequenceEqual(actual.Reminders));
        Assert.True(expected.Records.SequenceEqual(actual.Records));
        Assert.True(expected.MaintenancePlans.SequenceEqual(actual.MaintenancePlans));
        Assert.Equal(expected.Repairs.Count, actual.Repairs.Count);
        foreach (var (before, after) in expected.Repairs.Zip(actual.Repairs))
        {
            Assert.Empty(after.ScheduleChanges);
            Assert.Equal(before, after with { ScheduleChanges = before.ScheduleChanges });
        }
    }
}
