// SPDX-License-Identifier: GPL-3.0-or-later
namespace Vehimap.Application.Models;

public sealed record VehicleTimelineItem(
    string Kind,
    string KindLabel,
    string VehicleId,
    string VehicleName,
    string VehiclePlate,
    string VehicleMakeModel,
    DateOnly Date,
    string DateText,
    string Title,
    string Detail,
    string Status,
    string EntryId,
    string Note,
    bool IsFuture)
{
    public DeadlineAttention Attention { get; init; }
    public string? DetailWithoutNote { get; init; }

    public static VehicleTimelineItem? MostUrgent(IEnumerable<VehicleTimelineItem> items, string kind) =>
        items.Where(item => item.Kind == kind && item.Attention != DeadlineAttention.None)
            .MaxBy(item => item.Attention);
}

// Ordered for summaries. A distance limit does not change the actual calendar date.
public enum DeadlineAttention
{
    None,
    MissingReading,
    Upcoming,
    DueNow,
    OverDistance,
    Overdue
}
