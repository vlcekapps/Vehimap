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
using Vehimap.Domain.Models;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Fact]
    public async Task Dashboard_F2_edits_the_focused_lists_vehicle_and_returns_to_that_list()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await session.Dispatch(async () =>
        {
            var data = BuildBaseDataSet();
            data.Vehicles.Add(data.Vehicles[0] with { Id = "veh_2", Name = "Transit", Plate = "" });
            data.Reminders.Add(new VehicleReminder("rem", "veh_2", "Service", "01.01.2099", "15", "", ""));
            var store = new MutableStubLegacyDataStore(data, cloneOnLoad: true);
            var vm = CreateViewModel(new VehimapDataRoot(_tempRoot, _tempRoot, true), store);
            var shell = new MainWindow { DataContext = vm };
            shell.Show();
            try
            {
                vm.SelectedVehicleTabIndex = DesktopTabIndexes.Dashboard;
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var dashboard = vm.DashboardWorkspace;
                dashboard.SelectedDashboardCostVehicle = dashboard.CostVehicles.Single(v => v.VehicleId == "veh_1");
                dashboard.SelectedDashboardTimelineItem = dashboard.DashboardUpcomingTimeline.Single(v => v.EntryId == "rem");
                dashboard.SelectedDashboardAuditItem = dashboard.AuditItems.First(v => v.VehicleId == "veh_2");
                var edit = shell.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DashboardEditVehicleButton");
                foreach (var (listName, expected) in new[]
                {
                    ("DashboardTimelineListBox", "Transit"),
                    ("DashboardCostListBox", "Milena"),
                    ("DashboardAuditListBox", "Transit")
                })
                {
                    var list = shell.GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == listName);
                    Assert.True(WorkspaceFocusHelpers.FocusListBox(list),
                        $"{listName} tab={vm.SelectedVehicleTabIndex} visible={list.IsEffectivelyVisible} count={list.ItemCount} selected={list.SelectedIndex}");
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    Assert.Contains(expected, AutomationProperties.GetName(edit));
                    SendChord(shell, PhysicalKey.F2, RawInputModifiers.None);
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    var editor = Assert.IsType<VehicleEditorWindow>(Assert.Single(shell.OwnedWindows));
                    Assert.Equal(expected, vm.VehicleDetailWorkspace.VehicleEditorName);
                    SendChord(editor, PhysicalKey.Escape, RawInputModifiers.None);
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                    Assert.Empty(shell.OwnedWindows);
                    Assert.True(list.IsKeyboardFocusWithin, listName);
                }
                Assert.Equal(0, store.SaveCalls);

                var dates = shell.GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == "DashboardTimelineListBox");
                Assert.True(WorkspaceFocusHelpers.FocusListBox(dates));
                SendChord(shell, PhysicalKey.F2, RawInputModifiers.None);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var saveEditor = Assert.IsType<VehicleEditorWindow>(Assert.Single(shell.OwnedWindows));
                vm.VehicleDetailWorkspace.VehicleEditorName = "Transit II";
                SendChord(saveEditor, PhysicalKey.S, RawInputModifiers.Control);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.Empty(shell.OwnedWindows);
                Assert.Equal(1, store.SaveCalls);
                Assert.Equal(DesktopTabIndexes.Dashboard, vm.SelectedVehicleTabIndex);
                Assert.Equal("rem", dashboard.SelectedDashboardTimelineItem?.EntryId);
                Assert.Contains("Transit II", AutomationProperties.GetName(edit));
                Assert.True(dates.IsKeyboardFocusWithin);

                SendChord(shell, PhysicalKey.H, RawInputModifiers.Control);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.Empty(shell.OwnedWindows);
                Assert.Equal(DesktopTabIndexes.History, vm.SelectedVehicleTabIndex);
                Assert.Equal("veh_2", vm.SelectedVehicle?.Id);

                vm.SelectedVehicleTabIndex = DesktopTabIndexes.Dashboard;
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.True(WorkspaceFocusHelpers.FocusListBox(dates));
                SendChord(shell, PhysicalKey.R, RawInputModifiers.Control);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.Empty(shell.OwnedWindows);
                Assert.Equal(DesktopTabIndexes.Dashboard, vm.SelectedVehicleTabIndex);
                Assert.Equal(Desktop.Localization.DesktopLocalization.GetString("WorkspaceStatus.DashboardRefreshed"), vm.ShellStatus);
                Assert.True(dates.IsKeyboardFocusWithin);
                Assert.Equal("rem", dashboard.SelectedDashboardTimelineItem?.EntryId);

                vm.SelectedVehicle = vm.Vehicles.Single(v => v.Id == "veh_1");
                dashboard.SelectedDashboardTimelineItem = dashboard.DashboardUpcomingTimeline.Single(v => v.EntryId == "rem");
                Assert.True(WorkspaceFocusHelpers.FocusListBox(dates));
                var vehicles = shell.FindControl<ListBox>("VehicleListBox")!;
                Assert.True(vehicles.Focus());
                SendChord(shell, PhysicalKey.F2, RawInputModifiers.None);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var vehicleEditor = Assert.IsType<VehicleEditorWindow>(Assert.Single(shell.OwnedWindows));
                Assert.Equal("Milena", vm.VehicleDetailWorkspace.VehicleEditorName);
                SendChord(vehicleEditor, PhysicalKey.Escape, RawInputModifiers.None);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.True(vehicles.IsKeyboardFocusWithin);

                var search = shell.FindControl<TextBox>("VehicleSearchBox")!;
                Assert.True(search.Focus());
                search.Text = "no matching vehicle";
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.Empty(vm.Vehicles);
                Assert.True(search.IsKeyboardFocusWithin);
                Assert.Equal(DesktopTabIndexes.Dashboard, vm.SelectedVehicleTabIndex);
                Assert.Contains(dashboard.DashboardUpcomingTimeline, v => v.EntryId == "rem");
            }
            finally { shell.Close(); }
            return true;
        }, timeout.Token);
    }
}
