// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Services;

public sealed class LegacySmartAdvisorService : ISmartAdvisorService
{
    private const string EntityVehicle = ApplicationEntityKinds.Vehicle;
    private const string EntityHistory = ApplicationEntityKinds.History;
    private const string EntityFuel = ApplicationEntityKinds.Fuel;
    private const string EntityRecord = ApplicationEntityKinds.Record;
    private const string EntityMaintenance = ApplicationEntityKinds.Maintenance;
    private const string EntityReminder = ApplicationEntityKinds.Reminder;
    private const string EntityCosts = ApplicationEntityKinds.Costs;
    private readonly ITimelineService _timelineService;
    private readonly IFuelAnalysisService _fuelAnalysisService;
    private readonly IAppLocalizer _localizer;
    private readonly IAppPluralizationService _pluralizationService;

    public LegacySmartAdvisorService(
        ITimelineService timelineService,
        IFuelAnalysisService fuelAnalysisService,
        IAppLocalizer? localizer = null,
        IAppPluralizationService? pluralizationService = null)
    {
        _timelineService = timelineService;
        _fuelAnalysisService = fuelAnalysisService;
        _localizer = localizer ?? new ResourceAppLocalizer();
        _pluralizationService = pluralizationService ?? new AppPluralizationService();
    }

