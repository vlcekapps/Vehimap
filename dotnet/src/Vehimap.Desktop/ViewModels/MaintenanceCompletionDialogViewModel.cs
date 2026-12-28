// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
        IAppDateFormatService? dateFormatService = null,
        string currency = AppCurrencyFormatService.DefaultCurrency)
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
        var code = AppCurrencyFormatService.NormalizeCurrency(currency);
        HistoryCostLabel = _localizer.Format("MaintenanceCompletion.HistoryCost", code);
        HistoryCostName = _localizer.Format("MaintenanceCompletion.HistoryCostName", code);
    }

    public string VehicleName { get; }

    public string PlanTitle { get; }
    internal MaintenancePlan? SourcePlan { get; init; }
    internal Func<MaintenanceCompletionDialogResult, Task<MaintenanceCompletionOutcome>>? CommitAsync { get; init; }
    public event Action<DesktopFocusTarget>? FocusRequested;
    public bool IsEditing { get; private set; } = true;
    public string SavedMessage { get; private set; } = string.Empty;
    public string HistoryCostLabel { get; }
    public string HistoryCostName { get; }

    public string CurrentStatus { get; }

    public bool RequiresOdometer { get; }

    public string DistanceUnitLabel =>
        UnitFormatService.GetDistanceUnitLabel(_unitPreferences);

    public string CompletedOdometerLabel => _localizer.Format("MaintenanceCompletion.CompletedOdometerLabel", DistanceUnitLabel);

    public string CompletedOdometerName => _localizer.Format("MaintenanceCompletion.CompletedOdometerName", DistanceUnitLabel);

    public string CompletedOdometerHelp => _localizer.Format("MaintenanceCompletion.CompletedOdometerHelp", DistanceUnitLabel);

    public string CompletedDateExample =>
        _localizer.Format("MaintenanceCompletion.CompletedDateExample", _dateFormatService.FormatDate(new DateOnly(2026, 4, 30), _culturePreferences));

    public string CompletedDateHelp =>
        _localizer.Format("MaintenanceCompletion.Context", VehicleName, PlanTitle, CompletedDateExample);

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

    public DesktopFocusTarget? ErrorFocusTarget { get; private set; }

    [RelayCommand]
    private void Cancel() => IsEditing = false;

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!IsEditing) return;
        if (!TryBuildResult(out var result) || result is null)
        {
            FocusRequested?.Invoke(ErrorFocusTarget ?? DesktopFocusTarget.MaintenanceCompletionDate);
            return;
        }

        var outcome = CommitAsync is null
            ? new MaintenanceCompletionOutcome(false, _localizer.GetString("MaintenanceCompletion.Status.PlanChanged"))
            : await CommitAsync(result);
        if (!outcome.Saved)
        {
            SetError(outcome.Message, DesktopFocusTarget.MaintenanceCompletionDate);
            FocusRequested?.Invoke(DesktopFocusTarget.MaintenanceCompletionDate);
            return;
        }

        SavedMessage = outcome.Message;
        IsEditing = false;
    }

    partial void OnAddHistoryChanged(bool value)
    {
        if (!value && ErrorFocusTarget == DesktopFocusTarget.MaintenanceCompletionCost)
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
            SetError(_localizer.Format("MaintenanceCompletion.Validation.CompletedDate", _dateFormatService.FormatDate(new DateOnly(2026, 4, 30), _culturePreferences)), DesktopFocusTarget.MaintenanceCompletionDate);
            return false;
        }

        if (VehimapValueParser.TryParseEventDate(SourcePlan?.LastServiceDate, out var previousDate) && parsedDate < previousDate)
        {
            SetError(_localizer.Format("MaintenanceCompletion.Validation.BeforeLastDate", _dateFormatService.FormatDate(previousDate, _culturePreferences)),
                DesktopFocusTarget.MaintenanceCompletionDate);
            return false;
        }

        var completedOdometerText = (CompletedOdometer ?? string.Empty).Trim();
        var normalizedOdometer = string.Empty;
        if (!string.IsNullOrWhiteSpace(completedOdometerText))
        {
            if (!NumberFormatService.TryParseDecimal(completedOdometerText, _culturePreferences, out var parsedOdometer)
                || !AppUnitFormatService.TryConvertWholeKilometers(parsedOdometer, _unitPreferences, out var convertedKilometers))
            {
                SetError(_localizer.Format("MaintenanceCompletion.Validation.CompletedOdometerNumber", DistanceUnitLabel), DesktopFocusTarget.MaintenanceCompletionOdometer);
                return false;
            }

            if (VehimapValueParser.TryParseOdometer(SourcePlan?.LastServiceOdometer, out var previousKm) && convertedKilometers < previousKm)
            {
                SetError(_localizer.Format("MaintenanceCompletion.Validation.BeforeLastOdometer",
                    UnitFormatService.FormatDistanceFromKilometers(previousKm, _culturePreferences, _unitPreferences,
                        _unitPreferences.DistanceUnit == AppUnitFormatService.Miles ? 1 : 0)),
                    DesktopFocusTarget.MaintenanceCompletionOdometer);
                return false;
            }

            normalizedOdometer = convertedKilometers.ToString(CultureInfo.InvariantCulture);
        }
        else if (RequiresOdometer)
        {
            SetError(_localizer.GetString("MaintenanceCompletion.Validation.CompletedOdometerRequired"), DesktopFocusTarget.MaintenanceCompletionOdometer);
            return false;
        }

        var historyCostText = AddHistory ? (HistoryCost ?? string.Empty).Trim() : string.Empty;
        var normalizedCost = string.Empty;
        if (!string.IsNullOrWhiteSpace(historyCostText))
        {
            if (!NumberFormatService.TryParseDecimal(historyCostText, _culturePreferences, out var parsedCost) || parsedCost < 0m)
            {
                SetError(_localizer.GetString("MaintenanceCompletion.Validation.HistoryCost"), DesktopFocusTarget.MaintenanceCompletionCost);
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

    private void SetError(string message, DesktopFocusTarget focusTarget)
    {
        ErrorMessage = message;
        ErrorFocusTarget = focusTarget;
    }
}
