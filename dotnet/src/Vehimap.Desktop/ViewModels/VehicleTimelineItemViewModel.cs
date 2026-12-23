// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Models;
using Vehimap.Desktop.Localization;

namespace Vehimap.Desktop.ViewModels;

public sealed record VehicleTimelineItemViewModel(
    string Kind,
    string KindLabel,
    string Date,
    string Title,
    string Detail,
    string Status,
    string VehicleName,
    string VehicleId,
    string EntryId,
    bool IsFuture,
    string Note)
{
    internal DateOnly? SortDate { get; init; }

    internal static VehicleTimelineItemViewModel FromTimeline(VehicleTimelineItem item) => new(
        item.Kind, item.KindLabel, item.DateText, item.Title, item.Detail, item.Status,
        item.VehicleName, item.VehicleId, item.EntryId, item.IsFuture, item.Note)
    {
        SortDate = item.Date
    };

    public string AccessibleLabel =>
        DesktopLocalization.Localizer.Format("TimelineItem.AccessibleLabel", VehicleName, Date, KindLabel, Title, Status, Detail);

    public override string ToString() => AccessibleLabel;
}
