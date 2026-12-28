// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Vehimap.Application.Abstractions;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    private (MainWindowViewModel Vm, MutableStubLegacyDataStore Store, string SavedPath, string NewPath)
        OpenAttachmentDraft(string language = "cs-CZ", bool external = false)
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        const string relative = "attachments/veh_1/policy.pdf";
        var original = Path.Combine(root.DataPath, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(original)!);
        File.WriteAllText(original, "original");
        var replacement = Path.Combine(Directory.CreateDirectory(Path.Combine(root.DataPath, "attachments-old")).FullName, "new.pdf");
        File.WriteAllText(replacement, "new");
        var data = BuildBaseDataSet();
        data.Settings.SetValue("app", "language", language);
        data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Pojištění", "", "", "", "",
            external ? VehicleRecordAttachmentMode.External : VehicleRecordAttachmentMode.Managed,
            external ? original : relative, ""));
        var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
        var vm = CreateViewModel(root, store);
        vm.EditSelectedRecordCommand.Execute(null);
        return (vm, store, original, replacement);
    }

    [Theory]
    [InlineData("vehimap.db")]
    [InlineData("vehimap.db-wal")]
    [InlineData("vehimap.db-journal")]
    [InlineData("backup.VEHIMAPBAK")]
    [InlineData("other.vehimapvehicle")]
    public async Task AttachmentReplacement_managed_import_rejects_application_data_before_copying(string file)
    {
        var (vm, store, original, _) = OpenAttachmentDraft();
        var workspace = vm.RecordWorkspace;
        var path = Path.Combine(_tempRoot, "data", file);
        File.WriteAllText(path, "private data");
        workspace.RecordEditorPathInput = path;
        Assert.Contains("databáze", workspace.RecordEditorAvailability);
        await vm.SaveRecordCommand.ExecuteAsync(null);
        Assert.Equal(workspace.RecordEditorAvailability, workspace.RecordEditorStatus);
        Assert.Equal(0, store.SaveCalls);
        Assert.Equal("original", File.ReadAllText(original));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(original)!));
        workspace.RecordEditorPathInput = "";
        await vm.SaveRecordCommand.ExecuteAsync(null);
        Assert.Equal(1, store.SaveCalls);
        Assert.Equal("original", File.ReadAllText(original));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AttachmentReplacement_external_link_through_an_alias_cannot_orphan_the_managed_copy(bool directoryLink)
    {
        var (vm, store, original, _) = OpenAttachmentDraft();
        var workspace = vm.RecordWorkspace;
        var alias = Path.Combine(_tempRoot, "alias");
        if (directoryLink)
            Directory.CreateSymbolicLink(alias, Path.GetDirectoryName(original)!);
        else
            File.CreateSymbolicLink(alias, Path.GetRelativePath(_tempRoot, original));

        workspace.SelectedRecordEditorAttachmentMode = VehicleRecordAttachmentMode.External;
        workspace.RecordEditorPathInput = directoryLink ? Path.Combine(alias, "policy.pdf") : alias;
        workspace.ConfirmAttachmentReplacement = _ => Task.FromResult(true);
        await vm.SaveRecordCommand.ExecuteAsync(null);

        Assert.True(workspace.IsEditingRecord);
        Assert.Equal(0, store.SaveCalls);
        Assert.Equal(workspace.RecordEditorAvailability, workspace.RecordEditorStatus);
        Assert.Equal("original", File.ReadAllText(original));
        Assert.Equal(VehicleRecordAttachmentMode.Managed, Assert.Single(store.CurrentDataSet.Records).AttachmentMode);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("directory")]
    [InlineData("missing-after-confirm")]
    [InlineData("changed-after-confirm")]
    [InlineData("unavailable-owner")]
    public async Task AttachmentReplacement_invalid_or_stale_link_never_replaces_the_original(string scenario)
    {
        var (vm, store, original, replacement) = OpenAttachmentDraft();
        var workspace = vm.RecordWorkspace;
        workspace.SelectedRecordEditorAttachmentMode = VehicleRecordAttachmentMode.External;
        workspace.RecordEditorPathInput = scenario switch
        {
            "directory" => Path.GetDirectoryName(replacement)!,
            "missing" => replacement + ".missing",
            _ => replacement
        };
        var targets = new List<DesktopFocusTarget>();
        vm.FocusRequested += targets.Add;
        var prompts = 0;
        if (scenario != "unavailable-owner")
            workspace.ConfirmAttachmentReplacement = _ =>
            {
                prompts++;
                if (scenario == "missing-after-confirm") File.Delete(replacement);
                if (scenario == "changed-after-confirm") workspace.RecordEditorPathInput = replacement + ".changed";
                return Task.FromResult(true);
            };
        await vm.SaveRecordCommand.ExecuteAsync(null);
        Assert.Equal(scenario.EndsWith("-after-confirm", StringComparison.Ordinal) ? 1 : 0, prompts);
        Assert.True(workspace.IsEditingRecord);
        Assert.Equal(0, store.SaveCalls);
        Assert.Equal(DesktopFocusTarget.RecordEditorPathInput, targets.Last());
        Assert.Equal(VehicleRecordAttachmentMode.Managed, Assert.Single(store.CurrentDataSet.Records).AttachmentMode);
        Assert.Equal("original", File.ReadAllText(original));
        if (scenario is "missing" or "directory" or "missing-after-confirm")
        {
            Assert.Contains("existující", workspace.RecordEditorStatus);
            Assert.Equal(workspace.RecordEditorStatus, workspace.RecordEditorAvailability);
        }
    }

    [Fact]
    public async Task AttachmentReplacement_lost_during_commit_retains_the_original_and_reports_a_completed_save()
    {
        var (vm, store, original, replacement) = OpenAttachmentDraft();
        vm.RecordWorkspace.SelectedRecordEditorAttachmentMode = VehicleRecordAttachmentMode.External;
        vm.RecordWorkspace.RecordEditorPathInput = replacement;
        vm.RecordWorkspace.ConfirmAttachmentReplacement = _ => Task.FromResult(true);
        store.WriteBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var write = vm.SaveRecordCommand.ExecuteAsync(null);
        Assert.Equal(1, store.SaveCalls);
        File.Delete(replacement);
        store.WriteBarrier.SetResult();
        await write;
        Assert.False(vm.RecordWorkspace.IsEditingRecord);
        Assert.Equal(replacement, Assert.Single(store.CurrentDataSet.Records).FilePath);
        Assert.Contains("ponechal původní kopii", vm.ShellStatus);
        Assert.Contains("ponechal původní kopii", vm.RecordWorkspace.RecordEditorStatus);
        Assert.Equal("original", File.ReadAllText(original));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AttachmentReplacement_old_external_link_survives_metadata_edits_even_when_offline(bool offline)
    {
        var (vm, store, original, _) = OpenAttachmentDraft(external: true);
        Assert.Contains("nezálohuje", vm.RecordWorkspace.RecordEditorAvailability);
        if (offline) File.Delete(original);
        vm.RecordWorkspace.RecordEditorNote = "Ověřeno";
        await vm.SaveRecordCommand.ExecuteAsync(null);
        var saved = Assert.Single(store.CurrentDataSet.Records);
        Assert.Equal(original, saved.FilePath);
        Assert.Equal("Ověřeno", saved.Note);
        Assert.Equal(VehicleRecordAttachmentMode.External, saved.AttachmentMode);
        if (offline) return;
        vm.MoveSelectedRecordToManagedCommand.Execute(null);
        await vm.SaveRecordCommand.ExecuteAsync(null);
        var converted = Assert.Single(store.CurrentDataSet.Records);
        Assert.Equal(VehicleRecordAttachmentMode.Managed, converted.AttachmentMode);
        Assert.Equal("original", File.ReadAllText(original));
        Assert.Equal("original", File.ReadAllText(Path.Combine(_tempRoot, "data", converted.FilePath)));
    }

    [Theory]
    [InlineData("cs-CZ", "Externí cesta", "Externí cesta k souboru", "pouze odkaz")]
    [InlineData("en-US", "External path", "External file path", "only keep the link")]
    public Task AttachmentReplacement_dialog_starts_on_cancel_keeps_focus_and_can_retry(
        string language, string label, string fieldName, string warning) =>
        WithFormOwner(async owner =>
        {
            var previous = DesktopLocalization.CurrentCulture.Name;
            var (vm, store, original, replacement) = OpenAttachmentDraft(language);
            var editor = new RecordEditorWindow { DataContext = vm.RecordWorkspace, Width = 360, Height = 300 };
            var result = editor.ShowDialog<bool>(owner);
            try
            {
                await SettleForm();
                var mode = editor.FindControl<ComboBox>("RecordAttachmentModeComboBox")!;
                var path = editor.FindControl<TextBox>("RecordEditorPathInputBox")!;
                Assert.False(path.IsReadOnly);
                mode.SelectedIndex = 1;
                await SettleForm();
                Assert.Equal(label, mode.SelectedItem!.ToString());
                Assert.Equal(fieldName, AutomationProperties.GetName(path));
                path.Text = replacement;
                await SettleForm();
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                await SettleForm();
                var prompt = Assert.IsType<ConfirmationWindow>(Assert.Single(editor.OwnedWindows));
                Assert.True(prompt.FindControl<Button>("CancelButton")!.IsFocused);
                var message = prompt.FindControl<TextBox>("MessageBox")!.Text;
                Assert.Contains("Pojištění", message);
                Assert.Contains("policy.pdf", message);
                Assert.Contains(replacement, message);
                Assert.Contains(warning, message);
                SendChord(prompt, PhysicalKey.Escape, RawInputModifiers.None);
                await vm.SaveRecordCommand.ExecutionTask!;
                await SettleForm();
                Assert.True(path.IsFocused);
                AssertInViewport(path, FormSection(editor, "form-fields"));
                Assert.Equal(replacement, path.Text);
                Assert.True(editor.IsVisible);
                Assert.Equal(0, store.SaveCalls);
                Assert.Equal("original", File.ReadAllText(original));
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                await SettleForm();
                prompt = Assert.IsType<ConfirmationWindow>(Assert.Single(editor.OwnedWindows));
                Assert.True(prompt.FindControl<Button>("ConfirmButton")!.Focus());
                SendChord(prompt, PhysicalKey.Space, RawInputModifiers.None);
                Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(4)));
                Assert.Equal(1, store.SaveCalls);
                var saved = Assert.Single(store.CurrentDataSet.Records);
                Assert.Equal(VehicleRecordAttachmentMode.External, saved.AttachmentMode);
                Assert.Equal(replacement, saved.FilePath);
                Assert.False(File.Exists(original));
                Assert.Equal("new", File.ReadAllText(replacement));
            }
            finally
            {
                editor.OwnedWindows.FirstOrDefault()?.Close();
                if (editor.IsVisible) editor.Close();
                DesktopLocalization.Configure(new Vehimap.Application.Models.AppCulturePreferences(previous));
            }
        });
}
