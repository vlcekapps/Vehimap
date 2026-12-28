// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vehimap.Application.Abstractions;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.Views;
using Vehimap.Desktop.Views.Workspaces;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    private static VehimapDataSet BuildTraversalData()
    {
        var data = BuildBaseDataSet();
        data.Reminders.Add(new VehicleReminder("rem", "veh_1", "Service", "01.01.2099", "15", "", ""));
        data.HistoryEntries.Add(new VehicleHistoryEntry("hist", "veh_1", "01.05.2026", "Service", "500", "100", ""));
        data.FuelEntries.Add(new FuelEntry("fuel", "veh_1", "02.05.2026", "550", "30", "1200", true, "Natural 95", ""));
        data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Test", "", "", "", "", VehicleRecordAttachmentMode.External, "", ""));
        data.MaintenancePlans.Add(new MaintenancePlan("oil", "veh_1", "Oil", "15000", "12", "01.05.2026", "500", true, ""));
        return data;
    }

    [Fact]
    public async Task Workspace_card_empty_lists_allow_creation_only_with_a_vehicle_and_restore_focus()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await session.Dispatch(async () =>
        {
            foreach (var hasVehicle in new[] { false, true })
            {
                var store = new MutableStubLegacyDataStore(hasVehicle ? BuildBaseDataSet() : new VehimapDataSet());
                var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
                var shell = new MainWindow { DataContext = vm };
                shell.Show();
                try
                {
                    foreach (var (index, name) in new[]
                    {
                        (DesktopTabIndexes.History, "History"), (DesktopTabIndexes.Fuel, "Fuel"),
                        (DesktopTabIndexes.Reminder, "Reminder"), (DesktopTabIndexes.Maintenance, "Maintenance"),
                        (DesktopTabIndexes.Record, "Record")
                    })
                    {
                        vm.SelectedVehicleTabIndex = index;
                        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        Button Action(string action) => shell.GetVisualDescendants().OfType<Button>()
                            .Single(b => AutomationProperties.GetAutomationId(b) == action + name + "Button" && b.IsEffectivelyVisible);
                        var create = Action("Create");
                        Assert.Equal(hasVehicle, create.IsEffectivelyEnabled);
                        Assert.False(Action("Edit").IsEffectivelyEnabled);
                        Assert.False(Action("Delete").IsEffectivelyEnabled);
                        if (!hasVehicle) continue;

                        Assert.True(create.Focus(NavigationMethod.Tab), name);
                        SendChord(shell, PhysicalKey.Enter, RawInputModifiers.None);
                        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        var editor = Assert.Single(shell.OwnedWindows);
                        SendChord(editor, PhysicalKey.Escape, RawInputModifiers.None);
                        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        Assert.Empty(shell.OwnedWindows);
                        var list = shell.GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == name + "ListBox");
                        Assert.True(create.IsFocused || list.IsKeyboardFocusWithin, $"{name}: got {shell.FocusManager?.GetFocusedElement()}");
                        Assert.Equal(0, store.SaveCalls);
                    }
                }
                finally
                {
                    shell.OwnedWindows.FirstOrDefault()?.Close();
                    shell.Close();
                }
            }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task Workspace_card_actions_open_one_owned_dialog_and_cancel_without_writing()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await session.Dispatch(async () =>
        {
            var store = new MutableStubLegacyDataStore(BuildTraversalData(), cloneOnLoad: true);
            var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
            var shell = new MainWindow { DataContext = vm, WindowState = WindowState.Normal, Width = 680, Height = 820 };
            shell.Show();
            try
            {
                foreach (var (index, name) in new[]
                {
                    (DesktopTabIndexes.Detail, "Vehicle"), (DesktopTabIndexes.History, "History"),
                    (DesktopTabIndexes.Fuel, "Fuel"), (DesktopTabIndexes.Reminder, "Reminder"),
                    (DesktopTabIndexes.Maintenance, "Maintenance"), (DesktopTabIndexes.Record, "Record")
                })
                {
                    vm.SelectedVehicleTabIndex = index;
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var listId = name == "Vehicle" ? "VehicleDetailRecentHistoryListBox" : name + "ListBox";
                    var list = shell.GetVisualDescendants().OfType<ListBox>()
                        .Single(b => AutomationProperties.GetAutomationId(b) == listId && b.IsEffectivelyVisible);
                    var row = Assert.IsType<ListBoxItem>(list.ContainerFromIndex(0));
                    var fields = row.GetVisualDescendants().OfType<TextBlock>().Where(b => !string.IsNullOrEmpty(b.Text)).ToArray();
                    Assert.NotEmpty(fields);
                    Assert.All(fields, field => Assert.True(field.Bounds.Width > 0 && field.Bounds.Width <= list.Bounds.Width,
                        $"{listId}: {field.Text} width {field.Bounds.Width} / {list.Bounds.Width}"));
                    Assert.True(row.Bounds.Width <= list.Bounds.Width, listId);

                    foreach (var action in new[] { "Create", "Edit", "Delete" })
                    {
                        var id = action + name + "Button";
                        var button = shell.GetVisualDescendants().OfType<Button>()
                            .Single(b => AutomationProperties.GetAutomationId(b) == id && b.IsEffectivelyVisible);
                        Assert.True(button.Focus(NavigationMethod.Tab), id);
                        SendChord(shell, PhysicalKey.Enter, RawInputModifiers.None);
                        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        var dialog = Assert.Single(shell.OwnedWindows);
                        Assert.Equal(action == "Delete" ? "ConfirmationWindow" : name + "EditorWindow", dialog.GetType().Name);
                        SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
                        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        Assert.Empty(shell.OwnedWindows);
                        Assert.False(vm.HasPendingEdits);
                        Assert.Equal(0, store.SaveCalls);
                        Control target = name == "Vehicle" ? button : list;
                        Assert.True(target.IsKeyboardFocusWithin, $"{id}: got {shell.FocusManager?.GetFocusedElement()}");
                    }
                }
            }
            finally
            {
                shell.OwnedWindows.FirstOrDefault()?.Close();
                shell.Close();
            }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task Workspace_traversal_returns_to_the_previous_control_in_shell_and_modal()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await session.Dispatch(async () =>
        {
            var data = BuildTraversalData();
            var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), new MutableStubLegacyDataStore(data));
            var window = new MainWindow { DataContext = vm };
            window.Show();
            try
            {
                foreach (var (index, name) in new[]
                {
                    (DesktopTabIndexes.History, "History"), (DesktopTabIndexes.Fuel, "Fuel"),
                    (DesktopTabIndexes.Reminder, "Reminder"), (DesktopTabIndexes.Maintenance, "Maintenance"),
                    (DesktopTabIndexes.Record, "Record"), (DesktopTabIndexes.Audit, "Audit")
                })
                {
                    vm.SelectedVehicleTabIndex = index;
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    await CheckTabPair(window, name + "SortDescendingCheckBox", name + "ListBox");
                }

                foreach (var (index, name, first) in new[]
                {
                    (DesktopTabIndexes.Cost, "Cost", "CostPeriodPresetComboBox"),
                    (DesktopTabIndexes.Audit, "Audit", "AuditSearchBox"),
                    (DesktopTabIndexes.SmartAdvisor, "SmartAdvisor", "SmartAdvisorSearchBox"),
                    (DesktopTabIndexes.Timeline, "Timeline", "TimelineFilterComboBox"),
                    (DesktopTabIndexes.Search, "GlobalSearch", "GlobalSearchTextBox"),
                    (DesktopTabIndexes.UpcomingOverview, "UpcomingOverview", "UpcomingOverviewSearchBox"),
                    (DesktopTabIndexes.OverdueOverview, "OverdueOverview", "OverdueOverviewSearchBox"),
                    (DesktopTabIndexes.Dashboard, "Dashboard", "DashboardRefreshButton")
                })
                {
                    vm.SelectedVehicleTabIndex = index;
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    await CheckTabPair(window, "Open" + name + "WindowButton", first);
                    if (index == DesktopTabIndexes.Cost)
                        await CheckTabPair(window, "CostSearchBox", "CostListBox");
                    if (index == DesktopTabIndexes.SmartAdvisor)
                        await CheckTabPair(window, "SmartAdvisorVehicleFilterBox", "SmartAdvisorListBox");
                }
                await CheckTabPair(window, "DashboardCostListBox", "DashboardTimelineOpenButton");

                vm.SelectedVehicleTabIndex = DesktopTabIndexes.Reminder;
                var modal = new RemindersWindow { DataContext = vm.ReminderWorkspace };
                var closed = modal.ShowDialog(window);
                try
                {
                    // The modal posts its initial workspace focus after the Loaded handler.
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var reminders = modal.GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == "ReminderListBox");
                    Assert.Equal(1, reminders.ItemCount);
                    Assert.True(reminders.IsKeyboardFocusWithin, $"Initial target: {modal.FocusManager?.GetFocusedElement()}");
                    await CheckTabPair(modal, "ReminderSortDescendingCheckBox", "ReminderListBox");
                    await CheckTabPair(modal, "CloseRemindersWindowButton", "ReminderSearchBox");
                }
                finally { modal.Close(); }
                await closed;
            }
            finally { window.Close(); }
            return true;
        }, timeout.Token);
    }

    private static async Task CheckTabPair(Window window, string previousId, string nextId)
    {
        Control Find(string id) => window.GetVisualDescendants().OfType<Control>()
            .Single(c => AutomationProperties.GetAutomationId(c) == id && c.IsEffectivelyVisible);
        var previous = Find(previousId);
        var next = Find(nextId);
        Assert.True(previous is ListBox list ? WorkspaceFocusHelpers.FocusListBox(list) : previous.Focus(NavigationMethod.Tab), previousId);
        SendChord(window, PhysicalKey.Tab, RawInputModifiers.None);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.True(next.IsKeyboardFocusWithin, $"Tab from {previousId} expected {nextId}, got {window.FocusManager?.GetFocusedElement()}");
        SendChord(window, PhysicalKey.Tab, RawInputModifiers.Shift);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.True(previous.IsKeyboardFocusWithin, $"Shift+Tab from {nextId} expected {previousId}, got {window.FocusManager?.GetFocusedElement()}");
    }
}
