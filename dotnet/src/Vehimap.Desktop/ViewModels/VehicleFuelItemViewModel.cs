// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Desktop.Localization;

namespace Vehimap.Desktop.ViewModels;

public sealed record VehicleFuelItemViewModel(
    string Id,
    string Date,
    string FuelType,
    string FuelAmount,
    string TotalCost,
    string Odometer,
    string TankState,
    string FuelDetail,
    string Station,
    string Note)
{
    internal DateOnly? SortDate { get; init; }
    internal int? OdometerKm { get; init; }
    internal decimal? VolumeLiters { get; init; }
    internal decimal? CostAmount { get; init; }

    public string AccessibleLabel =>
        DesktopLocalization.Localizer.Format(
            "FuelItem.AccessibleLabel",
            Date,
            FuelType,
            FuelDetail,
            Station,
            FuelAmount,
            TotalCost,
            Odometer,
            TankState,
            Note);

    public override string ToString() => AccessibleLabel;
}
