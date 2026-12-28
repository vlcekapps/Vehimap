// SPDX-License-Identifier: GPL-3.0-or-later
using CommunityToolkit.Mvvm.Input;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.ViewModels;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData("history", DesktopFocusTarget.HistoryList)]
    [InlineData("fuel", DesktopFocusTarget.FuelList)]
    [InlineData("reminder", DesktopFocusTarget.ReminderList)]
    [InlineData("maintenance", DesktopFocusTarget.MaintenanceList)]
    [InlineData("record", DesktopFocusTarget.RecordList)]
    public async Task EntryDelete_requires_explicit_consent_and_restores_focus(string kind, DesktopFocusTarget focus)
    {
        var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
        var data = BuildBaseDataSet();
        const string relativePath = "attachments/veh_1/policy.pdf";
        var file = Path.Combine(root.DataPath, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "test");
        data.HistoryEntries.Add(new VehicleHistoryEntry("h", "veh_1", "15.10.2026", "Servis", "161", "2500", "Test"));
        data.FuelEntries.Add(new FuelEntry("f", "veh_1", "15.10.2026", "161", "22", "800", true, "Benzin", ""));
        data.Reminders.Add(new VehicleReminder("r", "veh_1", "Servis", "15.10.2026", "14", "", ""));
        data.MaintenancePlans.Add(new MaintenancePlan("m", "veh_1", "Olej", "5000", "", "", "161", true, ""));
        data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Pojistka", "", "", "", "",
            VehicleRecordAttachmentMode.Managed, relativePath, ""));
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(root, store);
        IAsyncRelayCommand command = kind switch
        {
            "history" => vm.DeleteSelectedHistoryCommand,
            "fuel" => vm.DeleteSelectedFuelCommand,
            "reminder" => vm.DeleteSelectedReminderCommand,
            "maintenance" => vm.DeleteSelectedMaintenanceCommand,
            "record" => vm.DeleteSelectedRecordCommand,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var targets = new List<DesktopFocusTarget>();
        vm.FocusRequested += targets.Add;
        Assert.True(command.CanExecute(null));
        await command.ExecuteAsync(null);
        Assert.Equal(0, store.SaveCalls);

        var messages = new List<string>();
        vm.ConfirmEntryDeleteHandler = message =>
        {
            messages.Add(message);
            return Task.FromResult(false);
        };
        await command.ExecuteAsync(null);
        var prompt = Assert.Single(messages);
        Assert.Contains("Milena", prompt);
        Assert.Contains("Škoda 120L", prompt);
        Assert.Contains("1AB2345", prompt);
        if (kind == "record")
        {
            Assert.Contains("Pojistka", prompt);
            Assert.Contains("spravovanou kopii", prompt);
        }
        Assert.Equal(focus, targets.Last());
        Assert.Equal(0, store.SaveCalls);
        Assert.True(File.Exists(file));

        vm.ConfirmEntryDeleteHandler = _ => Task.FromResult(true);
        await command.ExecuteAsync(null);
        Assert.Equal(1, store.SaveCalls);
        var saved = store.CurrentDataSet;
        Assert.Equal(kind == "history", saved.HistoryEntries.Count == 0);
        Assert.Equal(kind == "fuel", saved.FuelEntries.Count == 0);
        Assert.Equal(kind == "reminder", saved.Reminders.Count == 0);
        Assert.Equal(kind == "maintenance", saved.MaintenancePlans.Count == 0);
        Assert.Equal(kind == "record", saved.Records.Count == 0);
        Assert.Equal(kind != "record", File.Exists(file));
        Assert.Equal(focus, targets.Last());
    }

    [Fact]
    public async Task EntryDelete_cannot_apply_confirmation_to_a_different_selection()
    {
        var data = BuildBaseDataSet();
        data.Records.Add(new VehicleRecord("one", "veh_1", "Doklad", "A", "", "", "", "",
            VehicleRecordAttachmentMode.External, "", ""));
        data.Records.Add(data.Records[0] with { Id = "two", Title = "B" });
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        var records = vm.RecordWorkspace;
        records.SelectedRecord = records.SelectedVehicleRecords[0];
        vm.ConfirmEntryDeleteHandler = _ =>
        {
            records.SelectedRecord = records.SelectedVehicleRecords[1];
            return Task.FromResult(true);
        };
        await vm.DeleteSelectedRecordCommand.ExecuteAsync(null);
        Assert.Equal(0, store.SaveCalls);
        Assert.Equal(2, store.CurrentDataSet.Records.Count);
        Assert.Contains("Nic se neodstranilo", vm.ShellStatus);
    }

    [Theory]
    [InlineData(@"\\server\share\policy.pdf")]
    [InlineData("//server/share/policy.pdf")]
    [InlineData(@"\\?\C:\file.txt")]
    [InlineData("https://example.invalid/file.pdf")]
    [InlineData("file:///C:/test.pdf")]
    [InlineData("file.txt:extra.pdf")]
    [InlineData("C:relative.pdf")]
    [InlineData("bad\0path")]
    public void Attachment_policy_skips_nonlocal_and_ambiguous_paths(string path)
    {
        var root = new VehimapDataRoot(_tempRoot, _tempRoot, true);
        Assert.Empty(RecordAttachmentPolicy.ResolveExternal(root, path));
        Assert.Equal(Path.Combine(_tempRoot, "receipt.pdf"), RecordAttachmentPolicy.ResolveExternal(root, "receipt.pdf"));
    }

    [Theory]
    [InlineData("attachments/veh_1/CON.pdf")]
    [InlineData("attachments/veh_1/nul .txt")]
    [InlineData("attachments/COM1/printer.pdf")]
    [InlineData("attachments/veh_1/lpt3")]
    public void Attachment_policy_rejects_reserved_device_names(string path)
    {
        Assert.Throws<InvalidDataException>(() => ManagedAttachmentPathGuard.ResolveManagedAttachmentPath(_tempRoot, path));
        var record = new VehicleRecord("one", "veh_1", "Doklad", "A", "", "", "", "",
            VehicleRecordAttachmentMode.Managed, path, "");
        Assert.Empty(RecordAttachmentPolicy.ResolveForDisplay(new VehimapDataRoot(_tempRoot, _tempRoot, true),
            record, p => ManagedAttachmentPathGuard.ResolveManagedAttachmentPath(_tempRoot, p)));
    }

    [Fact]
    public async Task Attachment_picker_cannot_change_a_newer_draft_or_lose_the_draft_on_failure()
    {
        var picker = new DeferredAttachmentPicker();
        var store = new MutableStubLegacyDataStore(BuildBaseDataSet());
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store, picker: picker);
        vm.CreateRecordCommand.Execute(null);
        var pending = vm.BrowseRecordAttachmentCommand.ExecuteAsync(null);
        vm.CancelRecordEditCommand.Execute(null);
        vm.CreateRecordCommand.Execute(null);
        vm.RecordWorkspace.RecordEditorTitle = "Nový doklad";
        picker.Completion.SetResult("first.pdf");
        await pending;
        Assert.Empty(vm.RecordWorkspace.RecordEditorPathInput);

        picker.Completion = new();
        pending = vm.BrowseRecordAttachmentCommand.ExecuteAsync(null);
        vm.RecordWorkspace.RecordEditorPathInput = "manual.pdf";
        picker.Completion.SetResult("delayed.pdf");
        await pending;
        Assert.Equal("manual.pdf", vm.RecordWorkspace.RecordEditorPathInput);

        var targets = new List<DesktopFocusTarget>();
        vm.FocusRequested += targets.Add;
        picker.Completion = new();
        picker.Completion.SetException(new IOException("internal details"));
        await vm.BrowseRecordAttachmentCommand.ExecuteAsync(null);
        Assert.True(vm.RecordWorkspace.IsEditingRecord);
        Assert.Equal("Nový doklad", vm.RecordWorkspace.RecordEditorTitle);
        Assert.Contains("nepodařilo vybrat", vm.RecordWorkspace.RecordEditorStatus);
        Assert.DoesNotContain("internal details", vm.RecordWorkspace.RecordEditorStatus);
        Assert.Equal(DesktopFocusTarget.RecordEditorPathInput, targets.Last());
        Assert.Equal(0, store.SaveCalls);
    }

    private sealed class DeferredAttachmentPicker : IFilePickerService
    {
        public TaskCompletionSource<string?> Completion { get; set; } = new();
        public Task<string?> PickFileAsync(string title, CancellationToken cancellationToken = default) =>
            Completion.Task;
    }

    [Fact]
    public async Task Attachment_larger_than_backup_limit_keeps_the_editor_without_creating_a_copy()
    {
        var path = Path.Combine(_tempRoot, "large.pdf");
        using (var file = File.Create(path))
            file.SetLength(DataArchiveLimits.Default.AttachmentBytes + 1);
        var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
        var store = new MutableStubLegacyDataStore(BuildBaseDataSet());
        var vm = CreateViewModel(root, store);
        vm.CreateRecordCommand.Execute(null);
        vm.RecordWorkspace.RecordEditorTitle = "Doklad";
        vm.RecordWorkspace.RecordEditorPathInput = path;
        await vm.SaveRecordCommand.ExecuteAsync(null);
        Assert.Equal(0, store.SaveCalls);
        Assert.True(vm.RecordWorkspace.IsEditingRecord);
        Assert.Contains("256 MiB", vm.RecordWorkspace.RecordEditorStatus);
        Assert.Empty(Directory.EnumerateFiles(root.DataPath, "*", SearchOption.AllDirectories));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task Attachment_switch_to_empty_external_path_preserves_managed_copy_and_explains_why()
    {
        const string relative = "attachments/veh_1/policy.pdf";
        var file = Path.Combine(_tempRoot, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "original");
        var data = BuildBaseDataSet();
        data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Pojistka", "", "", "", "",
            VehicleRecordAttachmentMode.Managed, relative, ""));
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        vm.EditSelectedRecordCommand.Execute(null);
        vm.RecordWorkspace.SelectedRecordEditorAttachmentMode = VehicleRecordAttachmentMode.External;
        Assert.Empty(vm.RecordWorkspace.RecordEditorPathInput);
        Assert.Contains("ponechte spravovanou kopii", vm.RecordWorkspace.RecordEditorAvailability);
        await vm.SaveRecordCommand.ExecuteAsync(null);
        Assert.Equal(vm.RecordWorkspace.RecordEditorAvailability, vm.RecordWorkspace.RecordEditorStatus);
        Assert.True(vm.RecordWorkspace.IsEditingRecord);
        Assert.Equal(0, store.SaveCalls);
        Assert.Equal(relative, Assert.Single(store.CurrentDataSet.Records).FilePath);
        Assert.Equal("original", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task Attachment_clear_external_path_detaches_without_deleting_the_source()
    {
        var path = Path.Combine(_tempRoot, "policy.pdf");
        await File.WriteAllTextAsync(path, "original");
        var data = BuildBaseDataSet();
        data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Pojistka", "", "", "", "",
            VehicleRecordAttachmentMode.External, path, ""));
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
        vm.EditSelectedRecordCommand.Execute(null);
        vm.RecordWorkspace.RecordEditorPathInput = @"\\server\share\other.pdf";
        await vm.SaveRecordCommand.ExecuteAsync(null);
        Assert.True(vm.RecordWorkspace.IsEditingRecord);
        Assert.Equal(0, store.SaveCalls);
        Assert.Contains("místní soubor", vm.RecordWorkspace.RecordEditorStatus);
        vm.RecordWorkspace.RecordEditorPathInput = "";
        await vm.SaveRecordCommand.ExecuteAsync(null);
        Assert.Empty(Assert.Single(store.CurrentDataSet.Records).FilePath);
        Assert.Equal("original", await File.ReadAllTextAsync(path));
    }
}
