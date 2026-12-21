// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using System.Net;
using System.Text;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;

namespace Vehimap.Desktop.Services;

internal sealed class DesktopPrintableVehicleReportService
{
    private readonly IAppLocalizer _localizer;
    private readonly IAppDateFormatService _dateFormatService;
    private readonly IAppPluralizationService _pluralizationService;
    private AppCulturePreferences _culturePreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToCulturePreferences();

    public DesktopPrintableVehicleReportService(
        IAppLocalizer? localizer = null,
        IAppDateFormatService? dateFormatService = null,
        IAppPluralizationService? pluralizationService = null)
    {
        _localizer = localizer ?? new ResourceAppLocalizer();
        _dateFormatService = dateFormatService ?? new AppDateFormatService();
        _pluralizationService = pluralizationService ?? new AppPluralizationService();
        _culturePreferences = new AppLocaleDefaultsService()
            .GetDefaultsForLanguage(_localizer.GetString("PrintableReport.CultureName"))
            .ToCulturePreferences();
    }

    public void ApplySupportedSettings(DesktopSupportedSettingsSnapshot settings)
    {
        _culturePreferences = new AppCulturePreferences(
            settings.Language,
            settings.ThousandsSeparator,
            settings.DecimalSeparator);
    }

    public string BuildFileName(DateTime generatedAt) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "{0}-{1:yyyy-MM-dd}.html",
            L("PrintableReport.FileNamePrefix"),
            generatedAt);

    public string BuildHtml(
        VehimapDataSet dataSet,
        IReadOnlyDictionary<string, VehicleMeta> metaByVehicleId,
        ITimelineService timelineService,
        DateOnly today,
        DateTime generatedAt)
    {
        var deadlines = timelineService.BuildFleetDeadlines(dataSet, today);
        var sections = GetPrintableCategories(dataSet)
            .Select(category => BuildCategorySection(category, dataSet, metaByVehicleId, deadlines, _localizer))
            .ToList();

        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine($"<html lang=\"{Html(L("PrintableReport.HtmlLanguage"))}\">");
        builder.AppendLine("<head>");
        builder.AppendLine("  <meta charset=\"utf-8\">");
        builder.AppendLine($"  <title>{Html(L("PrintableReport.Title"))}</title>");
        builder.AppendLine("  <style>");
        builder.AppendLine("    body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#111;background:#fff;}");
        builder.AppendLine("    h1{margin:0 0 8px 0;font-size:28px;}");
        builder.AppendLine("    h2{margin:28px 0 10px 0;font-size:20px;border-bottom:1px solid #bbb;padding-bottom:4px;}");
        builder.AppendLine("    p.meta{margin:0 0 18px 0;color:#444;}");
        builder.AppendLine("    table{width:100%;border-collapse:collapse;margin-bottom:18px;}");
        builder.AppendLine("    th,td{border:1px solid #b9b9b9;padding:6px 8px;vertical-align:top;text-align:left;font-size:13px;}");
        builder.AppendLine("    th{background:#efefef;font-weight:600;}");
        builder.AppendLine("    p.empty{margin:8px 0 18px 0;color:#555;}");
        builder.AppendLine("    @media print{body{margin:12mm;}a{text-decoration:none;color:inherit;}}");
        builder.AppendLine("  </style>");
        builder.AppendLine("</head>");
        builder.AppendLine("<body>");
        builder.AppendLine($"  <h1>{Html(L("PrintableReport.Heading"))}</h1>");
        builder.AppendLine($"  <p class=\"meta\">{Html(LF(
            "PrintableReport.Meta",
            _dateFormatService.FormatDateTime(generatedAt, _culturePreferences),
            LP("PrintableReport.VehicleCount", dataSet.Vehicles.Count, dataSet.Vehicles.Count)))}</p>");
        foreach (var section in sections)
        {
            builder.Append(section);
        }

        builder.AppendLine("</body>");
        builder.AppendLine("</html>");
        return builder.ToString();
    }

    private static IReadOnlyList<string> GetPrintableCategories(VehimapDataSet dataSet)
    {
        var categories = new List<string>(LegacyKnownValues.Categories);
        var known = new HashSet<string>(LegacyKnownValues.Categories, StringComparer.CurrentCultureIgnoreCase);
        var extras = dataSet.Vehicles
            .Select(vehicle => vehicle.Category?.Trim() ?? string.Empty)
            .Where(category => !string.IsNullOrWhiteSpace(category) && !known.Contains(category))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(category => category, StringComparer.CurrentCultureIgnoreCase);

        categories.AddRange(extras);
        return categories;
    }

    private string BuildCategorySection(
        string category,
        VehimapDataSet dataSet,
        IReadOnlyDictionary<string, VehicleMeta> metaByVehicleId,
        IReadOnlyDictionary<string, IReadOnlyList<VehicleTimelineItem>> deadlines,
        IAppLocalizer localizer)
    {
        var vehicles = dataSet.Vehicles
            .Where(vehicle => string.Equals(vehicle.Category, category, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(vehicle => BuildDueSortKey(vehicle.NextTk))
            .ThenBy(vehicle => vehicle.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var builder = new StringBuilder();
        builder.AppendLine($"  <h2>{Html(localizer.Format("PrintableReport.SectionHeading", FormatCategory(category, localizer), vehicles.Count))}</h2>");
        if (vehicles.Count == 0)
        {
            builder.AppendLine($"  <p class=\"empty\">{Html(localizer.GetString("PrintableReport.EmptyCategory"))}</p>");
            return builder.ToString();
        }

        builder.AppendLine("  <table>");
        builder.AppendLine("    <thead><tr>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.Name"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.Note"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.MakeModel"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.Plate"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.Year"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.Power"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.VehicleState"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.Tags"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.LastTechnical"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.NextTechnical"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.GreenCardTo"))}</th>"
            + $"<th>{Html(localizer.GetString("PrintableReport.Column.Status"))}</th>"
            + "</tr></thead>");
        builder.AppendLine("    <tbody>");
        foreach (var vehicle in vehicles)
        {
            metaByVehicleId.TryGetValue(vehicle.Id, out var meta);
            var timeline = deadlines[vehicle.Id];
            builder.AppendLine("      <tr>");
            builder.AppendLine($"        <td>{Html(vehicle.Name)}</td>");
            builder.AppendLine($"        <td>{Html(vehicle.VehicleNote)}</td>");
            builder.AppendLine($"        <td>{Html(vehicle.MakeModel)}</td>");
            builder.AppendLine($"        <td>{Html(vehicle.Plate)}</td>");
            builder.AppendLine($"        <td>{Html(vehicle.Year)}</td>");
            builder.AppendLine($"        <td>{Html(vehicle.Power)}</td>");
            builder.AppendLine($"        <td>{Html(FormatVehicleState(meta?.State, localizer))}</td>");
            builder.AppendLine($"        <td>{Html(meta?.Tags ?? string.Empty)}</td>");
            builder.AppendLine($"        <td>{Html(VehicleDateService.FormatForDisplay(vehicle.LastTk, _culturePreferences))}</td>");
            builder.AppendLine($"        <td>{Html(VehicleDateService.FormatForDisplay(vehicle.NextTk, _culturePreferences))}</td>");
            builder.AppendLine($"        <td>{Html(VehicleDateService.FormatForDisplay(vehicle.GreenCardTo, _culturePreferences))}</td>");
            builder.AppendLine($"        <td>{Html(BuildPrintableStatusText(timeline, localizer))}</td>");
            builder.AppendLine("      </tr>");
        }

        builder.AppendLine("    </tbody>");
        builder.AppendLine("  </table>");
        return builder.ToString();
    }

    private static string BuildPrintableStatusText(IReadOnlyList<VehicleTimelineItem> timelineItems, IAppLocalizer localizer)
    {
        var parts = new List<string>();
        AddTimelineStatusPart(parts, timelineItems, "technical", localizer.GetString("PrintableReport.Status.Technical"));
        AddTimelineStatusPart(parts, timelineItems, "green", localizer.GetString("PrintableReport.Status.GreenCard"));
        AddTimelineStatusPart(parts, timelineItems, "custom", localizer.GetString("PrintableReport.Status.Reminder"));
        AddTimelineStatusPart(parts, timelineItems, "maintenance", localizer.GetString("PrintableReport.Status.Maintenance"));
        return string.Join(" | ", parts);
    }

    private static void AddTimelineStatusPart(List<string> parts, IReadOnlyList<VehicleTimelineItem> timelineItems, string kind, string label)
    {
        var relevantStatus = timelineItems
            .Where(item => string.Equals(item.Kind, kind, StringComparison.Ordinal))
            .Select(item => item.Status)
            .Where(status => !string.IsNullOrWhiteSpace(status) && !IsNoAlertStatus(status))
            .OrderBy(GetStatusPriority)
            .ThenBy(status => status, StringComparer.CurrentCultureIgnoreCase)
            .FirstOrDefault();

        if (!string.IsNullOrWhiteSpace(relevantStatus))
        {
            parts.Add($"{label}: {relevantStatus}");
        }
    }

    private static int GetStatusPriority(string status)
    {
        if (ContainsResourceStatus(status,
                "Timeline.Status.Overdue",
                "Timeline.Status.OverDistanceLimit",
                "Maintenance.Status.Overdue",
                "Maintenance.Status.OverDistanceLimit",
                "Reminder.Status.Overdue"))
        {
            return 0;
        }

        if (MatchesResourceStatus(status,
                "Timeline.Status.Today",
                "Reminder.Status.Today",
                "Maintenance.Status.Today",
                "Maintenance.Status.Now"))
        {
            return 1;
        }

        if (StartsWithResourceStatusPrefix(status,
                "Timeline.Status.DaysLeft",
                "Timeline.Status.WithinDistance",
                "Maintenance.Status.InDays",
                "Maintenance.Status.InOneDay",
                "Maintenance.Status.InDistance",
                "Reminder.Status.InDays"))
        {
            return 2;
        }

        return 3;
    }

    private static int BuildDueSortKey(string? dueText)
    {
        if (!VehicleDateService.TryGetDueDate(dueText, out var dueDate))
        {
            return int.MaxValue;
        }

        return dueDate.DayNumber;
    }

    private static bool IsNoAlertStatus(string status) =>
        MatchesResourceStatus(status, "Timeline.Status.NoAlert");

    private static bool MatchesResourceStatus(string status, params string[] keys) =>
        ResourceStatusValues(keys)
            .Any(value => string.Equals(status, value, StringComparison.OrdinalIgnoreCase));

    private static bool ContainsResourceStatus(string status, params string[] keys) =>
        ResourceStatusValues(keys)
            .Any(value => !string.IsNullOrWhiteSpace(value) && status.Contains(value, StringComparison.OrdinalIgnoreCase));

    private static bool StartsWithResourceStatusPrefix(string status, params string[] keys) =>
        ResourceStatusValues(keys)
            .Select(GetTemplatePrefix)
            .Where(prefix => !string.IsNullOrWhiteSpace(prefix))
            .Any(prefix => status.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> ResourceStatusValues(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            yield return EnglishStatusLocalizer.GetString(key);
            yield return CzechStatusLocalizer.GetString(key);
        }
    }

    private static string GetTemplatePrefix(string value)
    {
        var placeholderIndex = value.IndexOf("{0}", StringComparison.Ordinal);
        return placeholderIndex < 0
            ? value
            : value[..placeholderIndex];
    }

    private static string FormatCategory(string? value, IAppLocalizer localizer) =>
        LegacyKnownValueDisplayService.FormatCategory(value, localizer);

    private static string FormatVehicleState(string? value, IAppLocalizer localizer) =>
        LegacyKnownValueDisplayService.FormatVehicleState(value, localizer);

    private static readonly IAppLocalizer EnglishStatusLocalizer =
        new ResourceAppLocalizer(CultureInfo.GetCultureInfo(AppCultureService.EnglishLanguage));

    private static readonly IAppLocalizer CzechStatusLocalizer =
        new ResourceAppLocalizer(CultureInfo.GetCultureInfo(AppCultureService.CzechLanguage));

    private string L(string key) => _localizer.GetString(key);

    private string LF(string key, params object?[] args) => _localizer.Format(key, args);

    private string LP(string keyPrefix, int count, params object?[] args) =>
        _pluralizationService.Format(_localizer, _culturePreferences, keyPrefix, count, args);

    private static string Html(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
