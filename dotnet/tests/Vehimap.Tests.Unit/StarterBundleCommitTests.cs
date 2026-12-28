// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Vehimap.Application.Abstractions;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Fact]
    public async Task Starter_bundle_rechecks_the_host_and_never_resubmits_after_refresh_failed()
    {
        var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        var preview = vm.VehicleDetailWorkspace.BuildVehicleStarterBundlePreview();
        var current = true;
        var draft = vm.VehicleDetailWorkspace.BuildBundleDialog(preview, () => current);
        current = false;
        await draft.SaveCommand.ExecuteAsync(null);
        Assert.True(draft.IsEditing);
        Assert.Equal(0, store.SaveCalls);
        Assert.Equal(DesktopLocalization.GetString("VehicleStarterBundle.Status.VehicleChanged"), draft.ErrorMessage);

        current = true;
        vm.BackgroundRefreshRequested += () => throw new IOException("internal file path");
        await draft.SaveCommand.ExecuteAsync(null);
        Assert.False(draft.IsEditing);
        Assert.Equal(DesktopLocalization.GetString("Persistence.SavedRefreshFailed"), draft.SavedMessage);
        Assert.Equal(draft.SavedMessage, vm.ShellStatus);
        await draft.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, store.SaveCalls);
        Assert.Equal(preview.MaintenanceCount, store.CurrentDataSet.MaintenancePlans.Count);
        Assert.Equal(preview.RecordCount, store.CurrentDataSet.Records.Count);
        Assert.Equal(preview.ReminderCount, store.CurrentDataSet.Reminders.Count);
    }

    [Theory]
    [InlineData(false, "1250,50", "29.2.2024", "161", "CZK")]
    [InlineData(true, "1,250.50", "2/29/2024", "100", "USD")]
    public async Task Starter_bundle_validates_all_selected_rows_before_writing_sqlite(
        bool english, string price, string due, string interval, string currency)
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        var data = BuildBaseDataSet();
        if (english) ConfigureUnits(data, "mi", "us_gal");
        else ConfigureNumberFormatAndUnits(data, "cs-CZ", "none", "comma", "km", "l");
        data.Settings.SetValue("app", "currency", currency);
        var store = new SqliteVehimapDataStore();
        await store.SaveAsync(root, data);
        var vm = CreateViewModel(root, store);
        var draft = vm.VehicleDetailWorkspace.BuildBundleDialog(vm.BuildVehicleStarterBundlePreview("veh_1"), () => true);
        Assert.Contains(currency, draft.RecordPriceName);
        Assert.Contains(currency, vm.RecordWorkspace.RecordPriceLabel);
        var plan = draft.Items.First(i => i.IsMaintenance);
        var record = draft.Items.First(i => i.IsRecord);
        var reminder = draft.Items.First(i => i.IsReminder);
        draft.ClearSelectionCommand.Execute(null);
        draft.Items.Last(i => i.IsRecord).Title = "";
        plan.IsSelected = record.IsSelected = reminder.IsSelected = true;
        var focus = new List<DesktopFocusTarget>();
        draft.FocusRequested += focus.Add;
        async Task Invalid(VehicleStarterBundleItemEditorViewModel row, DesktopFocusTarget field)
        {
            focus.Clear();
            await draft.SaveCommand.ExecuteAsync(null);
            Assert.True(draft.IsEditing);
            Assert.NotEmpty(draft.ErrorMessage);
            Assert.Same(row, draft.SelectedItem);
            Assert.Equal(field, Assert.Single(focus));
        }

        plan.IntervalDistance = "0";
        await Invalid(plan, DesktopFocusTarget.MaintenanceEditorIntervalDistance);
        plan.IntervalDistance = "";
        plan.IntervalMonths = "-1";
        await Invalid(plan, DesktopFocusTarget.MaintenanceEditorIntervalMonths);
        plan.IntervalMonths = "";
        await Invalid(plan, DesktopFocusTarget.MaintenanceEditorIntervalDistance);
        plan.IntervalDistance = interval;
        record.ValidFrom = "13/2025";
        await Invalid(record, DesktopFocusTarget.RecordEditorValidFrom);
        record.ValidFrom = "2/2025";
        record.ValidTo = "1/2025";
        await Invalid(record, DesktopFocusTarget.RecordEditorValidFrom);
        record.ValidTo = "2/2026";
        record.Price = "-10";
        await Invalid(record, DesktopFocusTarget.RecordEditorPrice);
        record.Price = price;
        reminder.DueDate = english ? "2/29/2025" : "29.2.2025";
        await Invalid(reminder, DesktopFocusTarget.ReminderEditorDueDate);
        reminder.DueDate = due;
        reminder.ReminderDays = "1000";
        await Invalid(reminder, DesktopFocusTarget.ReminderEditorDays);
        var before = await store.LoadAsync(root);
        Assert.Empty(before.MaintenancePlans);
        Assert.Empty(before.Records);
        Assert.Empty(before.Reminders);

        reminder.ReminderDays = "0";
        await draft.SaveCommand.ExecuteAsync(null);
        Assert.False(draft.IsEditing, draft.ErrorMessage);
        var saved = await store.LoadAsync(root);
        Assert.Equal("161", Assert.Single(saved.MaintenancePlans).IntervalKm);
        var document = Assert.Single(saved.Records);
        Assert.Equal("02/2025", document.ValidFrom);
        Assert.Equal("02/2026", document.ValidTo);
        Assert.Equal("1250.5", document.Price);
        Assert.Equal("2024-02-29", Assert.Single(saved.Reminders).DueDate);
        Assert.Equal("0", saved.Reminders[0].ReminderDays);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Starter_bundle_keeps_drafts_and_focus_on_conflict_or_failed_save(bool templatesOnly) =>
        WithFormOwner(async owner =>
        {
            var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
            var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
            var draft = templatesOnly
                ? vm.MaintenanceWorkspace.BuildTemplateDialog(vm.BuildMaintenanceTemplatePreview("veh_1"), () => true)
                : vm.VehicleDetailWorkspace.BuildBundleDialog(vm.BuildVehicleStarterBundlePreview("veh_1"), () => true);
            var summaries = 0;
            draft.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(draft.SummaryText)) summaries++;
            };
            var window = new VehicleStarterBundleWindow { DataContext = draft };
            var closed = window.ShowDialog<bool>(owner);
            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                await SettleForm();
                var list = window.FindControl<ListBox>("BundleItemsListBox")!;
                Assert.True(list.IsKeyboardFocusWithin);
                var cancel = window.FindControl<Button>("CancelBundleButton")!;
                SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                await SettleForm();
                Assert.True(cancel.IsFocused);
                var first = draft.Items[0];
                var second = draft.Items[1];
                draft.ClearSelectionCommand.Execute(null);
                Assert.Equal(1, summaries);
                draft.SelectAllCommand.Execute(null);
                Assert.Equal(2, summaries);
                draft.ClearSelectionCommand.Execute(null);
                first.IsSelected = second.IsSelected = true;
                second.Title = " " + first.Title.ToUpperInvariant();
                second.Note = "Poznámka";
                SendChord(window, PhysicalKey.S, RawInputModifiers.Control);
                await SettleForm();
                Assert.Same(second, list.SelectedItem);
                Assert.True(window.FindControl<TextBox>("BundleMaintenanceTitleBox")!.IsFocused);
                Assert.Contains(second.Title.Trim(), draft.ErrorMessage);
                Assert.Equal(0, store.SaveCalls);

                window.Width = 360;
                window.Height = 400;
                await SettleForm();
                var messages = FormSection(window, "form-message");
                messages.ScrollToEnd();
                await SettleForm();
                Assert.True(messages.Offset.Y > 0);
                second.Title = "Zkouška";
                second.IntervalMonths = "0";
                SendChord(window, PhysicalKey.S, RawInputModifiers.Control);
                await SettleForm();
                Assert.Equal(0, messages.Offset.Y);
                var months = window.FindControl<TextBox>("BundleMaintenanceIntervalMonthsBox")!;
                Assert.True(months.IsFocused);
                AssertInViewport(months, window);
                AssertInViewport(list, window);
                Assert.True(list.Bounds.Height >= 32, $"List height: {list.Bounds.Height}");
                AssertInViewport(cancel, window);
                AssertInViewport(window.FindControl<Button>("ApplyBundleButton")!, window);
                Assert.Equal(0, store.SaveCalls);
                second.IntervalMonths = "6";
                store.WriteBarrier = barrier;
                SendChord(window, PhysicalKey.S, RawInputModifiers.Control);
                var write = draft.SaveCommand.ExecutionTask!;
                Assert.False(Assert.IsAssignableFrom<Control>(window.Content).IsEnabled);
                SendChord(window, PhysicalKey.S, RawInputModifiers.Control);
                SendChord(window, PhysicalKey.Escape, RawInputModifiers.None);
                window.Close();
                Assert.True(window.IsVisible);
                Assert.Equal(1, store.SaveCalls);
                barrier.SetException(new DataStoreFullException(new IOException("internal file path")));
                await write.WaitAsync(TimeSpan.FromSeconds(5));
                await SettleForm();
                Assert.True(months.IsFocused);
                var error = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(),
                    t => AutomationProperties.GetAutomationId(t) == "BundleStatusText");
                Assert.Equal(draft.ErrorMessage, AutomationProperties.GetName(error));
                Assert.Contains(DesktopLocalization.GetString("Error.Detail.DiskFull"), draft.ErrorMessage);
                Assert.DoesNotContain("internal file path", draft.ErrorMessage);
                Assert.Empty(store.CurrentDataSet.MaintenancePlans);
                Assert.Same(second, draft.SelectedItem);
                Assert.Equal(2, draft.Items.Count(i => i.IsSelected));
                store.WriteBarrier = null;
                SendChord(window, PhysicalKey.S, RawInputModifiers.Control);
                Assert.True(await closed.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.Equal(2, store.SaveCalls);
                Assert.Equal(2, store.CurrentDataSet.MaintenancePlans.Count);
                var saved = Assert.Single(store.CurrentDataSet.MaintenancePlans, p => p.Title == "Zkouška");
                Assert.Equal("6", saved.IntervalMonths);
                Assert.Equal("Poznámka", saved.Note);
                Assert.Empty(store.CurrentDataSet.Records);
                Assert.Empty(store.CurrentDataSet.Reminders);
            }
            finally
            {
                barrier.TrySetResult();
                if (window.IsVisible) window.Close();
            }
        });
}
