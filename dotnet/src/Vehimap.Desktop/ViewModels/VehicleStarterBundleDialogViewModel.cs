// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;

namespace Vehimap.Desktop.ViewModels;

internal sealed record BundleSaveOutcome(bool Saved, string Message, int? DuplicateIndex = null);

public sealed partial class VehicleStarterBundleDialogViewModel : ObservableObject
{
    private static readonly AppUnitFormatService UnitFormatService = new();
    private static readonly IAppPluralizationService PluralizationService = new AppPluralizationService();

    private readonly AppCulturePreferences _culturePreferences;
    private readonly AppUnitPreferences _unitPreferences;
    private readonly bool _showSectionCounts;
    private readonly string _emptySelectionText;
    private bool _changingSelection;

    public VehicleStarterBundleDialogViewModel(
        VehicleStarterBundlePreview preview,
        AppCulturePreferences? culturePreferences = null,
        AppUnitPreferences? unitPreferences = null,
        string currency = AppCurrencyFormatService.DefaultCurrency)
        : this(
            preview,
            L("VehicleStarterBundle.Title"),
            L("VehicleStarterBundle.HelpText"),
            L("VehicleStarterBundle.ItemsHeading"),
            L("VehicleStarterBundle.ItemsListName"),
            L("VehicleStarterBundle.DetailHint"),
            L("VehicleStarterBundle.EmptySelection"),
            showSectionCounts: true,
            culturePreferences,
            unitPreferences)
    {
        _currency = AppCurrencyFormatService.NormalizeCurrency(currency);
    }

    private VehicleStarterBundleDialogViewModel(
        VehicleStarterBundlePreview preview,
        string dialogTitle,
        string dialogHelpText,
        string itemsHeading,
        string itemsListName,
        string detailHint,
        string emptySelectionText,
        bool showSectionCounts,
        AppCulturePreferences? culturePreferences,
        AppUnitPreferences? unitPreferences)
    {
        _culturePreferences = culturePreferences ?? new AppCulturePreferences();
        _unitPreferences = UnitFormatService.Normalize(unitPreferences ?? new AppUnitPreferences());
        DialogTitle = dialogTitle;
        DialogHelpText = dialogHelpText;
        ItemsHeading = itemsHeading;
        ItemsListName = itemsListName;
        DetailHint = detailHint;
        _emptySelectionText = emptySelectionText;
        _showSectionCounts = showSectionCounts;
        VehicleId = preview.VehicleId;
        VehicleName = preview.VehicleName;
        ProfileLabel = string.IsNullOrWhiteSpace(preview.ProfileLabel) ? L("VehicleStarterBundle.Profile.Empty") : preview.ProfileLabel;
        Items = new ObservableCollection<VehicleStarterBundleItemEditorViewModel>(
            preview.Items.Select(item => new VehicleStarterBundleItemEditorViewModel(item, _culturePreferences, _unitPreferences)));
        Items.CollectionChanged += OnItemsCollectionChanged;

        foreach (var item in Items)
        {
            item.PropertyChanged += OnItemPropertyChanged;
        }

        SelectedItem = Items.FirstOrDefault();
        RefreshSummary();
    }

    public static VehicleStarterBundleDialogViewModel CreateMaintenanceTemplates(
        VehicleStarterBundlePreview preview,
        AppCulturePreferences? culturePreferences = null,
        AppUnitPreferences? unitPreferences = null) =>
        new(
            preview,
            L("VehicleStarterBundle.MaintenanceTitle"),
            L("VehicleStarterBundle.MaintenanceHelpText"),
            L("VehicleStarterBundle.MaintenanceItemsHeading"),
            L("VehicleStarterBundle.MaintenanceItemsListName"),
            L("VehicleStarterBundle.MaintenanceDetailHint"),
            L("VehicleStarterBundle.MaintenanceEmptySelection"),
            showSectionCounts: false,
            culturePreferences,
            unitPreferences);

    public string DialogTitle { get; }
    private readonly string _currency = AppCurrencyFormatService.DefaultCurrency;
    public string RecordPriceLabel => LF("VehicleStarterBundle.RecordPriceLabel", _currency);
    public string RecordPriceName => LF("VehicleStarterBundle.RecordPriceName", _currency);

    public string DialogHelpText { get; }

    public string ItemsHeading { get; }

    public string ItemsListName { get; }

    public string DetailHint { get; }

    public string VehicleId { get; }

    public string VehicleName { get; }

    public string ProfileLabel { get; }

    public ObservableCollection<VehicleStarterBundleItemEditorViewModel> Items { get; }

