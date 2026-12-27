// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Domain.Models;

namespace Vehimap.Desktop.ViewModels;

public sealed partial class MaintenanceCompletionDialogViewModel : ObservableObject
{
    private static readonly AppNumberFormatService NumberFormatService = new();
    private static readonly AppUnitFormatService UnitFormatService = new();

    private readonly AppCulturePreferences _culturePreferences;
    private readonly AppUnitPreferences _unitPreferences;
    private readonly IAppLocalizer _localizer;
    private readonly IAppDateFormatService _dateFormatService;

    public MaintenanceCompletionDialogViewModel(
        string vehicleName,
        string planTitle,
        string currentStatus,
        bool requiresOdometer,
        string completedDate,
        string completedOdometer,
        AppCulturePreferences? culturePreferences = null,
        AppUnitPreferences? unitPreferences = null,
        IAppLocalizer? localizer = null,
        IAppDateFormatService? dateFormatService = null)
    {
        VehicleName = vehicleName;
        PlanTitle = planTitle;
        CurrentStatus = currentStatus;
        RequiresOdometer = requiresOdometer;
        CompletedDate = completedDate;
        CompletedOdometer = completedOdometer;
        _culturePreferences = culturePreferences ?? new AppCulturePreferences();
        _unitPreferences = UnitFormatService.Normalize(unitPreferences ?? new AppUnitPreferences());
        _localizer = localizer ?? new ResourceAppLocalizer();
        _dateFormatService = dateFormatService ?? new AppDateFormatService();
    }

    public string VehicleName { get; }

    public string PlanTitle { get; }
    internal MaintenancePlan? SourcePlan { get; init; }

    public string CurrentStatus { get; }

    public bool RequiresOdometer { get; }

    public string DistanceUnitLabel =>
        UnitFormatService.GetDistanceUnitLabel(_unitPreferences);

    public string CompletedOdometerLabel => _localizer.Format("MaintenanceCompletion.CompletedOdometerLabel", DistanceUnitLabel);

    public string CompletedOdometerName => _localizer.Format("MaintenanceCompletion.CompletedOdometerName", DistanceUnitLabel);

    public string CompletedOdometerHelp => _localizer.Format("MaintenanceCompletion.CompletedOdometerHelp", DistanceUnitLabel);

    public string CompletedDateExample =>
        _localizer.Format("MaintenanceCompletion.CompletedDateExample", _dateFormatService.FormatDate(new DateOnly(2026, 4, 30), _culturePreferences));

    [ObservableProperty]
    private string completedDate = string.Empty;

    [ObservableProperty]
    private string completedOdometer = string.Empty;

    [ObservableProperty]
    private bool addHistory = true;

    [ObservableProperty]
    private string historyCost = string.Empty;

    [ObservableProperty]
    private string historyNote = string.Empty;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public string? ErrorFocusTarget { get; private set; }

    partial void OnAddHistoryChanged(bool value)
    {
        if (!value && ErrorFocusTarget == "MaintenanceCompletionHistoryCostBox")
        {
            ErrorMessage = string.Empty;
            ErrorFocusTarget = null;
        }
    }

    public bool TryBuildResult(out MaintenanceCompletionDialogResult? result)
    {
        ErrorMessage = string.Empty;
        ErrorFocusTarget = null;
        result = null;

        if (!_dateFormatService.TryParseDate(CompletedDate, _culturePreferences, out var parsedDate))
        {
            SetError(_localizer.Format("MaintenanceCompletion.Validation.CompletedDate", _dateFormatService.FormatDate(new DateOnly(2026, 4, 30), _culturePreferences)), "MaintenanceCompletionDateBox");
            return false;
        }

        var completedOdometerText = (CompletedOdometer ?? string.Empty).Trim();
        var normalizedOdometer = string.Empty;
        if (!string.IsNullOrWhiteSpace(completedOdometerText))
        {
            if (!NumberFormatService.TryParseDecimal(completedOdometerText, _culturePreferences, out var parsedOdometer)
                || !AppUnitFormatService.TryConvertWholeKilometers(parsedOdometer, _unitPreferences, out var convertedKilometers))
            {
                SetError(_localizer.Format("MaintenanceCompletion.Validation.CompletedOdometerNumber", DistanceUnitLabel), "MaintenanceCompletionOdometerBox");
                return false;
            }

            normalizedOdometer = convertedKilometers.ToString(CultureInfo.InvariantCulture);
        }
        else if (RequiresOdometer)
        {
            SetError(_localizer.GetString("MaintenanceCompletion.Validation.CompletedOdometerRequired"), "MaintenanceCompletionOdometerBox");
            return false;
        }

        var historyCostText = AddHistory ? (HistoryCost ?? string.Empty).Trim() : string.Empty;
        var normalizedCost = string.Empty;
        if (!string.IsNullOrWhiteSpace(historyCostText))
        {
            if (!NumberFormatService.TryParseDecimal(historyCostText, _culturePreferences, out var parsedCost) || parsedCost < 0m)
            {
                SetError(_localizer.GetString("MaintenanceCompletion.Validation.HistoryCost"), "MaintenanceCompletionHistoryCostBox");
                return false;
            }

            normalizedCost = parsedCost.ToString("0.##", CultureInfo.InvariantCulture);
        }

        result = new MaintenanceCompletionDialogResult(
            VehimapValueParser.FormatCanonicalEventDate(parsedDate),
            normalizedOdometer,
            AddHistory,
            normalizedCost,
            AddHistory ? (HistoryNote ?? string.Empty).Trim() : string.Empty) { SourcePlan = SourcePlan };
        return true;
    }

    private void SetError(string message, string focusTarget)
    {
        ErrorMessage = message;
        ErrorFocusTarget = focusTarget;
    }
}
