// SPDX-License-Identifier: GPL-3.0-or-later
using CommunityToolkit.Mvvm.ComponentModel;
using System.Globalization;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Storage.Legacy;

namespace Vehimap.Desktop.ViewModels;

public sealed partial class VehicleStarterBundleItemEditorViewModel : ObservableObject
{
    private static readonly AppNumberFormatService NumberFormatService = new();
    private static readonly AppUnitFormatService UnitFormatService = new();
    private static readonly AppDateFormatService DateFormatService = new();

    private readonly AppCulturePreferences _culturePreferences;
    private readonly AppUnitPreferences _unitPreferences;

    public VehicleStarterBundleItemEditorViewModel(
        VehicleStarterBundleTemplate template,
        AppCulturePreferences? culturePreferences = null,
        AppUnitPreferences? unitPreferences = null)
    {
        _culturePreferences = culturePreferences ?? new AppCulturePreferences();
        _unitPreferences = UnitFormatService.Normalize(unitPreferences ?? new AppUnitPreferences());
        Section = template.Section;
        SectionLabel = template.SectionLabel;
        Title = template.Title;
        IntervalDistance = FormatCanonicalDistanceForEditor(template.IntervalKm);
        IntervalMonths = template.IntervalMonths;
        RecordType = template.Section == VehicleStarterBundleSection.Record
            ? KnownValueOptions.NormalizeRecordTypeValue(template.RecordType)
            : template.RecordType;
        Provider = template.Provider;
        ValidFrom = template.ValidFrom;
        ValidTo = template.ValidTo;
        Price = VehimapValueParser.TryParseMoney(template.Price, out var price)
            ? NumberFormatService.FormatDecimal(price, _culturePreferences)
            : template.Price;
        DueDate = VehimapValueParser.TryParseEventDate(template.DueDate, out var due)
            ? DateFormatService.FormatDate(due, _culturePreferences)
            : template.DueDate;
        ReminderDays = template.ReminderDays;
        RepeatMode = template.Section == VehicleStarterBundleSection.Reminder
            ? KnownValueOptions.NormalizeReminderRepeatModeValue(template.RepeatMode)
            : template.RepeatMode;
        Note = template.Note;
        Category = template.Category;
        Subcategory = template.Subcategory;
    }

    public VehicleStarterBundleSection Section { get; }

    public string SectionLabel { get; }

    public bool IsMaintenance => Section == VehicleStarterBundleSection.Maintenance;

    public bool IsRecord => Section == VehicleStarterBundleSection.Record;

    public bool IsReminder => Section == VehicleStarterBundleSection.Reminder;

    public string Category { get; }

    public string Subcategory { get; }

    public string AccessibleLabel
    {
        get
        {
            var category = Category.Trim();
            var subcategory = Subcategory.Trim();
            if (!string.IsNullOrWhiteSpace(category) && !string.IsNullOrWhiteSpace(subcategory))
            {
                return LF("VehicleStarterBundle.AccessibleLabel.Full", SectionLabel, category, subcategory, Title);
            }

            return string.IsNullOrWhiteSpace(category)
                ? LF("VehicleStarterBundle.AccessibleLabel.Simple", SectionLabel, Title)
                : LF("VehicleStarterBundle.AccessibleLabel.Category", SectionLabel, category, Title);
        }
    }

    [ObservableProperty]
    private bool isSelected = true;

    [ObservableProperty]
    private string title;

    [ObservableProperty]
    private string intervalDistance;

    [ObservableProperty]
    private string intervalMonths;

    [ObservableProperty]
    private string recordType;

    public IReadOnlyList<LocalizedOptionViewModel> RecordTypeOptions => KnownValueOptions.RecordTypes(RecordType);

    public LocalizedOptionViewModel SelectedRecordTypeOption
    {
        get => KnownValueOptions.SelectRecordType(RecordType);
        set { if (value is not null) RecordType = value.Value; }
    }

    [ObservableProperty]
    private string provider;

    [ObservableProperty]
    private string validFrom;

    [ObservableProperty]
    private string validTo;

    [ObservableProperty]
    private string price;

    [ObservableProperty]
    private string dueDate;

    [ObservableProperty]
    private string reminderDays;

    [ObservableProperty]
    private string repeatMode;

    public IReadOnlyList<LocalizedOptionViewModel> ReminderRepeatModeOptions => KnownValueOptions.ReminderRepeatModes(RepeatMode);

    public LocalizedOptionViewModel SelectedReminderRepeatModeOption
    {
        get => KnownValueOptions.SelectReminderRepeatMode(RepeatMode);
        set { if (value is not null) RepeatMode = value.Value; }
    }

    [ObservableProperty]
    private string note;

