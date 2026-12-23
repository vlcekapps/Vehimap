// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Desktop.Localization;

namespace Vehimap.Desktop.ViewModels;

public sealed record VehicleHistoryItemViewModel(
    string Id,
    string Date,
    string EventType,
    string Odometer,
    string Cost,
    string Note)
{
    internal DateOnly? SortDate { get; init; }
    internal int? OdometerKm { get; init; }
    internal decimal? CostAmount { get; init; }

    public string AccessibleLabel =>
        DesktopLocalization.Localizer.Format("HistoryItem.AccessibleLabel", Date, EventType, Odometer, Cost, Note);

    public override string ToString() => AccessibleLabel;
}
