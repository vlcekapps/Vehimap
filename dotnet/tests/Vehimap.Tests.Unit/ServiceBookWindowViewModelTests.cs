// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Vehimap.Application.Models;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class ServiceBookWindowViewModelTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Keyboard_focus_and_open_follow_the_current_service_book_section(bool empty)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await session.Dispatch(async () =>
        {
            var history = new ServiceBookItemViewModel("v", "History", "h", "History", "First", "", "", "");
            var maintenance = history with { EntityKind = "Maintenance", EntityId = "m", Primary = "Plan" };
            var record = history with { EntityKind = "Record", EntityId = "r", Primary = "Document" };
            string? opened = null;
            var model = new ServiceBookWindowViewModel(CreateSummary(),
                empty ? [] : [history], empty ? [] : [maintenance], empty ? [] : [record],
                item => { opened = item?.EntityId; return true; }, _ => Task.FromResult("Saved"));
            var window = new ServiceBookWindow { DataContext = model };
            window.Show();
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                if (empty)
                {
                    var export = window.FindControl<Button>("ExportServiceBookHtmlButton")!;
                    Assert.True(export.IsFocused);
                    Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(export)));
                    Press(PhysicalKey.S, RawInputModifiers.Control);
                    Assert.Equal("Saved", model.StatusText);
                    Press(PhysicalKey.Escape);
                    Assert.False(window.IsVisible);
                    Assert.Null(opened);
                }
                else
                {
                    CheckSection("History", history);
                    Press(PhysicalKey.Tab);
                    CheckSection("Maintenance", maintenance);
                    Press(PhysicalKey.Tab);
                    CheckSection("Record", record);
                    Press(PhysicalKey.Tab, RawInputModifiers.Shift);
                    CheckSection("Maintenance", maintenance);
                    Press(PhysicalKey.Enter);
                    Assert.Equal("m", opened);
                    Assert.False(window.IsVisible);
                }
            }
            finally
            {
                if (window.IsVisible) window.Close();
            }
            return true;

            void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
            {
                window.KeyPressQwerty(key, modifiers);
                if (window.IsVisible) window.KeyReleaseQwerty(key, modifiers);
            }

            void CheckSection(string section, ServiceBookItemViewModel item)
            {
                var list = window.FindControl<ListBox>($"ServiceBook{section}ListBox")!;
                Assert.True(list.IsKeyboardFocusWithin, section);
                Assert.Same(item, model.SelectedServiceBookItem);
                Assert.Equal(item.AccessibleLabel, model.SelectedItemDetail);
            }
        }, timeout.Token);
    }

    [Fact]
    public void Clearing_the_selection_disables_open_and_updates_detail()
    {
        var item = new ServiceBookItemViewModel("v", "History", "h", "History", "First", "", "", "");
        var model = new ServiceBookWindowViewModel(CreateSummary(), [item], [], [], _ => true, _ => Task.FromResult(""));
        var changes = new List<string?>();
        model.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        var refreshed = false;
        model.OpenSelectedServiceBookItemCommand.CanExecuteChanged += (_, _) => refreshed = true;
        model.SelectedHistoryItem = null;
        Assert.True(refreshed);
        Assert.False(model.OpenSelectedServiceBookItemCommand.CanExecute(null));
        Assert.Contains(nameof(model.SelectedItemDetail), changes);
    }

    [Fact]
    public void Service_book_item_should_expose_human_readable_accessible_label()
    {
        var item = new ServiceBookItemViewModel(
            "veh_1",
            "Historie",
            "hist_1",
            "Historie a servis",
            "01.04.2026",
            "Servis",
            "Tachometr 120000 km.",
            "Cena 2500 Kč");

        Assert.Equal(item.AccessibleLabel, item.ToString());
        Assert.Contains("Historie a servis", item.AccessibleLabel);
        Assert.Contains("Servis", item.AccessibleLabel);
        Assert.DoesNotContain(nameof(ServiceBookItemViewModel), item.AccessibleLabel);
    }

    [Fact]
    public void Open_selected_item_should_call_navigation_and_request_close()
    {
        var openedItemId = string.Empty;
        var closeRequested = false;
        var item = new ServiceBookItemViewModel(
            "veh_1",
            "Historie",
            "hist_1",
            "Historie a servis",
            "01.04.2026",
            "Servis",
            "Tachometr 120000 km.",
            "Cena 2500 Kč");
        var model = new ServiceBookWindowViewModel(
            CreateSummary(),
            [item],
            [],
            [],
            selected =>
            {
                openedItemId = selected?.EntityId ?? string.Empty;
                return true;
            },
            _ => Task.FromResult("Exportováno."));
        model.CloseRequested += () => closeRequested = true;

        model.OpenSelectedServiceBookItemCommand.Execute(null);

        Assert.Equal("hist_1", openedItemId);
        Assert.True(model.DidOpenSelectedItem);
        Assert.True(closeRequested);
        Assert.Contains("otevřena", model.StatusText, StringComparison.CurrentCultureIgnoreCase);
    }

    [Fact]
    public async Task Export_html_command_should_update_status()
    {
        var model = new ServiceBookWindowViewModel(
            CreateSummary(),
            [],
            [],
            [],
            _ => false,
            _ => Task.FromResult("Servisní knížka byla uložena."));

        await model.ExportHtmlCommand.ExecuteAsync(null);

        Assert.Equal("Servisní knížka byla uložena.", model.StatusText);
    }

    [Fact]
    public void Cost_summary_should_use_selected_currency()
    {
        var model = new ServiceBookWindowViewModel(
            CreateSummary(),
            [],
            [],
            [],
            _ => false,
            _ => Task.FromResult("Exportováno."),
            supportedSettings: new DesktopSupportedSettingsSnapshot(
                30,
                30,
                31,
                1000,
                false,
                false,
                false,
                false,
                1,
                30,
                "en-US",
                "comma",
                "dot",
                "mi",
                "us_gal",
                "USD"));

        Assert.Contains("$2,500.00", model.CostSummary);
        Assert.DoesNotContain("Kč", model.CostSummary);
    }

    private static ServiceBookSummary CreateSummary() => new(
        "veh_1",
        "Milena",
        "Osobní vozidla",
        "Škoda 120L",
        "1AB2345",
        "120000 km",
        2500m,
        "Záznamy historie: 1. Servisní plány: 0. Servisní doklady: 0.",
        [],
        [],
        []);
}
