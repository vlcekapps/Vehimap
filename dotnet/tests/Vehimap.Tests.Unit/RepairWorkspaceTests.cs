// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Vehimap.Application.Models;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    private static VehicleRepair WaitingForRepair(string id = "r1") =>
        new(id, "veh_1", "Závada topení", "Zjištěno na cestě", "29.02.2028", "12.03.2028", 7,
            VehicleRepair.Waiting, "", "", []);

    [Theory]
    [InlineData("cs-CZ", "28.2.2028", "29.2.2028", "provedeno", "Kč", "161 km")]
    [InlineData("en-US", "2/28/2028", "2/29/2028", "completed on", "$", "100 mi")]
    public async Task Repair_workspace_links_only_eligible_history_and_keeps_corrections_in_sync(
        string language, string earlyDate, string firstDay, string completion, string currency, string distance)
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        var store = new SqliteVehimapDataStore();
        var data = BuildBaseDataSet();
        if (language == "en-US") ConfigureUnits(data, "mi", "us_gal");
        else ConfigureNumberFormatAndUnits(data, language, "none", "comma", "km", "l");
        data.Settings.SetValue("app", "currency", language == "en-US" ? "USD" : "CZK");
        data.Vehicles.Add(data.Vehicles[0] with { Id = "veh_2", Name = "Druhé auto" });
        data.Repairs.Add(WaitingForRepair());
        data.Repairs.Add(WaitingForRepair("r2"));
        var entry = new VehicleHistoryEntry("h1", "veh_1", "01.03.2028", "Servis", "161", "2500.5", "Odvzdušnění");
        data.HistoryEntries.AddRange([entry, entry with { Id = "h2", Note = "Čidlo" },
            entry with { Id = "old", EventDate = "28.02.2028" }, entry with { Id = "other", VehicleId = "veh_2" }]);
        await store.SaveAsync(root, data);
        var shell = CreateViewModel(root, store);
        shell.SelectedVehicle = shell.Vehicles.Single(v => v.Id == "veh_1");
        var model = shell.BuildRepairsModel()!;
        model.Refresh("r1");
        var editor = Assert.IsType<RepairEditorViewModel>(model.CreateEditor(RepairAction.Complete));
        Assert.Equal(["", "h1", "h2"], editor.HistoryOptions.Select(item => item.Value).Order());
        Assert.Equal(3, editor.HistoryOptions.Select(item => item.Label).Distinct().Count());
        editor.SelectedHistory = editor.HistoryOptions.Single(item => item.Value == "h2");
        Assert.Contains("Čidlo", editor.LinkedHistoryDetail);
        Assert.Contains(currency, editor.SelectedHistory.Label);
        Assert.Contains(distance, editor.SelectedHistory.Label);
        Assert.False(editor.HasReason);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.False(editor.IsEditing);
        model.Refresh(editor.SavedRepairId);
        Assert.Contains(completion, model.SelectedItem!.AccessibleLabel);
        Assert.Contains(new AppDateFormatService().FormatDate(new DateOnly(2028, 3, 1), shell.CurrentCulturePreferences), model.SelectedItem.AccessibleLabel);
        Assert.Contains(currency, model.SelectedDetail);
        Assert.Contains(distance, model.SelectedDetail);
        var saved = await store.LoadAsync(root);
        Assert.Equal(4, saved.HistoryEntries.Count);
        Assert.Equal("h2", saved.Repairs.Single(r => r.Id == "r1").HistoryEntryId);
        model.Refresh("r2");
        Assert.DoesNotContain(model.CreateEditor(RepairAction.Complete)!.HistoryOptions, option => option.Value == "h2");

        var history = shell.HistoryWorkspace;
        history.SelectedHistory = history.SelectedVehicleHistory.Single(h => h.Id == "h2");
        shell.EditSelectedHistoryCommand.Execute(null);
        history.HistoryEditorDate = earlyDate;
        history.HistoryEditorType = "Výměna čidla";
        var targets = new List<DesktopFocusTarget>();
        shell.FocusRequested += targets.Add;
        await shell.SaveHistoryCommand.ExecuteAsync(null);
        Assert.True(history.IsEditingHistory);
        Assert.Equal(DesktopFocusTarget.HistoryEditorDate, targets.Last());
        Assert.Contains("Závada topení", history.HistoryEditorStatus);
        Assert.Equal("Servis", (await store.LoadAsync(root)).Repairs.Single(r => r.Id == "r1").Resolution);
        history.HistoryEditorDate = firstDay;
        await shell.SaveHistoryCommand.ExecuteAsync(null);
        Assert.False(history.IsEditingHistory);
        saved = await store.LoadAsync(root);
        var corrected = saved.HistoryEntries.Single(h => h.Id == "h2");
        Assert.Equal("29.02.2028", corrected.EventDate);
        Assert.Equal("Výměna čidla", corrected.EventType);
        Assert.Equal(corrected.EventType, saved.Repairs.Single(r => r.Id == "r1").Resolution);
        Assert.Equal(entry, saved.HistoryEntries.Single(h => h.Id == "h1"));
        model.Refresh("r1");
        Assert.Contains(corrected.EventType, model.SelectedDetail);
    }

    [Fact]
    public async Task Repair_workspace_delayed_navigation_and_save_cannot_target_another_vehicle()
    {
        var data = BuildBaseDataSet();
        data.Vehicles.Add(data.Vehicles[0] with { Id = "veh_2", Name = "Druhé auto" });
        data.Repairs.Add(WaitingForRepair());
        data.Repairs.Add(WaitingForRepair("r2") with { VehicleId = "veh_2" });
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var shell = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        shell.SelectedVehicle = shell.Vehicles.Single(v => v.Id == "veh_1");
        var draft = shell.BuildRepairsModel("r1")!.CreateEditor(RepairAction.CannotRepair)!;
        shell.SelectedVehicle = shell.Vehicles.Single(v => v.Id == "veh_2");
        Assert.Null(shell.BuildRepairsModel("r1"));
        Assert.Contains("už není dostupná", shell.ShellStatus);
        Assert.Equal("r2", shell.BuildRepairsModel()!.SelectedItem!.Id);
        draft.Reason = "Není díl";
        await draft.SaveCommand.ExecuteAsync(null);
        Assert.True(draft.IsEditing);
        Assert.Equal(0, store.SaveCalls);
        Assert.All(store.CurrentDataSet.Repairs, r => Assert.Equal(VehicleRepair.Waiting, r.State));
    }

    [Fact]
    public async Task Repair_workspace_does_not_repeat_a_committed_save_when_refresh_fails()
    {
        var data = BuildBaseDataSet();
        data.Repairs.Add(WaitingForRepair());
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var shell = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        var model = shell.BuildRepairsModel()!;
        var editor = model.CreateEditor(RepairAction.Complete)!;
        editor.CompletedDate = "1.3.2028";
        editor.Reason = "Výměna čidla";
        editor.Cost = "125,50";
        shell.BackgroundRefreshRequested += () => throw new IOException("internal details");
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.False(editor.IsEditing);
        Assert.Equal("r1", editor.SavedRepairId);
        Assert.Contains("Změny jsou uložené", editor.SaveWarning);
        Assert.Equal(shell.ShellStatus, editor.SaveWarning);
        Assert.DoesNotContain("internal details", editor.SaveWarning);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, store.SaveCalls);
        Assert.Equal("125.5", Assert.Single(store.CurrentDataSet.HistoryEntries).Cost);
        model.Refresh();
        Assert.False(model.CanChange);
        Assert.Contains("Výměna čidla", model.SelectedDetail);
    }

    [Fact]
    public async Task Repair_workspace_rolls_back_both_sides_of_a_failed_history_edit()
    {
        var data = BuildBaseDataSet();
        data.Repairs.Add(WaitingForRepair() with { State = VehicleRepair.Repaired, HistoryEntryId = "h", Resolution = "Starší popis" });
        data.HistoryEntries.Add(new VehicleHistoryEntry("h", "veh_1", "01.03.2028", "Servis", "", "", ""));
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var shell = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        var model = shell.BuildRepairsModel()!;
        Assert.Contains("Servis", model.SelectedDetail);
        Assert.DoesNotContain("Starší popis", model.SelectedDetail);
        shell.EditSelectedHistoryCommand.Execute(null);
        shell.HistoryWorkspace.HistoryEditorType = "Oprava topení";
        store.SaveException = new IOException();
        await shell.SaveHistoryCommand.ExecuteAsync(null);
        Assert.True(shell.HistoryWorkspace.IsEditingHistory);
        model.Refresh();
        Assert.Contains("Servis", model.SelectedDetail);
        Assert.Equal("Starší popis", model.SelectedItem!.Repair.Resolution);
        store.SaveException = null;
        await shell.SaveHistoryCommand.ExecuteAsync(null);
        Assert.Equal("Oprava topení", Assert.Single(store.CurrentDataSet.Repairs).Resolution);
        Assert.Equal("Oprava topení", Assert.Single(store.CurrentDataSet.HistoryEntries).EventType);
    }

    [Fact]
    public Task Repair_workspace_completion_preview_replaces_inapplicable_fields_and_preserves_draft() =>
        WithFormOwner(async owner =>
        {
            var data = BuildBaseDataSet();
            data.Repairs.Add(WaitingForRepair());
            data.HistoryEntries.Add(new VehicleHistoryEntry("h", "veh_1", "01.03.2028", "Kontrola", "", "1000", "První servis"));
            var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
            var shell = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
            var model = shell.BuildRepairsModel()!.CreateEditor(RepairAction.Complete)!;
            var window = new RepairEditorWindow(model) { Width = 370, Height = 350 };
            var result = window.ShowDialog<bool>(owner);
            await SettleForm();
            var history = window.FindControl<ComboBox>("RepairHistoryBox")!;
            var reason = window.FindControl<TextBox>("RepairReasonBox")!;
            var cost = window.FindControl<TextBox>("RepairCostBox")!;
            var preview = window.FindControl<TextBox>("RepairHistoryPreviewBox")!;
            Assert.True(history.IsFocused);
            Assert.Contains("Závada topení", AutomationProperties.GetHelpText(history));
            Assert.True(reason.IsEffectivelyVisible && cost.IsEffectivelyVisible);
            Assert.Contains("CZK", AutomationProperties.GetName(cost));
            model.Reason = "Rozepsaná práce";
            history.SelectedIndex = 1;
            await SettleForm();
            Assert.False(reason.IsEffectivelyVisible || cost.IsEffectivelyVisible);
            Assert.True(preview.IsReadOnly && preview.IsEffectivelyVisible);
            Assert.Contains("První servis", preview.Text);
            SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
            await SettleForm();
            Assert.True(preview.IsFocused);
            SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
            await SettleForm();
            Assert.True(history.IsFocused);
            history.SelectedIndex = 0;
            await SettleForm();
            Assert.False(preview.IsEffectivelyVisible);
            Assert.Equal("Rozepsaná práce", reason.Text);
            history.SelectedIndex = 1;
            await SettleForm();
            SendChord(window, PhysicalKey.S, RawInputModifiers.Control);
            Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(4)));
            Assert.Equal("Kontrola", Assert.Single(store.CurrentDataSet.Repairs).Resolution);
            Assert.Single(store.CurrentDataSet.HistoryEntries);
        });

    [Fact]
    public Task Repair_workspace_reschedule_rejects_equivalent_dates_and_keeps_reason_for_retry() =>
        WithFormOwner(async owner =>
        {
            var data = BuildBaseDataSet();
            data.Repairs.Add(WaitingForRepair());
            var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
            var shell = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
            var workspace = shell.BuildRepairsModel()!;
            var edit = workspace.CreateEditor(RepairAction.Edit)!;
            Assert.False(edit.HasReason);
            edit.PlannedDate = "";
            Assert.True(edit.HasReason);
            edit.Reason = "Díl zatím není";
            edit.PlannedDate = "12.3.2028";
            Assert.True(edit.HasReason);
            await edit.SaveCommand.ExecuteAsync(null);
            Assert.Equal(0, store.SaveCalls);
            edit.CancelCommand.Execute(null);

            var model = workspace.CreateEditor(RepairAction.Reschedule)!;
            var dialog = new RepairEditorWindow(model);
            var result = dialog.ShowDialog<bool>(owner);
            await SettleForm();
            var date = dialog.FindControl<TextBox>("RepairPlannedDateBox")!;
            Assert.Contains("Nový termín", AutomationProperties.GetName(date));
            model.PlannedDate = "12.3.2028";
            model.Reason = "Díl zatím není";
            Assert.True(dialog.FindControl<TextBox>("RepairReasonBox")!.Focus());
            SendChord(dialog, PhysicalKey.S, RawInputModifiers.Control);
            await SettleForm();
            Assert.Contains("nezměnil", model.Status);
            Assert.True(date.IsFocused);
            Assert.Equal(0, store.SaveCalls);
            model.PlannedDate = "13.3.2028";
            SendChord(dialog, PhysicalKey.S, RawInputModifiers.Control);
            Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(4)));
            var change = Assert.Single(Assert.Single(store.CurrentDataSet.Repairs).ScheduleChanges);
            Assert.Equal("13.03.2028", change.NewDate);
            Assert.Equal("Díl zatím není", change.Reason);
        });

    [Fact]
    public async Task Repair_workspace_preserves_failed_inputs_navigates_from_audit_and_never_notifies()
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        Directory.CreateDirectory(root.DataPath);
        var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
        var shell = CreateViewModel(root, store);
        var baseline = shell.BuildBackgroundSnapshot();
        var model = shell.BuildRepairsModel()!;
        Assert.False(model.CanChange);
        var create = model.CreateEditor(RepairAction.Create)!;
        create.RepairTitle = "Závada topení"; create.ReportedDate = "1.9.2026";
        store.SaveException = new IOException("Test failure");
        await create.SaveCommand.ExecuteAsync(null);
        Assert.True(create.IsEditing); Assert.NotEmpty(create.Status); Assert.Empty(store.CurrentDataSet.Repairs);
        store.SaveException = null;
        await create.SaveCommand.ExecuteAsync(null);
        Assert.False(create.IsEditing);
        model.Refresh(create.SavedRepairId);
        Assert.Equal("Závada topení", Assert.Single(model.Items).Repair.Title);
        var snapshot = shell.BuildBackgroundSnapshot();
        Assert.Equal(baseline.NotificationKey, snapshot.NotificationKey);
        Assert.Equal(baseline.NotificationMessage, snapshot.NotificationMessage);
        string? requested = null;
        shell.RepairsRequested += id => requested = id;
        var audit = shell.AuditWorkspace.AuditItems.Single(i => i.EntityKind == ApplicationEntityKinds.Repair);
        Assert.True(await shell.OpenAuditItemAsync(audit));
        Assert.Equal(create.SavedRepairId, requested);
        var complete = model.CreateEditor(RepairAction.Complete)!;
        shell.IsRepairsWindowOpen = true;
        Assert.False(shell.CanUseVehicleList);
        complete.CompletedDate = "2.9.2026"; complete.Reason = "Oprava topení"; complete.Cost = "125,50";
        await complete.SaveCommand.ExecuteAsync(null);
        Assert.False(complete.IsEditing);
        shell.IsRepairsWindowOpen = false;
        Assert.True(shell.CanUseVehicleList);
        Assert.True(shell.RecordUnplannedRepairCommand.CanExecute(null));
        model.Refresh(complete.SavedRepairId);
        Assert.False(model.CanChange);
        Assert.Null(model.CreateEditor(RepairAction.Complete));
        var repair = Assert.Single(store.CurrentDataSet.Repairs);
        var history = Assert.Single(store.CurrentDataSet.HistoryEntries);
        Assert.Equal(history.Id, repair.HistoryEntryId);
        shell.HistoryWorkspace.SelectedHistory = shell.HistoryWorkspace.SelectedVehicleHistory.Single(h => h.Id == history.Id);
        await shell.DeleteSelectedHistoryCommand.ExecuteAsync(null);
        Assert.Single(store.CurrentDataSet.HistoryEntries);
    }
}
