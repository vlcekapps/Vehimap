// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Vehimap.Desktop.Views.Workspaces;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    private static VehimapDataSet CompletionData()
    {
        var data = BuildBaseDataSet();
        ConfigureNumberFormatAndUnits(data, "cs-CZ", "none", "comma", "km", "l");
        data.MaintenancePlans.Add(new("plan", "veh_1", "Olej", "5000", "12", "29.02.2024", "161", true, ""));
        data.FuelEntries.Add(new("fuel", "veh_1", "05.03.2024", "500", "20", "", true, "", ""));
        return data;
    }

    [Theory]
    [InlineData(false, "28.2.2024", "29.2.2024", "160", "161", "125,50", "CZK", "161 km")]
    [InlineData(true, "2/28/2024", "2/29/2024", "99", "100", "125.50", "USD", "100.0 mi")]
    public async Task Maintenance_completion_checks_its_own_baseline_not_later_fuel_and_stores_once(
        bool miles, string early, string lastDay, string low, string reading, string price, string currency, string minimum)
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        var data = CompletionData();
        if (miles) ConfigureUnits(data, "mi", "us_gal");
        data.Settings.SetValue("app", "currency", currency);
        var store = new SqliteVehimapDataStore();
        await store.SaveAsync(root, data);
        var vm = CreateViewModel(root, store);
        var dialog = vm.BuildMaintenanceCompletionDialogViewModel()!;
        Assert.Contains(currency, dialog.HistoryCostLabel);
        Assert.Contains(currency, dialog.HistoryCostName);
        Assert.Contains("Milena", dialog.CompletedDateHelp);
        Assert.Contains("Olej", dialog.CompletedDateHelp);
        var focus = new List<DesktopFocusTarget>();
        dialog.FocusRequested += focus.Add;
        dialog.CompletedDate = early;
        dialog.CompletedOdometer = low;
        dialog.HistoryCost = price;
        dialog.HistoryNote = "Původní poznámka";
        await dialog.SaveCommand.ExecuteAsync(null);
        Assert.Equal(DesktopFocusTarget.MaintenanceCompletionDate, focus.Last());
        Assert.Contains("2024", dialog.ErrorMessage);
        dialog.CompletedDate = lastDay;
        await dialog.SaveCommand.ExecuteAsync(null);
        Assert.Equal(DesktopFocusTarget.MaintenanceCompletionOdometer, focus.Last());
        Assert.Contains(minimum, dialog.ErrorMessage);
        Assert.Empty((await store.LoadAsync(root)).HistoryEntries);

        dialog.CompletedOdometer = reading;
        Assert.True(dialog.TryBuildResult(out var submitted));
        await dialog.SaveCommand.ExecuteAsync(null);
        Assert.False(dialog.IsEditing);
        await dialog.SaveCommand.ExecuteAsync(null);
        // A replay must fail even when the last service date and reading did not change.
        Assert.Equal(DesktopLocalization.GetString("MaintenanceCompletion.Status.PlanChanged"),
            await vm.ApplyMaintenanceCompletionAsync(submitted!));
        var saved = await store.LoadAsync(root);
        var work = Assert.Single(saved.HistoryEntries);
        Assert.Equal("125.5", work.Cost);
        Assert.Equal("Původní poznámka", work.Note);
        Assert.Equal("161", work.Odometer);
        Assert.Equal("29.02.2024", work.EventDate);
        Assert.Equal(data.MaintenancePlans, saved.MaintenancePlans);
    }

    [Theory]
    [InlineData("28.02.2024", "200")]
    [InlineData("01.03.2024", "160")]
    public async Task Maintenance_completion_rechecks_canonical_inputs_without_a_dialog(string date, string km)
    {
        var data = CompletionData();
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        var error = await vm.ApplyMaintenanceCompletionAsync(new(date, km, true, "12", "test"));
        Assert.NotEmpty(error);
        Assert.Equal(0, store.SaveCalls);
        Assert.Equal(data.MaintenancePlans, store.CurrentDataSet.MaintenancePlans);
        Assert.Empty(store.CurrentDataSet.HistoryEntries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Maintenance_completion_failed_commit_preserves_the_modal_draft_and_retries_once(bool dashboard) =>
        WithFormOwner(async owner =>
        {
            var data = CompletionData();
            var root = new VehimapDataRoot(_tempRoot, _tempRoot, true);
            var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
            var vm = CreateViewModel(root, store);
            var draft = dashboard ? vm.DashboardWorkspace.BuildDashboardMaintenanceCompletionDialogViewModel()!
                : vm.MaintenanceWorkspace.BuildMaintenanceCompletionDialogViewModel()!;
            draft.CompletedDate = "2.3.2024";
            draft.CompletedOdometer = "200";
            draft.HistoryCost = "125,50";
            draft.HistoryNote = "Doplněno zpětně";
            var editor = new MaintenanceCompletionWindow { DataContext = draft };
            var closed = editor.ShowDialog<bool>(owner);
            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                await SettleForm();
                var date = editor.FindControl<TextBox>("MaintenanceCompletionDateBox")!;
                Assert.True(date.IsFocused);
                SendChord(editor, PhysicalKey.Tab, RawInputModifiers.Shift);
                await SettleForm();
                Assert.True(editor.FindControl<Button>("CancelMaintenanceCompletionButton")!.IsFocused);
                store.WriteBarrier = barrier;
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                var write = draft.SaveCommand.ExecutionTask!;
                Assert.False(Assert.IsAssignableFrom<Control>(editor.Content).IsEnabled);
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                SendChord(editor, PhysicalKey.Escape, RawInputModifiers.None);
                editor.Close();
                Assert.True(editor.IsVisible);
                Assert.Equal(1, store.SaveCalls);
                barrier.SetException(new DataStoreFullException(new IOException("internal file path")));
                await write.WaitAsync(TimeSpan.FromSeconds(5));
                await SettleForm();
                Assert.False(closed.IsCompleted);
                Assert.True(date.IsFocused);
                var status = Assert.Single(editor.GetVisualDescendants().OfType<TextBlock>(),
                    c => AutomationProperties.GetAutomationId(c) == "MaintenanceCompletionStatusText");
                Assert.Equal(draft.ErrorMessage, AutomationProperties.GetName(status));
                Assert.Contains(DesktopLocalization.GetString("Error.Detail.DiskFull"), draft.ErrorMessage);
                Assert.DoesNotContain("internal file path", draft.ErrorMessage);
                Assert.Equal("125,50", draft.HistoryCost);
                Assert.Equal("Doplněno zpětně", draft.HistoryNote);
                Assert.Empty(store.CurrentDataSet.HistoryEntries);
                Assert.Equal("161", Assert.Single(store.CurrentDataSet.MaintenancePlans).LastServiceOdometer);
                store.WriteBarrier = null;
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                Assert.True(await closed.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.Equal(2, store.SaveCalls);
                var service = Assert.Single(store.CurrentDataSet.HistoryEntries);
                Assert.Equal("125.5", service.Cost);
                Assert.Equal("Doplněno zpětně", service.Note);
                Assert.Equal("200", Assert.Single(store.CurrentDataSet.MaintenancePlans).LastServiceOdometer);
            }
            finally
            {
                barrier.TrySetResult();
                if (editor.IsVisible) editor.Close();
            }
        });

    [Fact]
    public async Task Maintenance_completion_from_dashboard_returns_to_same_plan_after_reordering()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await session.Dispatch(async () =>
        {
            var data = CompletionData();
            var today = DateOnly.FromDateTime(DateTime.Today);
            data.MaintenancePlans[0] = data.MaintenancePlans[0] with
            {
                LastServiceDate = VehimapValueParser.FormatCanonicalEventDate(today.AddMonths(-11))
            };
            data.Reminders.Add(new("rem", "veh_1", "Kontrola",
                VehimapValueParser.FormatCanonicalEventDate(today.AddMonths(3)), "14", "", ""));
            var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
            var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
            var shell = new MainWindow { DataContext = vm };
            shell.Show();
            try
            {
                vm.SelectedVehicleTabIndex = DesktopTabIndexes.Dashboard;
                await SettleForm();
                var dashboard = vm.DashboardWorkspace;
                var dates = shell.GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == "DashboardTimelineListBox");
                var initial = dashboard.DashboardUpcomingTimeline.Single(item => item.EntryId == "plan");
                dashboard.SelectedDashboardTimelineItem = initial;
                Assert.True(WorkspaceFocusHelpers.FocusListBox(dates));
                SendChord(shell, PhysicalKey.L, RawInputModifiers.Control);
                await SettleForm();
                var editor = Assert.IsType<MaintenanceCompletionWindow>(Assert.Single(shell.OwnedWindows));
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                await SettleForm();
                Assert.Empty(shell.OwnedWindows);
                Assert.Single(store.CurrentDataSet.HistoryEntries);
                Assert.Equal(DesktopTabIndexes.Dashboard, vm.SelectedVehicleTabIndex);
                Assert.Equal("rem", dashboard.DashboardUpcomingTimeline.First().EntryId);
                Assert.Equal("plan", dashboard.SelectedDashboardTimelineItem?.EntryId);
                Assert.NotEqual(initial.Date, dashboard.SelectedDashboardTimelineItem?.Date);
                Assert.True(dates.IsKeyboardFocusWithin);
            }
            finally { shell.Close(); }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task Maintenance_completion_post_commit_error_does_not_repeat_the_work()
    {
        var store = new MutableStubLegacyDataStore(CompletionData(), cloneOnLoad: true);
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        var dialog = vm.BuildMaintenanceCompletionDialogViewModel()!;
        dialog.CompletedDate = "1.3.2024";
        vm.BackgroundRefreshRequested += () => throw new IOException("internal file path");
        await dialog.SaveCommand.ExecuteAsync(null);
        Assert.False(dialog.IsEditing);
        Assert.Equal(DesktopLocalization.GetString("Persistence.SavedRefreshFailed"), dialog.SavedMessage);
        Assert.Equal(dialog.SavedMessage, vm.ShellStatus);
        await dialog.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, store.SaveCalls);
        Assert.Single(store.CurrentDataSet.HistoryEntries);
    }
}
