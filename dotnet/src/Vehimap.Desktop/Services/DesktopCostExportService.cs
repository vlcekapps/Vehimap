// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using System.Net;
using System.Text;
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Domain.Models;

namespace Vehimap.Desktop.Services;

internal sealed class DesktopCostExportService
{
    private readonly bool _usesManagedLocalizer;
    private readonly IAppNumberFormatService _numberFormatService;
    private readonly IAppUnitFormatService _unitFormatService;
    private readonly IAppDateFormatService _dateFormatService;
    private IAppLocalizer _localizer;
    private CultureInfo _formatCulture = CultureInfo.CurrentCulture;
    private AppCulturePreferences _culturePreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToCulturePreferences();
    private AppUnitPreferences _unitPreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToUnitPreferences();
    private string _currency = AppLocaleDefaultsService.GetCurrentCultureDefaults().Currency;

    public DesktopCostExportService(
        IAppLocalizer? localizer = null,
        IAppNumberFormatService? numberFormatService = null,
        IAppUnitFormatService? unitFormatService = null,
        IAppDateFormatService? dateFormatService = null)
    {
        _usesManagedLocalizer = localizer is null;
        _localizer = localizer ?? new ResourceAppLocalizer();
        _numberFormatService = numberFormatService ?? new AppNumberFormatService();
        _unitFormatService = unitFormatService ?? new AppUnitFormatService(_numberFormatService);
        _dateFormatService = dateFormatService ?? new AppDateFormatService();
    }

    public void ApplySupportedSettings(DesktopSupportedSettingsSnapshot settings)
    {
        var cultureService = new AppCultureService();
        _formatCulture = cultureService.ResolveCulture(settings.Language);
        if (_usesManagedLocalizer)
        {
            _localizer = new ResourceAppLocalizer(_formatCulture);
        }

        _culturePreferences = new AppCulturePreferences(
            settings.Language,
            settings.ThousandsSeparator,
            settings.DecimalSeparator);
        _unitPreferences = new AppUnitPreferences(settings.DistanceUnit, settings.VolumeUnit);
        _currency = AppCurrencyFormatService.NormalizeCurrency(settings.Currency);
    }

    public string BuildFleetSummaryTsv(CostAnalysisSummary summary)
    {
        var lines = new List<string>
        {
            Tsv([
                L("CostExport.Column.Vehicle"),
                L("CostExport.Column.Category"),
                L("CostExport.Column.Fuel"),
                L("CostExport.Column.History"),
                L("CostExport.Column.Records"),
                L("CostExport.Column.Total"),
                L("CostExport.Column.Distance"),
                L("CostExport.Column.CostPerDistance"),
                L("CostExport.Column.Status")
            ])
        };

        foreach (var row in summary.Vehicles)
        {
            lines.Add(Tsv([
                row.VehicleName,
                FormatCategory(row.Category),
                Money(row.FuelCost),
                Money(row.HistoryCost),
                Money(row.RecordCost),
                Money(row.TotalCost),
                row.DistanceKm.HasValue ? FormatDistance(row.DistanceKm.Value, decimalPlaces: 1) : string.Empty,
                row.CostPerKm.HasValue ? FormatCostPerDistance(row.CostPerKm.Value) : string.Empty,
                FormatCostStatus(row.Status)
            ]));
        }

        return string.Join('\n', lines);
    }

