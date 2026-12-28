// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;

namespace Vehimap.Application.Services;

public sealed class AppDateFormatService : IAppDateFormatService
{
    private readonly IAppCultureService _cultureService;

    public AppDateFormatService()
        : this(new AppCultureService())
    {
    }

    public AppDateFormatService(IAppCultureService cultureService)
    {
        _cultureService = cultureService;
    }

    public string FormatDate(DateOnly value, AppCulturePreferences preferences) =>
        value.ToString("d", ResolveCulture(preferences));

    public string FormatDateTime(DateTime value, AppCulturePreferences preferences) =>
        value.ToString("g", ResolveCulture(preferences));

    public bool TryParseDate(string? text, AppCulturePreferences preferences, out DateOnly value)
    {
        var input = (text ?? string.Empty).Trim();
        // General parsing silently supplies missing days or years. Only accept complete dates.
        var culture = ResolveCulture(preferences);
        return DateOnly.TryParseExact(input, "d", culture, DateTimeStyles.AllowWhiteSpaces, out value)
            || VehimapValueParser.TryParseEventDate(input, out value);
    }

    private CultureInfo ResolveCulture(AppCulturePreferences preferences) =>
        _cultureService.ResolveCulture(_cultureService.Normalize(preferences).Language);
}