    public IReadOnlyList<LocalizedOptionViewModel> RecordTypeOptions => KnownValueOptions.RecordTypes();

    public IReadOnlyList<LocalizedOptionViewModel> ReminderRepeatModeOptions => KnownValueOptions.ReminderRepeatModes();

    public string DistanceUnitLabel =>
        UnitFormatService.GetDistanceUnitLabel(_unitPreferences);

    public string MaintenanceIntervalDistanceLabel =>
        LF("VehicleStarterBundle.MaintenanceIntervalDistanceLabel", DistanceUnitLabel);

    public string MaintenanceIntervalDistanceName =>
        LF("VehicleStarterBundle.MaintenanceIntervalDistanceName", DistanceUnitLabel);

    [ObservableProperty]
    private VehicleStarterBundleItemEditorViewModel? selectedItem;

    [ObservableProperty]
    private string summaryText = string.Empty;

    public bool CanApply => Items.Any(item => item.IsSelected);

    internal Func<IReadOnlyList<VehicleStarterBundleTemplate>, Task<BundleSaveOutcome>>? CommitAsync { get; set; }
    public event Action<DesktopFocusTarget>? FocusRequested;
    public bool IsEditing { get; private set; } = true;
    public string SavedMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [RelayCommand]
    private void Cancel() => IsEditing = false;

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!IsEditing || !CanApply) return;
        ErrorMessage = string.Empty;
        var selected = Items.Where(item => item.IsSelected).ToList();
        var templates = new List<VehicleStarterBundleTemplate>(selected.Count);
        foreach (var item in selected)
        {
            if (item.Validate(out var template) is { } error)
            {
                SelectedItem = item;
                ErrorMessage = error.Message;
                FocusRequested?.Invoke(error.Field);
                return;
            }
            templates.Add(template);
        }

        var outcome = CommitAsync is null
            ? new BundleSaveOutcome(false, L("VehicleStarterBundle.Status.VehicleChanged"))
            : await CommitAsync(templates);
        if (!outcome.Saved)
        {
            ErrorMessage = outcome.Message;
            if (outcome.DuplicateIndex is { } index)
            {
                SelectedItem = selected[index];
                FocusRequested?.Invoke(SelectedItem.TitleTarget);
            }
            return;
        }
        SavedMessage = outcome.Message;
        IsEditing = false;
    }

    [RelayCommand]
    private void SelectAll() => SetSelection(true);

    [RelayCommand]
    private void ClearSelection() => SetSelection(false);

    private void SetSelection(bool selected)
    {
        // Publish only the final count to the live region.
        _changingSelection = true;
        try
        {
            foreach (var item in Items) item.IsSelected = selected;
        }
        finally
        {
            _changingSelection = false;
            RefreshSummary();
        }
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (VehicleStarterBundleItemEditorViewModel item in e.OldItems)
            {
                item.PropertyChanged -= OnItemPropertyChanged;
            }
        }

        if (e.NewItems is not null)
        {
            foreach (VehicleStarterBundleItemEditorViewModel item in e.NewItems)
            {
                item.PropertyChanged += OnItemPropertyChanged;
            }
        }

        RefreshSummary();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_changingSelection && e.PropertyName is nameof(VehicleStarterBundleItemEditorViewModel.IsSelected))
            RefreshSummary();
    }

    private void RefreshSummary()
    {
        var selectedItems = Items.Where(item => item.IsSelected).ToList();
        var maintenanceCount = selectedItems.Count(item => item.Section == VehicleStarterBundleSection.Maintenance);
        var recordCount = selectedItems.Count(item => item.Section == VehicleStarterBundleSection.Record);
        var reminderCount = selectedItems.Count(item => item.Section == VehicleStarterBundleSection.Reminder);
        SummaryText = selectedItems.Count == 0
            ? _emptySelectionText
            : _showSectionCounts
                ? LP("VehicleStarterBundle.Summary.SectionCounts", selectedItems.Count, selectedItems.Count, maintenanceCount, recordCount, reminderCount)
                : LP("VehicleStarterBundle.Summary.MaintenanceOnly", maintenanceCount, maintenanceCount);
        OnPropertyChanged(nameof(CanApply));
    }

    private static string L(string key) => DesktopLocalization.Localizer.GetString(key);

    private static string LF(string key, params object?[] args) => DesktopLocalization.Localizer.Format(key, args);

    private string LP(string keyPrefix, int count, params object?[] args) =>
        PluralizationService.Format(DesktopLocalization.Localizer, _culturePreferences, keyPrefix, count, args);
}