    public override string ToString() => AccessibleLabel;

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(AccessibleLabel));

    partial void OnRecordTypeChanged(string value)
    {
        OnPropertyChanged(nameof(SelectedRecordTypeOption));
    }

    partial void OnRepeatModeChanged(string value)
    {
        OnPropertyChanged(nameof(SelectedReminderRepeatModeOption));
    }

    internal DesktopFocusTarget TitleTarget => Section switch
    {
        VehicleStarterBundleSection.Record => DesktopFocusTarget.RecordEditorTitle,
        VehicleStarterBundleSection.Reminder => DesktopFocusTarget.ReminderEditorTitle,
        _ => DesktopFocusTarget.MaintenanceEditorTitle
    };

    internal (DesktopFocusTarget Field, string Message)? Validate(out VehicleStarterBundleTemplate template)
    {
        template = new(Section, SectionLabel, Title.Trim(), "", "", "", "", "", "", "", "", "", "", Note.Trim(), Category, Subcategory);
        if (Title.Trim().Length == 0)
        {
            return (TitleTarget, L(Section switch
            {
                VehicleStarterBundleSection.Record => "RecordEditor.Validation.TitleRequired",
                VehicleStarterBundleSection.Reminder => "ReminderEditor.Validation.TitleRequired",
                _ => "MaintenanceEditor.Validation.TitleRequired"
            }));
        }

        if (IsMaintenance)
        {
            var km = string.Empty;
            if (!string.IsNullOrWhiteSpace(IntervalDistance))
            {
                if (!NumberFormatService.TryParseDecimal(IntervalDistance, _culturePreferences, out var distance)
                    || !AppUnitFormatService.TryConvertWholeKilometers(distance, _unitPreferences, out var converted)
                    || converted == 0)
                    return (DesktopFocusTarget.MaintenanceEditorIntervalDistance,
                        LF("MaintenanceEditor.Validation.IntervalDistanceInvalid", UnitFormatService.GetDistanceUnitLabel(_unitPreferences)));
                km = converted.ToString(CultureInfo.InvariantCulture);
            }
            var months = LegacyVehicleValueNormalization.NormalizePositiveInteger(IntervalMonths);
            if (!string.IsNullOrWhiteSpace(IntervalMonths) && months.Length == 0)
                return (DesktopFocusTarget.MaintenanceEditorIntervalMonths, L("MaintenanceEditor.Validation.IntervalMonthsInvalid"));
            if (km.Length == 0 && months.Length == 0)
                return (DesktopFocusTarget.MaintenanceEditorIntervalDistance, L("MaintenanceEditor.Validation.IntervalRequired"));
            template = template with { IntervalKm = km, IntervalMonths = months };
        }
        else if (IsRecord)
        {
            if (string.IsNullOrWhiteSpace(RecordType))
                return (DesktopFocusTarget.RecordEditorType, L("RecordEditor.Validation.TypeRequired"));
            var error = RecordEditorValues.Validate(ValidFrom, ValidTo, Price, _culturePreferences, out var values);
            if (error is not null) return error;
            template = template with
            {
                RecordType = KnownValueOptions.NormalizeRecordTypeValue(RecordType), Provider = Provider.Trim(),
                ValidFrom = values.ValidFrom, ValidTo = values.ValidTo, Price = values.Price
            };
        }
        else if (IsReminder)
        {
            if (!DateFormatService.TryParseDate(DueDate, _culturePreferences, out var date))
                return (DesktopFocusTarget.ReminderEditorDueDate,
                    LF("ReminderEditor.Validation.DueDateRequired", DateFormatService.FormatDate(new DateOnly(2026, 4, 30), _culturePreferences)));
            var days = LegacyVehicleValueNormalization.NormalizeReminderDays(ReminderDays);
            if (days.Length == 0)
                return (DesktopFocusTarget.ReminderEditorDays, L("ReminderEditor.Validation.ReminderDaysInvalid"));
            template = template with
            {
                DueDate = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ReminderDays = days, RepeatMode = KnownValueOptions.NormalizeReminderRepeatModeValue(RepeatMode)
            };
        }
        return null;
    }

    private string FormatCanonicalDistanceForEditor(string? canonicalKilometers)
    {
        var value = (canonicalKilometers ?? string.Empty).Trim();
        if (value.Length == 0 || !VehimapValueParser.TryParseDecimalNumber(value, out var kilometers))
        {
            return value;
        }

        var decimalPlaces = string.Equals(AppUnitFormatService.NormalizeDistanceUnit(_unitPreferences.DistanceUnit), AppUnitFormatService.Miles, StringComparison.Ordinal)
            ? 1
            : 0;
        var distance = UnitFormatService.ConvertDistanceFromKilometers(kilometers, _unitPreferences);
        return NumberFormatService.FormatDecimal(distance, _culturePreferences, decimalPlaces);
    }

    private static string L(string key) => DesktopLocalization.GetString(key);

    private static string LF(string key, params object?[] args) => DesktopLocalization.Localizer.Format(key, args);
}
