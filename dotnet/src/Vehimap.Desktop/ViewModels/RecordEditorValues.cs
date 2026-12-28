// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Storage.Legacy;

namespace Vehimap.Desktop.ViewModels;

internal readonly record struct RecordEditorValues(string ValidFrom, string ValidTo, string Price)
{
    private static readonly AppNumberFormatService Numbers = new();

    public static (DesktopFocusTarget Field, string Message)? Validate(
        string? from, string? to, string? price, AppCulturePreferences culture, out RecordEditorValues values)
    {
        values = default;
        var start = LegacyVehicleValueNormalization.NormalizeMonthYear(from);
        var end = LegacyVehicleValueNormalization.NormalizeMonthYear(to);
        if (!string.IsNullOrWhiteSpace(from) && start.Length == 0)
            return (DesktopFocusTarget.RecordEditorValidFrom, DesktopLocalization.GetString("RecordEditor.Validation.ValidFromInvalid"));
        if (!string.IsNullOrWhiteSpace(to) && end.Length == 0)
            return (DesktopFocusTarget.RecordEditorValidTo, DesktopLocalization.GetString("RecordEditor.Validation.ValidToInvalid"));
        if (LegacyVehicleValueNormalization.TryGetMonthYearOrder(start, out var first)
            && LegacyVehicleValueNormalization.TryGetMonthYearOrder(end, out var last) && first > last)
            return (DesktopFocusTarget.RecordEditorValidFrom, DesktopLocalization.GetString("RecordEditor.Validation.ValidRangeInvalid"));

        var canonicalPrice = string.Empty;
        if (!string.IsNullOrWhiteSpace(price))
        {
            if (!Numbers.TryParseDecimal(price, culture, out var amount) || amount < 0)
                return (DesktopFocusTarget.RecordEditorPrice, DesktopLocalization.GetString("RecordEditor.Validation.PriceInvalid"));
            canonicalPrice = amount.ToString("0.##", CultureInfo.InvariantCulture);
        }

        values = new(start, end, canonicalPrice);
        return null;
    }
}
