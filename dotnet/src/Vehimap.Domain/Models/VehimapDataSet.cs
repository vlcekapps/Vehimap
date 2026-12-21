// SPDX-License-Identifier: GPL-3.0-or-later
namespace Vehimap.Domain.Models;

public sealed class VehimapDataSet
{
    public VehimapSettings Settings { get; init; } = new();
    public List<Vehicle> Vehicles { get; init; } = new();
    public List<VehicleHistoryEntry> HistoryEntries { get; init; } = new();
    public List<FuelEntry> FuelEntries { get; init; } = new();
    public List<VehicleRecord> Records { get; init; } = new();
    public List<VehicleMeta> VehicleMetaEntries { get; init; } = new();
    public List<VehicleReminder> Reminders { get; init; } = new();
    public List<MaintenancePlan> MaintenancePlans { get; init; } = new();
    public List<VehicleRepair> Repairs { get; init; } = new();

    // Not serialized. Rollback copies share the same immutable read baseline,
    // but committing one copy must not advance any other editor's baseline.
    internal VehimapDataSet? PersistedSnapshot { get; set; }

    public VehimapDataSet Copy() => CopyData(PersistedSnapshot);

    internal VehimapDataSet DetachedCopy() => CopyData(null);

    private VehimapDataSet CopyData(VehimapDataSet? baseline)
    {
        var copy = new VehimapDataSet
        {
            PersistedSnapshot = baseline,
            Vehicles = [.. Vehicles],
            HistoryEntries = [.. HistoryEntries],
            FuelEntries = [.. FuelEntries],
            Records = [.. Records],
            VehicleMetaEntries = [.. VehicleMetaEntries],
            Reminders = [.. Reminders],
            MaintenancePlans = [.. MaintenancePlans],
            Repairs = Repairs.Select(r => r with { ScheduleChanges = [.. r.ScheduleChanges] }).ToList()
        };
        foreach (var (section, values) in Settings.Sections)
            foreach (var (key, value) in values)
                copy.Settings.SetValue(section, key, value);
        return copy;
    }
}
