// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<Desktop.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    private static string EditorStatus(string kind, MainWindowViewModel vm) => kind switch
    {
        "vehicle" => vm.VehicleDetailWorkspace.VehicleEditorStatus,
        "history" => vm.HistoryWorkspace.HistoryEditorStatus,
        "fuel" => vm.FuelWorkspace.FuelEditorStatus,
        "reminder" => vm.ReminderWorkspace.ReminderEditorStatus,
        "maintenance" => vm.MaintenanceWorkspace.MaintenanceEditorStatus,
        "record" => vm.RecordWorkspace.RecordEditorStatus,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    [Theory]
    [InlineData("vehicle")]
    [InlineData("history")]
    [InlineData("fuel")]
    [InlineData("reminder")]
    [InlineData("maintenance")]
    [InlineData("record")]
    public Task Saved_editor_closes_once_and_reports_a_post_commit_refresh_failure(string kind) =>
        WithFormOwner(async owner =>
        {
            var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
            var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
            var (editor, saved) = PrepareDialog(kind, vm);
            vm.BackgroundRefreshRequested += () => throw new IOException("private path");
            var result = editor.ShowDialog<bool>(owner);
            await SettleForm();
            SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
            Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(3)));
            Assert.False(vm.HasPendingEdits);
            Assert.True(saved(store.CurrentDataSet));
            Assert.Equal(1, store.SaveCalls);
            Assert.Equal(DesktopLocalization.GetString("Persistence.SavedRefreshFailed"), vm.ShellStatus);
            Assert.Equal(vm.ShellStatus, EditorStatus(kind, vm));
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Refused_editor_close_keeps_the_draft_until_a_real_close(bool useEscape) =>
        WithFormOwner(async owner =>
        {
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
            var vm = CreateViewModel(root, store);
            var (editor, _) = PrepareDialog("vehicle", vm);
            var result = editor.ShowDialog<bool>(owner);
            var refuse = true;
            editor.Closing += (_, e) => e.Cancel |= refuse;
            try
            {
                await SettleForm();
                if (useEscape) SendChord(editor, PhysicalKey.Escape, RawInputModifiers.None);
                else editor.Close();
                Assert.False(result.IsCompleted);
                Assert.True(vm.HasPendingEdits);
                Assert.Equal("Updated", vm.VehicleDetailWorkspace.VehicleEditorName);
                refuse = false;
                SendChord(editor, PhysicalKey.Escape, RawInputModifiers.None);
                Assert.False(await result.WaitAsync(TimeSpan.FromSeconds(3)));
                Assert.False(vm.HasPendingEdits);
                Assert.Equal(0, store.SaveCalls);
            }
            finally
            {
                refuse = false;
                if (editor.IsVisible) editor.Close();
            }
        });

    [Theory]
    [InlineData("vehicle")]
    [InlineData("history")]
    [InlineData("fuel")]
    [InlineData("reminder")]
    [InlineData("maintenance")]
    [InlineData("record")]
    [InlineData("repair")]
    public Task Closing_a_parent_window_cannot_discard_or_disable_a_nested_editor(string kind) =>
        WithFormOwner(async owner =>
        {
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
            var vm = CreateViewModel(root, store);
            var (editor, saved) = PrepareDialog(kind, vm);
            var workspace = new Window();
            var workspaceClosed = workspace.ShowDialog(owner);
            var result = editor.ShowDialog<bool>(workspace);
            try
            {
                await SettleForm();
                var focused = editor.FocusManager!.GetFocusedElement();
                Assert.NotNull(focused);
                owner.Close();
                workspace.Close();
                await SettleForm();
                Assert.True(owner.IsVisible && workspace.IsVisible && editor.IsVisible);
                Assert.False(result.IsCompleted);
                Assert.Same(focused, editor.FocusManager.GetFocusedElement());
                Assert.Equal(0, store.SaveCalls);
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(3)));
                Assert.True(saved(store.CurrentDataSet));
                Assert.Equal(1, store.SaveCalls);
            }
            finally
            {
                if (editor.IsVisible) editor.Close();
                if (workspace.IsVisible) workspace.Close();
                await workspaceClosed;
            }
        });

    [Theory]
    [InlineData("vehicle", "VehicleEditorNameBox", "Vehicle")]
    [InlineData("history", "HistoryEditorDateBox", "History")]
    [InlineData("fuel", "FuelEditorDateBox", "Fuel")]
    [InlineData("reminder", "ReminderEditorTitleBox", "Reminder")]
    [InlineData("maintenance", "MaintenanceEditorTitleBox", "Maintenance")]
    [InlineData("record", "RecordEditorTitleBox", "Record")]
    [InlineData("repair", "RepairTitleBox", "Repair")]
    public async Task Editor_capacity_failure_announces_error_returns_to_field_and_allows_retry(
        string kind, string target, string prefix)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
            var vm = CreateViewModel(root, store);
            var (editor, saved) = PrepareDialog(kind, vm);
            var owner = new Window();
            owner.Show();
            var result = editor.ShowDialog<bool>(owner);
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var field = editor.FindControl<TextBox>(target)!;
                var draft = field.Text;
                Assert.False(string.IsNullOrWhiteSpace(draft));
                Assert.True(editor.FindControl<Button>($"Cancel{prefix}Button")!.Focus());
                store.WriteBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                var write = kind switch
                {
                    "vehicle" => vm.SaveVehicleCommand.ExecutionTask,
                    "history" => vm.SaveHistoryCommand.ExecutionTask,
                    "fuel" => vm.SaveFuelCommand.ExecutionTask,
                    "reminder" => vm.SaveReminderCommand.ExecutionTask,
                    "maintenance" => vm.SaveMaintenanceCommand.ExecutionTask,
                    "record" => vm.SaveRecordCommand.ExecutionTask,
                    _ => ((RepairEditorViewModel)editor.DataContext!).SaveCommand.ExecutionTask
                };
                Assert.Equal(1, store.SaveCalls);
                store.WriteBarrier.SetException(new DataStoreFullException(new IOException("test")));
                await write!.WaitAsync(timeout.Token);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.False(result.IsCompleted);
                Assert.False(saved(store.CurrentDataSet));
                var status = Assert.Single(editor.GetVisualDescendants().OfType<TextBlock>(),
                    control => AutomationProperties.GetAutomationId(control) == $"{prefix}EditorStatusText");
                Assert.Contains(DesktopLocalization.Localizer.GetString("Error.Detail.DiskFull"), status.Text);
                Assert.Equal(status.Text, AutomationProperties.GetName(status));
                Assert.True(field.IsFocused);
                Assert.Equal(draft, field.Text);
                store.WriteBarrier = null;
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                Assert.True(await result.WaitAsync(timeout.Token));
                Assert.True(saved(store.CurrentDataSet));
                Assert.Equal(2, store.SaveCalls);
            }
            finally
            {
                store.WriteBarrier?.TrySetResult();
                owner.Close();
            }
            return true;
        }, timeout.Token);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Editor_failed_write_restores_focus_keeps_selected_repeat_and_allows_one_retry(bool cancelled)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
            var vm = CreateViewModel(root, store);
            var (editor, _) = PrepareDialog("reminder", vm);
            var owner = new Window();
            owner.Show();
            var result = editor.ShowDialog<bool>(owner);
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var repeat = editor.FindControl<ComboBox>("ReminderEditorRepeatModeBox")!;
                repeat.SelectedIndex = 1;
                var selected = vm.ReminderWorkspace.ReminderRepeatModeOptions[1];
                Assert.Equal(selected, repeat.SelectedItem);
                Assert.Equal(selected.Value, vm.ReminderWorkspace.ReminderEditorRepeatMode);
                Assert.True(repeat.Focus());
                store.WriteBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                Assert.Equal(1, store.SaveCalls);
                if (cancelled) store.WriteBarrier.SetCanceled();
                else store.WriteBarrier.SetException(new IOException("Simulated failure"));
                await vm.SaveReminderCommand.ExecutionTask!.WaitAsync(timeout.Token);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.False(result.IsCompleted);
                Assert.Empty(store.CurrentDataSet.Reminders);
                Assert.True(editor.FindControl<TextBox>("ReminderEditorTitleBox")!.IsFocused);
                Assert.Equal("Check", vm.ReminderWorkspace.ReminderEditorTitle);
                Assert.Equal(selected, repeat.SelectedItem);
                Assert.NotEmpty(vm.ReminderWorkspace.ReminderEditorStatus);
                var failure = vm.ShellStatus;
                Assert.Equal(vm.ReminderWorkspace.ReminderEditorStatus, failure);
                Assert.False(vm.BlockActionDuringWrite());
                store.WriteBarrier = null;
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                Assert.True(await result.WaitAsync(timeout.Token));
                Assert.Equal(selected.Value, Assert.Single(store.CurrentDataSet.Reminders).RepeatMode);
                Assert.Equal(2, store.SaveCalls);
                Assert.NotEqual(failure, vm.ShellStatus);
            }
            finally
            {
                store.WriteBarrier?.TrySetResult();
                owner.Close();
            }
            return true;
        }, timeout.Token);
    }

    [Theory]
    [InlineData("vehicle")]
    [InlineData("history")]
    [InlineData("fuel")]
    [InlineData("reminder")]
    [InlineData("maintenance")]
    [InlineData("record")]
    [InlineData("repair")]
    public async Task Editor_rejects_close_discard_and_double_save_during_slow_write(string kind)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true);
            var vm = CreateViewModel(root, store);
            var (editor, saved) = PrepareDialog(kind, vm);
            var owner = new Window();
            owner.Show();
            var result = editor.ShowDialog<bool>(owner);
            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.NotNull(editor.FocusManager?.GetFocusedElement());
                store.WriteBarrier = barrier;
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                Assert.Equal(1, store.SaveCalls);
                Assert.False(Assert.IsAssignableFrom<Control>(editor.Content).IsEnabled);
                SendChord(editor, PhysicalKey.S, RawInputModifiers.Control);
                SendChord(editor, PhysicalKey.Escape, RawInputModifiers.None);
                editor.Close();
                vm.ConfirmPendingEditsHandler = _ => Task.FromResult(true);
                Assert.False(await vm.ConfirmDiscardPendingEditsAsync("exit"));
                var busy = vm.ShellStatus;
                vm.DiscardPendingEdits();
                Assert.False(await vm.RememberDueNotificationAsync("test", new DateOnly(2026, 4, 2)));
                Assert.False((await vm.RunAutomaticBackupCheckAsync()).Created);
                Assert.False(result.IsCompleted);
                Assert.True(editor.IsVisible);
                Assert.False(saved(store.CurrentDataSet));
                Assert.Equal(1, store.SaveCalls);

                barrier.SetResult();
                Assert.True(await result.WaitAsync(timeout.Token));
                Assert.Equal(1, store.SaveCalls);
                Assert.True(saved(store.CurrentDataSet));
                Assert.NotEqual(busy, vm.ShellStatus);
                Assert.False(vm.BlockActionDuringWrite());
            }
            finally
            {
                barrier.TrySetResult();
                owner.Close();
            }
            return true;
        }, timeout.Token);
    }

    private static void SendChord(Window window, PhysicalKey key, RawInputModifiers modifiers)
    {
        window.KeyPressQwerty(key, modifiers);
        // A synchronous Ctrl+S can close the dialog before key-up.
        if (window.IsVisible) window.KeyReleaseQwerty(key, modifiers);
    }

    private static (Window Dialog, Func<VehimapDataSet, bool> Saved) PrepareDialog(string kind, MainWindowViewModel vm)
    {
        switch (kind)
        {
            case "vehicle":
                vm.EditSelectedVehicleCommand.Execute(null);
                vm.VehicleDetailWorkspace.VehicleEditorName = "Updated";
                return (new VehicleEditorWindow { DataContext = vm.VehicleDetailWorkspace }, d => d.Vehicles.Single().Name == "Updated");
            case "history":
                vm.CreateHistoryCommand.Execute(null);
                vm.HistoryWorkspace.HistoryEditorDate = "2.9.2026";
                vm.HistoryWorkspace.HistoryEditorType = "Service";
                return (new HistoryEditorWindow { DataContext = vm.HistoryWorkspace }, d => d.HistoryEntries.Count == 1);
            case "fuel":
                vm.CreateFuelCommand.Execute(null);
                vm.FuelWorkspace.FuelEditorDate = "2.9.2026";
                vm.FuelWorkspace.FuelEditorOdometer = "1000";
                vm.FuelWorkspace.FuelEditorVolume = "3,12";
                vm.FuelWorkspace.FuelEditorTotalCost = "125";
                return (new FuelEditorWindow { DataContext = vm.FuelWorkspace }, d => d.FuelEntries.Count == 1);
            case "reminder":
                vm.CreateReminderCommand.Execute(null);
                vm.ReminderWorkspace.ReminderEditorTitle = "Check";
                vm.ReminderWorkspace.ReminderEditorDueDate = "2.9.2026";
                return (new ReminderEditorWindow { DataContext = vm.ReminderWorkspace }, d => d.Reminders.Count == 1);
            case "maintenance":
                vm.CreateMaintenanceCommand.Execute(null);
                vm.MaintenanceWorkspace.MaintenanceEditorTitle = "Service";
                vm.MaintenanceWorkspace.MaintenanceEditorIntervalDistance = "1000";
                vm.MaintenanceWorkspace.MaintenanceEditorLastServiceDate = "2.9.2026";
                vm.MaintenanceWorkspace.MaintenanceEditorLastServiceOdometer = "100";
                return (new MaintenanceEditorWindow { DataContext = vm.MaintenanceWorkspace }, d => d.MaintenancePlans.Count == 1);
            case "record":
                vm.CreateRecordCommand.Execute(null);
                vm.RecordWorkspace.RecordEditorTitle = "Policy";
                return (new RecordEditorWindow { DataContext = vm.RecordWorkspace }, d => d.Records.Count == 1);
            case "repair":
                var repair = vm.BuildRepairsModel()!.CreateEditor(RepairAction.Create)!;
                vm.IsRepairsWindowOpen = true;
                repair.RepairTitle = "Heater";
                repair.ReportedDate = "2.9.2026";
                return (new RepairEditorWindow(repair), d => d.Repairs.Count == 1);
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }
}
