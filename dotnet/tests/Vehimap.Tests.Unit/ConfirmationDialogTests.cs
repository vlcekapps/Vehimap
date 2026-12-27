// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vehimap.Application.Abstractions;
using Vehimap.Desktop.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Fact]
    public async Task EntryDelete_uses_active_workspace_owner_and_returns_to_document_list_on_escape()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await session.Dispatch(async () =>
        {
            var data = BuildBaseDataSet();
            data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Pojistka", "", "", "", "",
                VehicleRecordAttachmentMode.External, "", ""));
            var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
            var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
            var shell = new MainWindow { DataContext = vm };
            shell.Show();
            try
            {
                vm.SelectedVehicleTabIndex = DesktopTabIndexes.Record;
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var open = shell.FindControl<Button>("OpenRecordWindowButton")!;
                Assert.True(open.Focus());
                SendChord(shell, PhysicalKey.Enter, RawInputModifiers.None);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var owner = Assert.IsType<RecordsWindow>(Assert.Single(shell.OwnedWindows));
                var delete = owner.GetVisualDescendants().OfType<Button>()
                    .Single(button => AutomationProperties.GetAutomationId(button) == "DeleteRecordButton");
                Assert.True(delete.Focus());
                SendChord(owner, PhysicalKey.Enter, RawInputModifiers.None);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var dialog = Assert.IsType<ConfirmationWindow>(Assert.Single(owner.OwnedWindows));
                Assert.True(dialog.FindControl<Button>("CancelButton")!.IsFocused);
                Assert.Contains("Pojistka", dialog.FindControl<TextBox>("MessageBox")!.Text);
                SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.Empty(owner.OwnedWindows);
                Assert.Equal(0, store.SaveCalls);
                Assert.True(owner.GetVisualDescendants().OfType<ListBox>()
                    .Single(list => list.Name == "RecordListBox").IsKeyboardFocusWithin);
                owner.Close();
            }
            finally { shell.Close(); }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task Restore_notice_focuses_copyable_message_and_offers_only_close()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var dialogs = new AvaloniaAppShellDialogService();
            var owner = new Window();
            owner.Show();
            try
            {
                var text = string.Join(Environment.NewLine, Enumerable.Repeat("Test message", 20));
                var result = dialogs.ShowRestoreNoticeAsync(owner, text);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var window = Assert.IsType<ConfirmationWindow>(Assert.Single(owner.OwnedWindows));
                var message = window.FindControl<TextBox>("MessageBox")!;
                Assert.True(message.IsFocused);
                Assert.True(message.IsReadOnly);
                Assert.Equal(text, message.Text);
                Assert.Equal(0, message.CaretIndex);
                Assert.Equal(Vehimap.Desktop.Localization.DesktopLocalization.GetString("Recovery.NoticeMessage"),
                    AutomationProperties.GetName(message));
                Assert.False(window.FindControl<Button>("ConfirmButton")!.IsVisible);
                SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
                Assert.True(window.FindControl<Button>("CancelButton")!.IsFocused);
                SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                Assert.True(message.IsFocused);
                SendChord(window, PhysicalKey.Escape, RawInputModifiers.None);
                await result.WaitAsync(timeout.Token);
                Assert.Empty(owner.OwnedWindows);
            }
            finally { owner.Close(); }
            return true;
        }, timeout.Token);
    }

    [Theory]
    [InlineData("restore")]
    [InlineData("emergency")]
    [InlineData("incomplete")]
    [InlineData("discard")]
    public async Task Destructive_confirmation_starts_safe_and_allows_keyboard_review(string action)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var dialogs = new AvaloniaAppShellDialogService();
            var owner = new Window();
            owner.Show();
            var backup = Path.Combine(_tempRoot, "folder with spaces", "snapshot.vehimapbak");
            var destination = Path.Combine(_tempRoot, "destination", "data");
            Task<bool> Open() => action switch
            {
                "discard" => dialogs.ConfirmDiscardPendingChangesAsync(owner, "Test record", "Reload"),
                "incomplete" => dialogs.ConfirmIncompleteRestoreAsync(owner, backup, destination, 7),
                _ => dialogs.ConfirmBackupImportAsync(owner, backup, destination, emergency: action == "emergency")
            };

            try
            {
                foreach (var choice in new[] { "default", "escape", "confirm" })
                {
                    var result = Open();
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    var window = Assert.IsType<ConfirmationWindow>(Assert.Single(owner.OwnedWindows));
                    var vm = Assert.IsType<ConfirmationDialogViewModel>(window.DataContext);
                    var cancel = window.FindControl<Button>("CancelButton")!;
                    var confirm = window.FindControl<Button>("ConfirmButton")!;
                    if (action == "incomplete")
                    {
                        Assert.Contains("7", vm.Message);
                        Assert.Equal(Vehimap.Desktop.Localization.DesktopLocalization.GetString("AppShell.ImportBackup.IncompleteTitle"), window.Title);
                        Assert.Equal(Vehimap.Desktop.Localization.DesktopLocalization.GetString("AppShell.ImportBackup.IncompleteAction"), vm.ConfirmLabel);
                    }
                    Assert.True(cancel.IsFocused);
                    Assert.Equal(vm.CancelLabel, AutomationProperties.GetName(cancel));
                    Assert.Equal(vm.ConfirmLabel, AutomationProperties.GetName(confirm));
                    if (choice == "default")
                    {
                        SendChord(window, PhysicalKey.Enter, RawInputModifiers.None);
                    }
                    else
                    {
                        SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
                        var message = window.FindControl<TextBox>("MessageBox")!;
                        Assert.True(message.IsFocused);
                        Assert.True(message.IsReadOnly);
                        Assert.Equal(vm.Message, message.Text);
                        if (action != "discard")
                        {
                            Assert.Contains(backup, message.Text);
                            Assert.Contains(destination, message.Text);
                        }
                        if (choice == "escape")
                        {
                            SendChord(window, PhysicalKey.Escape, RawInputModifiers.None);
                        }
                        else
                        {
                            SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                            Assert.True(cancel.IsFocused);
                            SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                            Assert.True(confirm.IsFocused);
                            SendChord(window, PhysicalKey.Enter, RawInputModifiers.None);
                        }
                    }
                    Assert.Equal(choice == "confirm", await result.WaitAsync(timeout.Token));
                }
            }
            finally { owner.Close(); }
            return true;
        }, timeout.Token);
    }
}
