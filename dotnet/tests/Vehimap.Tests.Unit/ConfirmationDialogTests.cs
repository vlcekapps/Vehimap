// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData("restore")]
    [InlineData("emergency")]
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
            Task<bool> Open() => action == "discard"
                ? dialogs.ConfirmDiscardPendingChangesAsync(owner, "Test record", "Reload")
                : dialogs.ConfirmBackupImportAsync(owner, backup, destination, emergency: action == "emergency");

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