    public string BuildVehicleDetailTsv(VehimapDataSet dataSet, string vehicleId, DateOnly periodStart, DateOnly periodEnd)
    {
        var vehicleName = GetVehicleName(dataSet, vehicleId);
        var periodLabel = BuildPeriodLabel(periodStart, periodEnd);
        var entries = BuildVehicleCostEntries(dataSet, vehicleId, periodStart, periodEnd);
        var lines = new List<string>
        {
            Tsv([
                L("CostExport.Column.Vehicle"),
                L("CostExport.Column.Period"),
                L("CostExport.Column.Date"),
                L("CostExport.Column.Group"),
                L("CostExport.Column.Title"),
                L("CostExport.Column.Amount"),
                L("CostExport.Column.ExtraInfo"),
                L("CostExport.Column.Note")
            ])
        };

        if (entries.Count == 0)
        {
            lines.Add(Tsv([vehicleName, periodLabel, string.Empty, L("CostExport.EmptyItems"), string.Empty, string.Empty, string.Empty, string.Empty]));
            return string.Join('\n', lines);
        }

        foreach (var entry in entries)
        {
            lines.Add(Tsv([
                vehicleName,
                periodLabel,
                entry.DateText,
                entry.Group,
                entry.Title,
                Money(entry.Amount),
                entry.ExtraInfo,
                entry.Note
            ]));
        }

        return string.Join('\n', lines);
    }

    public string BuildVehicleReportHtml(VehimapDataSet dataSet, CostAnalysisSummary summary, string vehicleId, DateTime generatedAt)
    {
        var vehicleName = GetVehicleName(dataSet, vehicleId);
        var periodLabel = BuildPeriodLabel(summary.PeriodStart, summary.PeriodEnd);
        var row = summary.Vehicles.FirstOrDefault(item => string.Equals(item.VehicleId, vehicleId, StringComparison.Ordinal));
        var entries = BuildVehicleCostEntries(dataSet, vehicleId, summary.PeriodStart, summary.PeriodEnd);

        var builder = new StringBuilder();
        builder.AppendLine($"<!DOCTYPE html><html lang=\"{L("CostExport.HtmlLanguage")}\"><head><meta charset=\"utf-8\">");
        builder.AppendLine($"<title>{Html(L("CostExport.ReportTitle"))}</title>");
        builder.AppendLine("<style>");
        builder.AppendLine("body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#1d2329;background:#f7f7f4;}");
        builder.AppendLine("h1,h2{margin:0 0 12px}.meta,.summary{margin:0 0 18px}.card{background:#fff;border:1px solid #d8ddd4;border-radius:8px;padding:16px;margin:0 0 18px}");
        builder.AppendLine("table{width:100%;border-collapse:collapse;background:#fff}th,td{border:1px solid #cfd5cb;padding:8px 10px;text-align:left;vertical-align:top}th{background:#edf2e8}.empty{font-style:italic;color:#666}");
        builder.AppendLine("</style></head><body>");
        builder.AppendLine($"<h1>{Html(L("CostExport.ReportHeading"))}</h1>");
        builder.AppendLine($"<p class=\"meta\">{Html(LF("CostExport.ReportMeta", vehicleName, periodLabel, _dateFormatService.FormatDateTime(generatedAt, _culturePreferences)))}</p>");

        builder.AppendLine($"<div class=\"card\"><h2>{Html(L("CostExport.ReportSummaryHeading"))}</h2>");
        if (row is null)
        {
            builder.AppendLine($"<p class=\"empty\">{Html(L("CostExport.ReportSummaryUnavailable"))}</p>");
        }
        else
        {
            var distance = row.DistanceKm.HasValue ? FormatDistance(row.DistanceKm.Value, decimalPlaces: 1) : L("Cost.Value.Unavailable");
            var costPerDistance = row.CostPerKm.HasValue ? FormatCostPerDistance(row.CostPerKm.Value) : L("Cost.Value.Unavailable");
            builder.AppendLine($"<p class=\"summary\">{Html(LF("CostExport.ReportSummaryLine", Money(row.TotalCost), distance, costPerDistance, FormatCostStatus(row.Status)))}</p>");
            builder.AppendLine($"<table aria-label=\"{Html(L("CostExport.ReportSummaryHeading"))}\"><thead><tr><th scope=\"col\">{Html(L("CostExport.Column.Group"))}</th><th scope=\"col\">{Html(L("CostExport.Column.Amount"))}</th></tr></thead><tbody>");
            builder.AppendLine($"<tr><td>{Html(L("CostExport.EntryGroup.Fuel"))}</td><td>{Html(Money(row.FuelCost))}</td></tr>");
            builder.AppendLine($"<tr><td>{Html(L("CostExport.EntryGroup.History"))}</td><td>{Html(Money(row.HistoryCost))}</td></tr>");
            builder.AppendLine($"<tr><td>{Html(L("CostExport.EntryGroup.Records"))}</td><td>{Html(Money(row.RecordCost))}</td></tr>");
            builder.AppendLine($"<tr><td><strong>{Html(L("CostExport.Column.Total"))}</strong></td><td><strong>{Html(Money(row.TotalCost))}</strong></td></tr>");
            builder.AppendLine("</tbody></table>");
        }

        builder.AppendLine("</div>");
        builder.AppendLine($"<div class=\"card\"><h2>{Html(L("CostExport.ReportDetailHeading"))}</h2>");
        if (entries.Count == 0)
        {
            builder.AppendLine($"<p class=\"empty\">{Html(L("CostExport.ReportDetailEmpty"))}</p>");
        }
        else
        {
            builder.AppendLine($"<table aria-label=\"{Html(L("CostExport.ReportDetailHeading"))}\"><thead><tr>");
            foreach (var key in new[] { "CostExport.Column.Date", "CostExport.Column.Group", "CostExport.Column.Title", "CostExport.Column.Amount", "CostExport.Column.ExtraInfo", "CostExport.Column.Note" })
                builder.AppendLine($"<th scope=\"col\">{Html(L(key))}</th>");
            builder.AppendLine("</tr></thead><tbody>");
            foreach (var entry in entries)
            {
                builder.AppendLine("<tr>");
                builder.AppendLine($"<td>{Html(entry.DateText)}</td>");
                builder.AppendLine($"<td>{Html(entry.Group)}</td>");
                builder.AppendLine($"<td>{Html(entry.Title)}</td>");
                builder.AppendLine($"<td>{Html(Money(entry.Amount))}</td>");
                builder.AppendLine($"<td>{Html(entry.ExtraInfo)}</td>");
                builder.AppendLine($"<td>{Html(entry.Note)}</td>");
                builder.AppendLine("</tr>");
            }

            builder.AppendLine("</tbody></table>");
        }

        builder.AppendLine("</div></body></html>");
        return builder.ToString();
    }