    public SmartAdvisorSummary BuildSmartAdvisor(
        VehimapDataSet dataSet,
        IReadOnlyList<AuditItem> auditItems,
        CostAnalysisSummary? costSummary,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(dataSet);
        ArgumentNullException.ThrowIfNull(auditItems);

        var items = new List<SmartAdvisorItem>();
        AddAuditItems(items, auditItems);
        AddTimelineItems(items, dataSet, today);
        AddFuelItems(items, dataSet);
        AddCostItems(items, costSummary);

        var orderedItems = items
            .GroupBy(item => item.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderByDescending(item => item.Priority)
            .ThenBy(item => item.DueDate ?? DateOnly.MaxValue)
            .ThenBy(item => item.VehicleName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var criticalCount = orderedItems.Count(item => item.Priority == SmartAdvisorPriority.Critical);
        var warningCount = orderedItems.Count(item => item.Priority == SmartAdvisorPriority.Warning);
        var recommendationCount = orderedItems.Count(item => item.Priority == SmartAdvisorPriority.Recommendation);

        return new SmartAdvisorSummary(
            orderedItems.Count,
            criticalCount,
            warningCount,
            recommendationCount,
            BuildStatus(orderedItems.Count, criticalCount, warningCount, recommendationCount),
            orderedItems);
    }

    private void AddAuditItems(ICollection<SmartAdvisorItem> items, IReadOnlyList<AuditItem> auditItems)
    {
        foreach (var audit in auditItems)
        {
            var category = MapAuditCategory(audit);
            var entityKind = ApplicationEntityKinds.Normalize(audit.EntityKind);
            var priority = audit.Severity switch
            {
                AuditSeverity.Error => SmartAdvisorPriority.Critical,
                AuditSeverity.Warning => SmartAdvisorPriority.Warning,
                _ => SmartAdvisorPriority.Info
            };

            items.Add(new SmartAdvisorItem(
                $"audit-{audit.VehicleId}-{audit.EntityKind}-{audit.EntityId}-{audit.Title}",
                priority,
                category,
                audit.VehicleId,
                ValueOrFallback(audit.VehicleName, L("Common.UnknownVehicle")),
                entityKind,
                audit.EntityId,
                audit.Title,
                audit.Message,
                LF("SmartAdvisor.Detail.Audit", audit.Category, audit.Message),
                BuildActionLabel(entityKind),
                null));
        }
    }

    private void AddTimelineItems(ICollection<SmartAdvisorItem> items, VehimapDataSet dataSet, DateOnly today)
    {
        var deadlines = _timelineService.BuildFleetDeadlines(dataSet, today);
        foreach (var vehicle in dataSet.Vehicles)
        {
            foreach (var timeline in deadlines[vehicle.Id])
            {
                if (timeline.Attention == DeadlineAttention.None)
                    continue;

                var priority = timeline.Attention == DeadlineAttention.Overdue
                    ? SmartAdvisorPriority.Critical
                    : SmartAdvisorPriority.Warning;

                items.Add(new SmartAdvisorItem(
                    $"timeline-{timeline.VehicleId}-{timeline.Kind}-{timeline.EntryId}-{timeline.Date:yyyyMMdd}",
                    priority,
                    timeline.Kind == "maintenance" ? SmartAdvisorCategory.Maintenance : SmartAdvisorCategory.Deadlines,
                    timeline.VehicleId,
                    ValueOrFallback(timeline.VehicleName, vehicle.Name),
                    BuildTimelineEntityKind(timeline.Kind),
                    timeline.EntryId,
                    LF("SmartAdvisor.Title.Timeline", timeline.KindLabel, timeline.Title),
                    LF("SmartAdvisor.Summary.Timeline", timeline.Status, timeline.DateText),
                    ValueOrFallback(timeline.Detail, timeline.Title),
                    BuildTimelineActionLabel(timeline.Kind),
                    timeline.Date));
            }
        }
    }

    private void AddFuelItems(ICollection<SmartAdvisorItem> items, VehimapDataSet dataSet)
    {
        foreach (var (vehicle, warning) in _fuelAnalysisService.BuildFleetWarnings(dataSet))
        {
            var priority = warning.Severity switch
            {
                FuelAnalysisWarningSeverity.Error => SmartAdvisorPriority.Critical,
                FuelAnalysisWarningSeverity.Warning => SmartAdvisorPriority.Warning,
                _ => SmartAdvisorPriority.Recommendation
            };

            items.Add(new SmartAdvisorItem(
                $"fuel-{vehicle.Id}-{warning.Id}",
                priority,
                SmartAdvisorCategory.Fuel,
                vehicle.Id,
                vehicle.Name,
                EntityFuel,
                warning.FuelEntryId ?? string.Empty,
                warning.Title,
                warning.Description,
                L("SmartAdvisor.Detail.FuelAnalysis"),
                string.IsNullOrWhiteSpace(warning.FuelEntryId)
                    ? L("SmartAdvisor.Action.OpenFuel")
                    : L("SmartAdvisor.Action.OpenRelatedFuel"),
                null));
        }
    }

    private void AddCostItems(ICollection<SmartAdvisorItem> items, CostAnalysisSummary? costSummary)
    {
        if (costSummary is null)
        {
            return;
        }

        foreach (var vehicle in costSummary.Vehicles.Where(item => item.TotalCost > 0m && !item.CostPerKm.HasValue))
        {
            items.Add(new SmartAdvisorItem(
                $"cost-{vehicle.VehicleId}-cost-per-distance-unavailable",
                SmartAdvisorPriority.Recommendation,
                SmartAdvisorCategory.Costs,
                vehicle.VehicleId,
                ValueOrFallback(vehicle.VehicleName, L("Common.UnknownVehicle")),
                EntityCosts,
                vehicle.VehicleId,
                L("SmartAdvisor.Title.CostPerDistanceUnavailable"),
                L("SmartAdvisor.Summary.CostPerDistanceUnavailable"),
                L("SmartAdvisor.Detail.CostPerDistanceUnavailable"),
                L("SmartAdvisor.Action.OpenVehicleCosts"),
                null));
        }
    }

    private SmartAdvisorCategory MapAuditCategory(AuditItem item)
    {
        if (LocalizedResourceValueMatcher.Matches(_localizer, item.Category, "Audit.Category.Attachment"))
        {
            return SmartAdvisorCategory.Attachments;
        }

        if (LocalizedResourceValueMatcher.Matches(_localizer, item.Category, "Audit.Category.Maintenance"))
        {
            return SmartAdvisorCategory.Maintenance;
        }

        if (LocalizedResourceValueMatcher.Matches(_localizer, item.Category, "Audit.Category.Costs"))
        {
            return SmartAdvisorCategory.Costs;
        }

        if (string.Equals(ApplicationEntityKinds.Normalize(item.EntityKind), EntityFuel, StringComparison.Ordinal))
        {
            return SmartAdvisorCategory.Fuel;
        }

        if (LocalizedResourceValueMatcher.Matches(_localizer, item.Category, "Audit.Category.TechnicalInspection")
            || LocalizedResourceValueMatcher.Matches(_localizer, item.Category, "Audit.Category.GreenCard"))
        {
            return SmartAdvisorCategory.Deadlines;
        }

        return SmartAdvisorCategory.Data;
    }


    private static string BuildTimelineEntityKind(string kind) =>
        kind switch
        {
            "custom" => EntityReminder,
            "maintenance" => EntityMaintenance,
            "record" => EntityRecord,
            _ => EntityVehicle
        };

    private string BuildTimelineActionLabel(string kind) =>
        kind switch
        {
            "custom" => L("SmartAdvisor.Action.OpenReminder"),
            "maintenance" => L("SmartAdvisor.Action.OpenMaintenance"),
            "record" => L("SmartAdvisor.Action.OpenRecord"),
            _ => L("SmartAdvisor.Action.OpenVehicle")
        };

    private string BuildActionLabel(string entityKind) =>
        entityKind switch
        {
            EntityHistory => L("SmartAdvisor.Action.OpenHistory"),
            EntityFuel => L("SmartAdvisor.Action.OpenFuel"),
            EntityRecord => L("SmartAdvisor.Action.OpenRecord"),
            EntityMaintenance => L("SmartAdvisor.Action.OpenMaintenance"),
            EntityReminder => L("SmartAdvisor.Action.OpenReminder"),
            EntityCosts => L("SmartAdvisor.Action.OpenCosts"),
            _ => L("SmartAdvisor.Action.OpenVehicle")
        };

    private string BuildStatus(int totalCount, int criticalCount, int warningCount, int recommendationCount)
    {
        if (totalCount == 0)
        {
            return L("SmartAdvisor.Status.Empty");
        }

        var parts = new List<string>();
        if (criticalCount > 0)
        {
            parts.Add(LP("SmartAdvisor.Status.Part.Critical", criticalCount, criticalCount));
        }

        if (warningCount > 0)
        {
            parts.Add(LP("SmartAdvisor.Status.Part.Warning", warningCount, warningCount));
        }

        if (recommendationCount > 0)
        {
            parts.Add(LP("SmartAdvisor.Status.Part.Recommendation", recommendationCount, recommendationCount));
        }

        return LP("SmartAdvisor.Status.WithItems", totalCount, totalCount, string.Join(", ", parts));
    }

    private static string ValueOrFallback(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();


    private string L(string key) => _localizer.GetString(key);

    private string LF(string key, params object?[] args) => _localizer.Format(key, args);

    private string LP(string keyPrefix, int count, params object?[] args) =>
        _pluralizationService.Format(_localizer, keyPrefix, count, args);
}
