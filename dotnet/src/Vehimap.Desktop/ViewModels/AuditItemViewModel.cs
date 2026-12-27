// SPDX-License-Identifier: GPL-3.0-or-later
namespace Vehimap.Desktop.ViewModels;

public sealed record AuditItemViewModel(
    string VehicleId,
    string EntityKind,
    string EntityId,
    string Severity,
    string Category,
    string VehicleName,
    string Title,
    string Message)
{
    public string AccessibleLabel =>
        $"{Severity}, {VehicleName}, {Title}, {Category}, {Message}";

    // One entity may have several issues, each with a separate category or title.
    internal static AuditItemViewModel? FindIssue(IEnumerable<AuditItemViewModel> rows, AuditItemViewModel? previous) =>
        previous is null ? null : rows.FirstOrDefault(row => row.VehicleId == previous.VehicleId
            && row.EntityKind == previous.EntityKind && row.EntityId == previous.EntityId
            && row.Category == previous.Category && row.Title == previous.Title);

    public override string ToString() => AccessibleLabel;
}