    public string BuildFleetSummaryFileName(CostAnalysisSummary summary) =>
        LF(
            "CostExport.FileName.FleetSummary",
            summary.PeriodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            summary.PeriodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    public string BuildVehicleDetailFileName(VehimapDataSet dataSet, string vehicleId, DateOnly periodStart, DateOnly periodEnd) =>
        LF(
            "CostExport.FileName.VehicleDetail",
            SafeFileName(GetVehicleName(dataSet, vehicleId)),
            periodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            periodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    public string BuildVehicleReportFileName(VehimapDataSet dataSet, string vehicleId, DateOnly periodStart, DateOnly periodEnd) =>
        LF(
            "CostExport.FileName.VehicleReport",
            SafeFileName(GetVehicleName(dataSet, vehicleId)),
            periodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            periodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    private List<CostExportEntry> BuildVehicleCostEntries(VehimapDataSet dataSet, string vehicleId, DateOnly periodStart, DateOnly periodEnd)
    {
        var entries = new List<CostExportEntry>();

        foreach (var entry in dataSet.FuelEntries)
        {
            if (!string.Equals(entry.VehicleId, vehicleId, StringComparison.Ordinal)
                || !TryGetDatedMoney(entry.EntryDate, entry.TotalCost, periodStart, periodEnd, out var date, out var amount))
            {
                continue;
            }

            var extra = JoinNonEmpty([
                TextPart(L("CostExport.Extra.Fuel"), FormatFuelType(entry.FuelType)),
                TextPart(L("CostExport.Extra.Volume"), FormatFuelVolume(entry.Liters)),
                TextPart(L("CostExport.Extra.Odometer"), FormatOdometer(entry.Odometer)),
                entry.FullTank ? L("CostExport.Extra.FullTank") : string.Empty
            ]);
            entries.Add(new CostExportEntry(date, _dateFormatService.FormatDate(date, _culturePreferences), L("CostExport.EntryGroup.Fuel"), string.IsNullOrWhiteSpace(entry.FuelType) ? L("CostExport.Entry.FuelFallback") : FormatFuelType(entry.FuelType), amount, extra, entry.Note));
        }

        foreach (var entry in dataSet.HistoryEntries)
        {
            if (!string.Equals(entry.VehicleId, vehicleId, StringComparison.Ordinal)
                || !TryGetDatedMoney(entry.EventDate, entry.Cost, periodStart, periodEnd, out var date, out var amount))
            {
                continue;
            }

            entries.Add(new CostExportEntry(
                date,
                _dateFormatService.FormatDate(date, _culturePreferences),
                L("CostExport.EntryGroup.History"),
                string.IsNullOrWhiteSpace(entry.EventType) ? L("CostExport.Entry.HistoryFallback") : entry.EventType,
                amount,
                TextPart(L("CostExport.Extra.Odometer"), FormatOdometer(entry.Odometer)),
                entry.Note));
        }

        foreach (var entry in dataSet.Records)
        {
            if (!string.Equals(entry.VehicleId, vehicleId, StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(entry.Price)
                || !VehimapValueParser.TryResolveRecordDate(entry, out var date)
                || date < periodStart
                || date > periodEnd
                || !VehimapValueParser.TryParseMoney(entry.Price, out var amount))
            {
                continue;
            }

            var dateText = date.ToString("MM/yyyy", CultureInfo.InvariantCulture);
            var extra = JoinNonEmpty([
                TextPart(L("CostExport.Extra.RecordType"), FormatRecordType(entry.RecordType)),
                TextPart(L("CostExport.Extra.Provider"), entry.Provider),
                TextPart(L("CostExport.Extra.Attachment"), ExportFilePolicy.FileNameOnly(entry.FilePath))
            ]);
            entries.Add(new CostExportEntry(
                date,
                dateText,
                L("CostExport.EntryGroup.Records"),
                string.IsNullOrWhiteSpace(entry.Title) ? L("CostExport.Entry.RecordFallback") : entry.Title,
                amount,
                extra,
                entry.Note));
        }

        return entries
            .OrderByDescending(item => item.Date)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static bool TryGetDatedMoney(string dateText, string moneyText, DateOnly periodStart, DateOnly periodEnd, out DateOnly date, out decimal amount)
    {
        amount = 0m;
        return VehimapValueParser.TryParseEventDate(dateText, out date)
            && date >= periodStart
            && date <= periodEnd
            && VehimapValueParser.TryParseMoney(moneyText, out amount);
    }

    private string BuildPeriodLabel(DateOnly periodStart, DateOnly periodEnd) =>
        LF(
            "CostAnalysis.PeriodLabel",
            _dateFormatService.FormatDate(periodStart, _culturePreferences),
            _dateFormatService.FormatDate(periodEnd, _culturePreferences));

    private string GetVehicleName(VehimapDataSet dataSet, string vehicleId) =>
        dataSet.Vehicles.FirstOrDefault(item => string.Equals(item.Id, vehicleId, StringComparison.Ordinal))?.Name
        ?? L("CostExport.Value.VehicleFallback");

    private string Money(decimal? value) =>
        value.HasValue ? _numberFormatService.FormatMoney(value.Value, _culturePreferences, _currency) : L("Cost.Value.Unavailable");

    private string FormatDistance(decimal kilometers, int decimalPlaces) =>
        _unitFormatService.FormatDistanceFromKilometers(kilometers, _culturePreferences, _unitPreferences, decimalPlaces);

    private string FormatCategory(string? value) =>
        LegacyKnownValueDisplayService.FormatCategory(value, _localizer);

    private string FormatFuelType(string? value) =>
        LegacyKnownValueDisplayService.FormatFuelType(value, _localizer);

    private string FormatRecordType(string? value) =>
        LegacyKnownValueDisplayService.FormatRecordType(value, _localizer);

    private string FormatCostPerDistance(decimal costPerKm)
    {
        var normalized = _unitFormatService.Normalize(_unitPreferences);
        var kilometersPerDisplayedUnit = _unitFormatService.ConvertDistanceToKilometers(1m, normalized);
        return AnalysisMath.Multiply(costPerKm, kilometersPerDisplayedUnit) is decimal cost
            ? LF("CostExport.Value.CostPerDistance", Money(cost), _unitFormatService.GetDistanceUnitLabel(normalized))
            : L("Cost.Value.Unavailable");
    }

    private string FormatCostStatus(string? status)
    {
        var normalized = (status ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        foreach (var key in CostStatusResourceKeys)
        {
            if (IsResourceValue(normalized, key))
            {
                return L(key);
            }
        }

        return normalized;
    }

    private string FormatFuelVolume(string? value)
    {
        return VehimapValueParser.TryParseDecimalNumber(value, out var liters)
            ? _unitFormatService.FormatVolumeFromLiters(liters, _culturePreferences, _unitPreferences, decimalPlaces: 2)
            : (value ?? string.Empty).Trim();
    }

    private string FormatOdometer(string? value)
    {
        return VehimapValueParser.TryParseOdometer(value, out var kilometers)
            ? FormatDistance(kilometers, decimalPlaces: 0)
            : (value ?? string.Empty).Trim();
    }

    private string L(string key) => _localizer.GetString(key);

    private string LF(string key, params object?[] args) => _localizer.Format(key, args);

    private static readonly string[] CostStatusResourceKeys =
    [
        "CostAnalysis.Status.NoCost",
        "CostAnalysis.Status.OutOfRange",
        "CostAnalysis.Status.OdometerRegression",
        "CostAnalysis.Status.MissingDistanceWithCost",
        "CostAnalysis.Status.NoDistance",
        "CostAnalysis.Status.Ok",
        "CostAnalysis.Status.ZeroDistanceWithCost",
        "CostAnalysis.Status.NoMovement",
        "CostAnalysis.Status.Inactive"
    ];

    private bool IsResourceValue(string value, string key) =>
        LocalizedResourceValueMatcher.Matches(_localizer, value, key);

    private static string Tsv(IEnumerable<string> fields) => string.Join('\t', fields.Select(TsvCell));

    private static string TsvCell(string? value)
    {
        var cell = (value ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        // Keep imported text literal, including leading quotes that could absorb a delimiter.
        foreach (var ch in cell)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch) || char.GetUnicodeCategory(ch) == UnicodeCategory.Format)
                continue;
            return ch is '=' or '+' or '-' or '@' or '"' or '\uFF1D' or '\uFF0B' or '\uFF0D' or '\uFF20'
                ? "'" + cell
                : cell;
        }
        return cell;
    }

    private static string TextPart(string label, string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : $"{label}: {value.Trim()}";

    private static string JoinNonEmpty(IEnumerable<string> values) =>
        string.Join("; ", values.Where(value => !string.IsNullOrWhiteSpace(value)));

    private string SafeFileName(string value)
    {
        var safe = string.IsNullOrWhiteSpace(value) ? L("CostExport.FileName.VehicleFallback") : value.Trim();
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(invalidChar, '_');
        }

        safe = string.Join("_", safe.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(safe) ? L("CostExport.FileName.VehicleFallback") : safe.Trim('_', '.');
    }

    private static string Html(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private sealed record CostExportEntry(
        DateOnly Date,
        string DateText,
        string Group,
        string Title,
        decimal Amount,
        string ExtraInfo,
        string Note);
}
