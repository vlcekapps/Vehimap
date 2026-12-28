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
    [Fact]
    public async Task Workspace_traversal_returns_to_the_previous_control_in_shell_and_modal()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await session.Dispatch(async () =>
        {
            var data = BuildBaseDataSet();
            data.Reminders.Add(new VehicleReminder("rem", "veh_1", "Service", "01.01.2099", "15", "", ""));
            data.HistoryEntries.Add(new VehicleHistoryEntry("hist", "veh_1", "01.05.2026", "Service", "500", "100", ""));
            data.FuelEntries.Add(new FuelEntry("fuel", "veh_1", "02.05.2026", "550", "30", "1200", true, "Natural 95", ""));
            data.Records.Add(new VehicleRecord("doc", "veh_1", "Doklad", "Test", "", "", "", "", VehicleRecordAttachmentMode.External, "", ""));
            data.MaintenancePlans.Add(new MaintenancePlan("oil", "veh_1", "Oil", "15000", "12", "01.05.2026", "500", true, ""));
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
