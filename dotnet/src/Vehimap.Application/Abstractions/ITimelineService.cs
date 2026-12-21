// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Models;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Abstractions;

public interface ITimelineService
{
    IReadOnlyList<VehicleTimelineItem> BuildVehicleTimeline(VehimapDataSet dataSet, string vehicleId, DateOnly today);

    // History and fuel rows carry prices, not deadline statuses.
    IReadOnlyDictionary<string, IReadOnlyList<VehicleTimelineItem>> BuildFleetDeadlines(VehimapDataSet dataSet, DateOnly today);
}
