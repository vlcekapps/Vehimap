// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Desktop.Localization;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData("cs-CZ", 1, "1 záznam o závadě")]
    [InlineData("cs-CZ", 2, "2 záznamy o závadách")]
    [InlineData("cs-CZ", 5, "5 záznamů o závadách")]
    [InlineData("en-US", 1, "1 fault record")]
    [InlineData("en-US", 2, "2 fault records")]
    public async Task DeletionSafety_vehicle_prompt_counts_only_its_faults_including_closed_ones(
        string language, int count, string label)
    {
        var root = new VehimapDataRoot(_tempRoot, _tempRoot, true);
        var store = new SqliteVehimapDataStore();
        var data = BuildBaseDataSet();
        data.Settings.SetValue("app", "language", language);
        data.Vehicles.Add(data.Vehicles[0] with { Id = "veh_2", Plate = "2BC2222" });
        var repair = new VehicleRepair("other", "veh_2", "Brakes", "", "2026-03-20", "", 0,
            VehicleRepair.Waiting, "", "", []);
        data.Repairs.Add(repair);
        for (var i = 0; i < count; i++)
            data.Repairs.Add(repair with { Id = $"fault_{i}", VehicleId = "veh_1",
                State = i == 0 ? VehicleRepair.Unrepairable : VehicleRepair.Waiting });
        await store.SaveAsync(root, data);

        var vm = CreateViewModel(root, store);
        vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_1");
        string? prompt = null;
        vm.ConfirmVehicleDeleteHandler = message => { prompt = message; return Task.FromResult(false); };
        await vm.DeleteSelectedVehicleCommand.ExecuteAsync(null);
        Assert.Contains(label, prompt);
        Assert.Contains("Škoda 120L", prompt);
        Assert.Contains("1AB2345", prompt);
        Assert.DoesNotContain("2BC2222", prompt);
        Assert.Equal(count + 1, (await store.LoadAsync(root)).Repairs.Count);

        vm.ConfirmVehicleDeleteHandler = _ => Task.FromResult(true);
        await vm.DeleteSelectedVehicleCommand.ExecuteAsync(null);
        var saved = await store.LoadAsync(root);
        Assert.Equal("veh_2", Assert.Single(saved.Vehicles).Id);
        Assert.Equal("other", Assert.Single(saved.Repairs).Id);
    }

    [Fact]
    public async Task DeletionSafety_stale_document_from_another_vehicle_never_reaches_confirmation()
    {
        var data = BuildBaseDataSet();
        data.Vehicles.Add(data.Vehicles[0] with { Id = "veh_2" });
        data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Policy", "", "", "", "",
            VehicleRecordAttachmentMode.External, "", ""));
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_1");
        var first = Assert.Single(vm.RecordWorkspace.VisibleRecordItems);
        vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_2");
        vm.RecordWorkspace.SelectedRecord = first;
        vm.ConfirmEntryDeleteHandler = _ => throw new InvalidOperationException("Stale target was offered");
        await vm.DeleteSelectedRecordCommand.ExecuteAsync(null);
        vm.EditSelectedRecordCommand.Execute(null);
        Assert.False(vm.RecordWorkspace.IsEditingRecord);
        Assert.Equal(0, store.SaveCalls);
        Assert.Single(store.CurrentDataSet.Records);
        Assert.Equal(DesktopLocalization.GetString("EntryDelete.SelectionChanged"), vm.ShellStatus);
    }

    [Fact]
    public async Task MutationSafety_completion_and_template_previews_are_bound_to_the_original_target()
    {
        var data = BuildBaseDataSet();
        data.Vehicles.Add(data.Vehicles[0] with { Id = "veh_2" });
        data.MaintenancePlans.Add(new MaintenancePlan("oil", "veh_1", "Oil", "5000", "", "", "1000", true, ""));
        data.MaintenancePlans.Add(data.MaintenancePlans[0] with { Id = "oil2", VehicleId = "veh_2" });
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_1");
        var bundle = vm.VehicleDetailWorkspace.BuildVehicleStarterBundlePreview();
        var templates = vm.MaintenanceWorkspace.BuildMaintenanceTemplatePreview();
        Assert.NotEmpty(templates.Items);
        var bundleDraft = vm.VehicleDetailWorkspace.BuildBundleDialog(bundle, () => true);
        var templateDraft = vm.MaintenanceWorkspace.BuildTemplateDialog(templates, () => true);
        var dialog = vm.MaintenanceWorkspace.BuildMaintenanceCompletionDialogViewModel()!;
        dialog.CompletedOdometer = "1100";
        dialog.AddHistory = true;
        Assert.True(dialog.TryBuildResult(out var result));
        vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_2");
        Assert.Equal(DesktopLocalization.GetString("MaintenanceCompletion.Status.PlanChanged"),
            await vm.MaintenanceWorkspace.ApplyMaintenanceCompletionAsync(result!));
        var warning = DesktopLocalization.GetString("VehicleStarterBundle.Status.VehicleChanged");
        await bundleDraft.SaveCommand.ExecuteAsync(null);
        await templateDraft.SaveCommand.ExecuteAsync(null);
        Assert.Equal(warning, bundleDraft.ErrorMessage);
        Assert.Equal(warning, templateDraft.ErrorMessage);
        Assert.Equal(0, store.SaveCalls);
        Assert.Empty(store.CurrentDataSet.HistoryEntries);

        vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_1");
        await vm.MaintenanceWorkspace.ApplyMaintenanceCompletionAsync(result!);
        Assert.Equal(1, store.SaveCalls);
        Assert.Equal("veh_1", Assert.Single(store.CurrentDataSet.HistoryEntries).VehicleId);
        Assert.Equal(DesktopLocalization.GetString("MaintenanceCompletion.Status.PlanChanged"),
            await vm.MaintenanceWorkspace.ApplyMaintenanceCompletionAsync(result!));
        Assert.Equal(1, store.SaveCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MutationSafety_failed_preference_does_not_restore_a_stale_fleet_or_drop_the_next_filter(bool cancel)
    {
        var data = BuildBaseDataSet();
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new MutableStubLegacyDataStore(data) { WriteBarrier = barrier };
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        vm.HideInactiveVehicles = true;
        Assert.Equal(1, store.SaveCalls);
        vm.ConfirmVehicleDeleteHandler = _ => Task.FromResult(true);
        await vm.DeleteSelectedVehicleCommand.ExecuteAsync(null);
        Assert.Equal(1, store.SaveCalls);
        Assert.Single(data.Vehicles);
        // Model another session update while the settings write is waiting.
        data.Vehicles[0] = data.Vehicles[0] with { Name = "Updated" };
        var firstWrite = vm.PendingPreferenceSave;
        vm.HideInactiveVehicles = false;
        Assert.Equal(1, store.SaveCalls);
        store.WriteBarrier = null;
        if (cancel) barrier.SetCanceled();
        else barrier.SetException(new IOException("private details"));
        await firstWrite.WaitAsync(TimeSpan.FromSeconds(5));
        await vm.PendingPreferenceSave.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.DoesNotContain("private details", vm.ShellStatus);
        Assert.Equal(2, store.SaveCalls);
        Assert.Equal("Updated", Assert.Single(store.CurrentDataSet.Vehicles).Name);
        Assert.Equal("0", store.CurrentDataSet.Settings.GetValue("app", "hide_inactive_vehicles"));
    }
}
