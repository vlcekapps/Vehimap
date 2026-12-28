// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData("cs-CZ", "Databáze se od načtení změnila")]
    [InlineData("en-US", "The database has changed")]
    public async Task Stale_vehicle_editor_keeps_input_and_does_not_overwrite_newer_settings(string language, string message)
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        var store = new SqliteVehimapDataStore();
        var data = BuildBaseDataSet();
        data.Settings.SetValue("app", "language", language);
        await store.SaveAsync(root, data);
        var vm = CreateViewModel(root, store);
        vm.EditSelectedVehicleCommand.Execute(null);
        vm.VehicleDetailWorkspace.VehicleEditorName = "Unsaved";
        var other = await new SqliteVehimapDataStore().LoadAsync(root);
        other.Settings.SetValue("app", "distance_unit", "mi");
        other.Settings.SetValue("app", "custom", "Changed");
        await store.SaveAsync(root, other);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await vm.SaveVehicleCommand.ExecuteAsync(null);
            Assert.True(vm.VehicleDetailWorkspace.IsEditingVehicle);
            Assert.Equal("Unsaved", vm.VehicleDetailWorkspace.VehicleEditorName);
            Assert.Contains(message, vm.VehicleDetailWorkspace.VehicleEditorStatus);
            Assert.Contains(message, vm.ShellStatus);
            var persisted = await store.LoadAsync(root);
            Assert.Equal("Milena", Assert.Single(persisted.Vehicles).Name);
            Assert.Equal("Changed", persisted.Settings.GetValue("app", "custom"));
        }
    }

    [Fact]
    public async Task Deleting_a_vehicle_only_removes_its_unshared_managed_files()
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        var folder = Directory.CreateDirectory(Path.Combine(root.DataPath, "attachments", "veh_1")).FullName;
        var data = BuildBaseDataSet();
        data.Vehicles.Add(data.Vehicles.Single() with { Id = "veh_2", Name = "Other" });
        foreach (var name in new[] { "only", "shared", "external", "unrelated" })
        {
            var path = Path.Combine(folder, name);
            await File.WriteAllTextAsync(path, name);
            if (name == "unrelated") continue;
            var record = new VehicleRecord(name, "veh_1", "Doklad", name, "", "", "", "",
                VehicleRecordAttachmentMode.Managed, $"attachments/veh_1/{name}", "");
            data.Records.Add(record);
            if (name == "shared")
                data.Records.Add(record with { Id = "second", VehicleId = "veh_2" });
            if (name == "external")
                data.Records.Add(record with { Id = "link", VehicleId = "veh_2", AttachmentMode = VehicleRecordAttachmentMode.External, FilePath = path });
        }

        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(root, store);
        vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_1");
        vm.ConfirmVehicleDeleteHandler = _ => Task.FromResult(true);
        await vm.DeleteSelectedVehicleCommand.ExecuteAsync(null);

        Assert.Equal("veh_2", Assert.Single(store.CurrentDataSet.Vehicles).Id);
        Assert.False(File.Exists(Path.Combine(folder, "only")));
        foreach (var name in new[] { "shared", "external", "unrelated" })
            Assert.Equal(name, await File.ReadAllTextAsync(Path.Combine(folder, name)));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Replacing_a_same_name_attachment_never_overwrites_the_original_before_commit(bool shared, bool cancelled)
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        var folder = Directory.CreateDirectory(Path.Combine(root.DataPath, "attachments", "veh_1")).FullName;
        var original = Path.Combine(folder, "policy.pdf");
        var replacement = Path.Combine(_tempRoot, "policy.pdf");
        await File.WriteAllTextAsync(original, "original");
        await File.WriteAllTextAsync(replacement, "replacement");
        var data = BuildBaseDataSet();
        var record = new VehicleRecord("doc", "veh_1", "Doklad", "Policy", "", "", "", "",
            VehicleRecordAttachmentMode.Managed, "attachments/veh_1/policy.pdf", "");
        data.Records.Add(record);
        if (shared) data.Records.Add(record with { Id = "other", Title = "Shared" });
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true)
        {
            SaveException = cancelled ? new OperationCanceledException() : new IOException("injected failure")
        };
        var vm = CreateViewModel(root, store);
        vm.EditSelectedRecordCommand.Execute(null);
        vm.RecordWorkspace.ConfirmAttachmentReplacement = _ => Task.FromResult(true);
        vm.RecordWorkspace.RecordEditorPathInput = replacement;
        await vm.SaveRecordCommand.ExecuteAsync(null);

        Assert.True(vm.RecordWorkspace.IsEditingRecord);
        Assert.Equal("original", await File.ReadAllTextAsync(original));
        Assert.Single(Directory.GetFiles(folder));
        Assert.All(store.CurrentDataSet.Records, r => Assert.Equal(record.FilePath, r.FilePath));
        Assert.Equal(replacement, vm.RecordWorkspace.RecordEditorPathInput);
        store.SaveException = null;
        await vm.SaveRecordCommand.ExecuteAsync(null);
        var updated = Assert.Single(store.CurrentDataSet.Records, r => r.FilePath != record.FilePath);
        Assert.False(vm.RecordWorkspace.IsEditingRecord);
        Assert.Equal("replacement", await File.ReadAllTextAsync(Path.Combine(root.DataPath, updated.FilePath)));
        Assert.Equal("replacement", await File.ReadAllTextAsync(replacement));
        Assert.Equal(shared, File.Exists(original));
        if (shared) Assert.Equal("original", await File.ReadAllTextAsync(original));
    }

    [Fact]
    public async Task Switching_to_external_path_rejects_the_managed_tree_and_keeps_the_file_backed_up()
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        var folder = Directory.CreateDirectory(Path.Combine(root.DataPath, "attachments", "veh_1")).FullName;
        var path = Path.Combine(folder, "policy.pdf");
        await File.WriteAllTextAsync(path, "original");
        var data = BuildBaseDataSet();
        data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Policy", "", "", "", "",
            VehicleRecordAttachmentMode.Managed, "attachments/veh_1/policy.pdf", ""));
        var store = new SqliteVehimapDataStore();
        await store.SaveAsync(root, data);
        var vm = CreateViewModel(root, store);
        vm.EditSelectedRecordCommand.Execute(null);
        vm.RecordWorkspace.SelectedRecordEditorAttachmentMode = VehicleRecordAttachmentMode.External;
        Assert.Empty(vm.RecordWorkspace.RecordEditorPathInput);
        vm.RecordWorkspace.RecordEditorPathInput = path;
        vm.RecordWorkspace.ConfirmAttachmentReplacement = _ => Task.FromResult(true);
        await vm.SaveRecordCommand.ExecuteAsync(null);
        var persisted = await store.LoadAsync(root);
        var saved = Assert.Single(persisted.Records);
        Assert.Equal(VehicleRecordAttachmentMode.Managed, saved.AttachmentMode);
        Assert.Equal("attachments/veh_1/policy.pdf", saved.FilePath);
        Assert.Contains("mimo složku", vm.RecordWorkspace.RecordEditorStatus);
        Assert.Equal("original", await File.ReadAllTextAsync(path));
        var backup = new SqliteBackupService();
        var destination = Path.Combine(_tempRoot, "backup.vehimapbak");
        await backup.ExportAsync(destination, root, persisted);
        var restored = await backup.ImportAsync(destination);
        Assert.Equal(saved, Assert.Single(restored.Data.Records));
        var included = Assert.Single(restored.Attachments);
        Assert.Equal(saved.FilePath, included.RelativePath);
        Assert.Equal("original"u8.ToArray(), included.Content);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Committed_vehicle_hidden_by_filters_is_selected_without_another_save(bool anotherVisible)
    {
        var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
        var data = BuildBaseDataSet();
        data.Settings.SetValue("app", "vehicle_category_filter", "Osobní vozidla");
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(root, store);
        vm.VehicleSearchText = anotherVisible ? "Milena" : "no match";
        vm.CreateVehicleCommand.Execute(null);
        vm.VehicleDetailWorkspace.VehicleEditorName = "Transit";
        vm.VehicleDetailWorkspace.VehicleEditorMakeModel = "Test model";
        vm.VehicleDetailWorkspace.VehicleEditorCategory = "Autobusy";
        vm.VehicleDetailWorkspace.VehicleEditorNextTk = "1.1.2030";
        await vm.SaveVehicleCommand.ExecuteAsync(null);
        Assert.False(vm.VehicleDetailWorkspace.IsEditingVehicle);
        Assert.Equal(1, store.SaveCalls);
        var saved = Assert.Single(store.CurrentDataSet.Vehicles, v => v.Name == "Transit");
        Assert.Equal(saved.Id, vm.SelectedVehicle?.Id);
        Assert.True(vm.TryConsumePendingVehicleStarterBundleOffer(saved.Id));
        Assert.Empty(vm.VehicleSearchText);
        Assert.Equal("Osobní vozidla", store.CurrentDataSet.Settings.GetValue("app", "vehicle_category_filter", ""));
        Assert.Contains("dočasně", vm.ShellStatus);
    }

    [Fact]
    public async Task Existing_entries_announce_updates_not_new_items_after_the_vehicle_list_refreshes()
    {
        var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
        var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
        var vm = CreateViewModel(root, store);
        vm.CreateHistoryCommand.Execute(null);
        vm.HistoryWorkspace.HistoryEditorDate = "2.9.2026";
        vm.HistoryWorkspace.HistoryEditorType = "Service";
        await vm.SaveHistoryCommand.ExecuteAsync(null);
        vm.EditSelectedHistoryCommand.Execute(null);
        await vm.SaveHistoryCommand.ExecuteAsync(null);
        Assert.Equal("Historický záznam byl upraven.", vm.HistoryWorkspace.HistoryEditorStatus);
        vm.CreateFuelCommand.Execute(null);
        vm.FuelWorkspace.FuelEditorDate = "2.9.2026";
        vm.FuelWorkspace.FuelEditorOdometer = "1000";
        vm.FuelWorkspace.FuelEditorVolume = "3,12";
        vm.FuelWorkspace.FuelEditorTotalCost = "125";
        await vm.SaveFuelCommand.ExecuteAsync(null);
        vm.EditSelectedFuelCommand.Execute(null);
        await vm.SaveFuelCommand.ExecuteAsync(null);
        Assert.Equal("Tankování bylo upraveno.", vm.FuelWorkspace.FuelEditorStatus);
        vm.CreateMaintenanceCommand.Execute(null);
        vm.MaintenanceWorkspace.MaintenanceEditorTitle = "Service";
        vm.MaintenanceWorkspace.MaintenanceEditorIntervalDistance = "1000";
        vm.MaintenanceWorkspace.MaintenanceEditorLastServiceDate = "2.9.2026";
        vm.MaintenanceWorkspace.MaintenanceEditorLastServiceOdometer = "100";
        await vm.SaveMaintenanceCommand.ExecuteAsync(null);
        vm.EditSelectedMaintenanceCommand.Execute(null);
        await vm.SaveMaintenanceCommand.ExecuteAsync(null);
        Assert.Equal("Servisní plán byl upraven.", vm.MaintenanceWorkspace.MaintenanceEditorStatus);
        Assert.Single(store.CurrentDataSet.HistoryEntries);
        Assert.Single(store.CurrentDataSet.FuelEntries);
        Assert.Single(store.CurrentDataSet.MaintenancePlans);
    }
}
