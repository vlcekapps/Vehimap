// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Services;

public static class VehimapValueParser
{
    private static readonly string[] MoneyMarkers =
    [
        AppCurrencyFormatService.CzechCrowns, AppCurrencyFormatService.UsDollars,
        AppCurrencyFormatService.Euros, AppCurrencyFormatService.BritishPounds,
        AppCurrencyFormatService.GetCurrencySymbol(AppCurrencyFormatService.CzechCrowns),
        AppCurrencyFormatService.GetCurrencySymbol(AppCurrencyFormatService.UsDollars),
        AppCurrencyFormatService.GetCurrencySymbol(AppCurrencyFormatService.Euros),
        AppCurrencyFormatService.GetCurrencySymbol(AppCurrencyFormatService.BritishPounds)
    ];

    private static readonly string[] EventDateFormats =
    [
        "dd.MM.yyyy",
        "d.M.yyyy",
        "dd/MM/yyyy",
        "d/M/yyyy",
        "dd-MM-yyyy",
        "d-M-yyyy",
        "yyyy-MM-dd",
        "yyyy/MM/dd"
    ];

    private static readonly string[] MonthYearFormats =
    [
        "MM/yyyy",
        "M/yyyy",
        "MM.yyyy",
        "M.yyyy",
        "MM-yyyy",
        "M-yyyy",
        "yyyy-MM",
        "yyyy/MM"
    ];

    public static bool TryParseEventDate(string? text, out DateOnly value)
    {
        return DateOnly.TryParseExact(
            (text ?? string.Empty).Trim(),
            EventDateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out value);
    }

    public static string FormatCanonicalEventDate(DateOnly value) =>
        value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public static bool TryParseMonthYear(string? text, out DateOnly value)
    {
        var input = (text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            value = default;
            return false;
        }

        if (DateOnly.TryParseExact(input, MonthYearFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
        {
            value = new DateOnly(value.Year, value.Month, 1);
            return true;
        }

        value = default;
        return false;
    }

    public static bool TryResolveRecordDate(VehicleRecord record, out DateOnly value)
    {
        if (TryParseMonthYear(record.ValidTo, out value))
        {
            return true;
        }

        return TryParseMonthYear(record.ValidFrom, out value);
    }

    public static bool TryParseMoney(string? text, out decimal value)
    {
        return TryParseDecimalCore(text, out value, stripCommonMoneyMarkers: true);
    }

    public static bool TryParseDecimalNumber(string? text, out decimal value)
    {
        return TryParseDecimalCore(text, out value, stripCommonMoneyMarkers: false);
    }

    private static bool TryParseDecimalCore(string? text, out decimal value, bool stripCommonMoneyMarkers)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text)) return false;

        // Only accept a known currency at the edge, never merge digits across arbitrary text.
        var input = text.Trim();
        if (stripCommonMoneyMarkers)
        {
            foreach (var marker in MoneyMarkers)
            {
                if (input.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
                    input = input[marker.Length..].TrimStart();
                else if (input.EndsWith(marker, StringComparison.OrdinalIgnoreCase))
                    input = input[..^marker.Length].TrimEnd();
                else
                    continue;
                break;
            }

            if (input.EndsWith(",-", StringComparison.Ordinal) || input.EndsWith(".-", StringComparison.Ordinal))
                input = input[..^2];
        }

        if (input.Length == 0) return false;
        var unsigned = input[0] is '-' or '+' ? input.AsSpan(1) : input.AsSpan();
        var point = unsigned.LastIndexOfAny('.', ',');
        // One separator denotes decimals. When both occur, the last is the decimal mark.
        var integer = point < 0 ? unsigned : unsigned[..point];
        var fraction = point < 0 ? default : unsigned[(point + 1)..];
        if (point >= 0 && (fraction.IsEmpty || fraction.ContainsAnyExceptInRange('0', '9'))) return false;

        char? group = null;
        var digits = 0;
        foreach (var ch in integer)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits++;
                continue;
            }

            var separator = ch is '\u00A0' or '\u202F' ? ' ' : ch;
            if (separator is not (' ' or '.' or ',') || (point >= 0 && separator == unsigned[point])
                || (group is null ? digits is < 1 or > 3 : separator != group || digits != 3))
                return false;
            group = separator;
            digits = 0;
        }

        if (group.HasValue && digits != 3) return false;
        if (group is char grouping)
        {
            input = input.Replace('\u00A0', ' ').Replace('\u202F', ' ')
                .Replace(grouping.ToString(), string.Empty, StringComparison.Ordinal);
        }
        return decimal.TryParse(input.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value);
    }

    public static bool TryParseOdometer(string? text, out int value)
    {
        value = 0;
        var clean = (text ?? string.Empty).Trim()
            .Replace("\u00A0", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal);

        return !string.IsNullOrWhiteSpace(clean)
            && int.TryParse(clean, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
            && value >= 0;
    }
}
