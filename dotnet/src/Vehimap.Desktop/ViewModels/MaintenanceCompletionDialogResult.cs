// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Domain.Models;

namespace Vehimap.Desktop.ViewModels;

public sealed record MaintenanceCompletionDialogResult(
    string CompletedDate,
    string CompletedOdometer,
    bool AddHistory,
    string HistoryCost,
    string HistoryNote)
{
    internal MaintenancePlan? SourcePlan { get; init; }
}

internal sealed record MaintenanceCompletionOutcome(bool Saved, string Message);
