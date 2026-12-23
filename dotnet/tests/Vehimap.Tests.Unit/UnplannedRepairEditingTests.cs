// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Services;
using Vehimap.Desktop.Views;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData("cs-CZ", "Zaznamenat neplánovanou opravu", "Provedená oprava", "9.9.2026", "100", "2500,50", "100")]
    [InlineData("en-US", "Record an unplanned repair", "Repair carried out", "9/9/2026", "100", "2,500.50", "161")]
    public async Task Unplanned_repair_saves_once_to_history_costs_and_service_book_without_changing_plans(
        string language, string heading, string label, string date, string odometer, string cost, string canonicalOdometer)
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        Directory.CreateDirectory(root.DataPath);
        var data = BuildBaseDataSet();
        var english = language == "en-US";
        ConfigureNumberFormatAndUnits(data, language, english ? "comma" : "none", english ? "dot" : "comma", english ? "mi" : "km", "l");
        var plan = new MaintenancePlan("plan_1", "veh_1", "Pravidelný servis", "10000", "12", "01.01.2026", "50", true, "Vlastní poznámka");
        data.MaintenancePlans.Add(plan);
        var store = new MutableStubLegacyDataStore(data);
        var viewModel = CreateViewModel(root, store);
        var editor = viewModel.HistoryWorkspace;
        var requests = new List<WorkspaceEditorDialogRequest>();
        viewModel.WorkspaceEditorDialogRequested += (_, request) => requests.Add(request);
        var targets = new List<DesktopFocusTarget>();
        viewModel.FocusRequested += targets.Add;
        Assert.True(editor.RecordUnplannedRepairCommand.CanExecute(null));

        editor.RecordUnplannedRepairCommand.Execute(null);

        Assert.Equal(new WorkspaceEditorDialogRequest(WorkspaceEditorKind.History, DesktopFocusTarget.RecordUnplannedRepairAction), Assert.Single(requests));
        Assert.Equal(DesktopTabIndexes.History, viewModel.SelectedVehicleTabIndex);
        Assert.True(editor.IsEditingHistory);
        Assert.True(editor.IsRecordingUnplannedRepair);
        Assert.Equal(heading, editor.HistoryEditorHeading);
        Assert.Equal(label, editor.HistoryEditorTypeLabel);
        Assert.Equal(label, editor.HistoryEditorTypeName);
        Assert.Equal(english ? "unplanned repair" : "neplánovaná oprava", viewModel.GetPendingEditLabel());
        Assert.Empty(editor.HistoryEditorType);
        Assert.False(editor.RecordUnplannedRepairCommand.CanExecute(null));
        Assert.False(viewModel.CreateMaintenanceCommand.CanExecute(null));
        editor.HistoryEditorDate = date;
        editor.HistoryEditorType = "Výměna prasklé pružiny";
        editor.HistoryEditorOdometer = odometer;
        editor.HistoryEditorCost = cost;
        editor.HistoryEditorNote = "Přední pravá pružina; oprava po poruše.";

        await viewModel.SaveHistoryCommand.ExecuteAsync(null);

        var saved = Assert.Single(store.CurrentDataSet.HistoryEntries);
        Assert.Equal("veh_1", saved.VehicleId);
        Assert.Equal("09.09.2026", saved.EventDate);
        Assert.Equal("Výměna prasklé pružiny", saved.EventType);
        Assert.Equal(canonicalOdometer, saved.Odometer);
        Assert.Equal("2500.5", saved.Cost);
        Assert.Equal("Přední pravá pružina; oprava po poruše.", saved.Note);
        Assert.Equal(plan, Assert.Single(store.CurrentDataSet.MaintenancePlans));
        Assert.Empty(store.CurrentDataSet.Records);
        Assert.Empty(store.CurrentDataSet.Reminders);
        Assert.False(editor.IsEditingHistory);
        Assert.False(editor.IsRecordingUnplannedRepair);
        Assert.Equal(saved.Id, editor.SelectedHistory?.Id);
        Assert.Equal(DesktopFocusTarget.RecordUnplannedRepairAction, targets.Last());
        Assert.Equal(english
            ? "The unplanned repair was saved."
            : "Neplánovaná oprava byla uložena.", editor.HistoryEditorStatus);

        var analysis = new LegacyCostAnalysisService().BuildPeriodSummary(store.CurrentDataSet, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(2500.5m, analysis.TotalCost);
        var book = new LegacyServiceBookService().BuildVehicleServiceBook(store.CurrentDataSet, "veh_1", new DateOnly(2026, 9, 9));
        Assert.Equal(saved.Id, Assert.Single(book.HistoryEntries).Id);
        Assert.Equal(saved.EventType, book.HistoryEntries[0].EventType);
        Assert.Equal(2500.5m, book.TotalHistoryCost);

        // Reopening is ordinary history editing, not a second repair record or a service-plan completion.
        viewModel.EditSelectedHistoryCommand.Execute(null);
        Assert.False(editor.IsRecordingUnplannedRepair);
        Assert.Equal(english ? "History entry date" : "Datum historického záznamu", editor.HistoryEditorDateName);
        Assert.Equal(english ? "History entry cost" : "Cena historického záznamu", editor.HistoryEditorCostName);
        Assert.Equal(saved.EventType, editor.HistoryEditorType);
        await viewModel.SaveHistoryCommand.ExecuteAsync(null);
        Assert.Equal(saved, Assert.Single(store.CurrentDataSet.HistoryEntries));
        Assert.Equal(plan, Assert.Single(store.CurrentDataSet.MaintenancePlans));

        var sqlite = new SqliteVehimapDataStore();
        await sqlite.SaveAsync(root, store.CurrentDataSet);
        var reloaded = await sqlite.LoadAsync(root);
        Assert.Equal(saved, Assert.Single(reloaded.HistoryEntries));
        Assert.Equal(plan, Assert.Single(reloaded.MaintenancePlans));
        Assert.Empty(Directory.GetFiles(root.DataPath, "*.tsv"));
        Assert.False(File.Exists(Path.Combine(root.DataPath, "settings.ini")));
    }

    [Theory]
    [InlineData("cs-CZ", "km")]
    [InlineData("en-US", "mi")]
    public Task Unplanned_repair_dialog_uses_repair_terms_for_visible_labels_and_automation(string language, string unit) =>
        WithFormOwner(async owner =>
        {
            var data = BuildBaseDataSet();
            var english = language == "en-US";
            ConfigureNumberFormatAndUnits(data, language, "none", english ? "dot" : "comma", unit, "l");
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var vm = CreateViewModel(root, new MutableStubLegacyDataStore(data));
            vm.RecordUnplannedRepairCommand.Execute(null);
            var window = new HistoryEditorWindow { DataContext = vm.HistoryWorkspace };
            var result = window.ShowDialog<bool>(owner);
            await SettleForm();

            var controls = window.GetVisualDescendants().OfType<Control>().ToArray();
            string? Name(string id) => AutomationProperties.GetName(
                Assert.Single(controls, c => AutomationProperties.GetAutomationId(c) == id));
            Assert.Equal(english ? "Repair date" : "Datum opravy", window.FindControl<TextBlock>("HistoryEditorDateLabel")!.Text);
            Assert.Equal(english ? "Repair cost" : "Cena opravy", window.FindControl<TextBlock>("HistoryEditorCostLabel")!.Text);
            Assert.Equal(english ? "Repair note" : "Poznámka k opravě", window.FindControl<TextBlock>("HistoryEditorNoteLabel")!.Text);
            Assert.Equal(english ? "Unplanned repair date" : "Datum neplánované opravy", Name("HistoryEditorDateBox"));
            Assert.Equal(english ? "Unplanned repair cost" : "Cena neplánované opravy", Name("HistoryEditorCostBox"));
            Assert.Equal(english ? "Note about the unplanned repair" : "Poznámka k neplánované opravě", Name("HistoryEditorNoteBox"));
            Assert.Equal(english ? "Odometer at the time of the unplanned repair in mi" : "Stav tachometru při neplánované opravě v km",
                Name("HistoryEditorOdometerBox"));
            Assert.Equal(english ? "Save unplanned repair" : "Uložit neplánovanou opravu", Name("SaveHistoryButton"));
            Assert.Equal(english ? "Cancel recording the unplanned repair" : "Zrušit zadávání neplánované opravy", Name("CancelHistoryButton"));
            Assert.Equal(english ? "Unplanned repair details" : "Údaje o neplánované opravě", Name("HistoryEditorScrollViewer"));
            Assert.Contains("Ctrl+S", AutomationProperties.GetHelpText(window));
            Assert.Contains("Escape", AutomationProperties.GetHelpText(window));

            foreach (var control in controls.Prepend(window))
            {
                foreach (var text in new[] { AutomationProperties.GetName(control), AutomationProperties.GetHelpText(control) })
                    Assert.DoesNotContain("histor", text ?? "", StringComparison.OrdinalIgnoreCase);
            }

            var editor = vm.HistoryWorkspace;
            await vm.SaveHistoryCommand.ExecuteAsync(null);
            Assert.Contains(english ? "repair date" : "datum opravy", editor.HistoryEditorStatus);
            editor.HistoryEditorDate = english ? "9/9/2026" : "9.9.2026";
            editor.HistoryEditorType = "Pružina";
            editor.HistoryEditorOdometer = "invalid";
            await vm.SaveHistoryCommand.ExecuteAsync(null);
            Assert.Contains(english ? "repair in mi" : "opravě v km", editor.HistoryEditorStatus);
            editor.HistoryEditorOdometer = "";
            editor.HistoryEditorCost = "-1";
            await vm.SaveHistoryCommand.ExecuteAsync(null);
            Assert.Contains(english ? "repair cost" : "cenu opravy", editor.HistoryEditorStatus);
            window.Close();
            Assert.False(await result);
        });

    [Theory]
    [InlineData("31.02.2026", "Pružina", "123", DesktopFocusTarget.HistoryEditorDate)]
    [InlineData("09.09.2026", "", "123", DesktopFocusTarget.HistoryEditorType)]
    [InlineData("09.09.2026", "Pružina", "-1", DesktopFocusTarget.HistoryEditorCost)]
    public async Task Unplanned_repair_validation_keeps_dialog_mode_and_does_not_save(
        string date, string description, string cost, DesktopFocusTarget target)
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        Directory.CreateDirectory(root.DataPath);
        var store = new MutableStubLegacyDataStore(BuildBaseDataSet());
        var viewModel = CreateViewModel(root, store);
        viewModel.RecordUnplannedRepairCommand.Execute(null);
        var editor = viewModel.HistoryWorkspace;
        editor.HistoryEditorDate = date;
        editor.HistoryEditorType = description;
        editor.HistoryEditorCost = cost;
        var targets = new List<DesktopFocusTarget>();
        viewModel.FocusRequested += targets.Add;

        await viewModel.SaveHistoryCommand.ExecuteAsync(null);

        Assert.Equal(target, Assert.Single(targets));
        Assert.True(editor.IsEditingHistory);
        Assert.True(editor.IsRecordingUnplannedRepair);
        Assert.Contains(target switch
        {
            DesktopFocusTarget.HistoryEditorDate => "platné datum opravy",
            DesktopFocusTarget.HistoryEditorType => "Popište, jaká oprava byla provedena.",
            DesktopFocusTarget.HistoryEditorCost => "cenu opravy",
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        }, editor.HistoryEditorStatus);
        Assert.Empty(store.CurrentDataSet.HistoryEntries);
    }

    [Fact]
    public void Unplanned_repair_cancel_resets_mode_without_saving_and_rejects_reentry()
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        Directory.CreateDirectory(root.DataPath);
        var store = new MutableStubLegacyDataStore(BuildBaseDataSet());
        var viewModel = CreateViewModel(root, store);
        var editor = viewModel.HistoryWorkspace;
        var requests = new List<WorkspaceEditorDialogRequest>();
        viewModel.WorkspaceEditorDialogRequested += (_, request) => requests.Add(request);
        viewModel.RecordUnplannedRepairCommand.Execute(null);
        editor.HistoryEditorType = "Neuložená oprava";
        viewModel.RecordUnplannedRepairCommand.Execute(null);
        Assert.Single(requests);
        Assert.Equal("Neuložená oprava", editor.HistoryEditorType);
        viewModel.CancelHistoryEditCommand.Execute(null);
        Assert.False(editor.IsEditingHistory);
        Assert.False(editor.IsRecordingUnplannedRepair);
        Assert.Empty(store.CurrentDataSet.HistoryEntries);
        viewModel.CreateHistoryCommand.Execute(null);
        Assert.Equal("Nový historický záznam", editor.HistoryEditorHeading);
        Assert.Equal("Typ historické události", editor.HistoryEditorTypeName);
        Assert.Equal("Poznámka k historickému záznamu", editor.HistoryEditorNoteName);
        Assert.Equal("Uložit historický záznam", editor.HistoryEditorSaveName);
        Assert.Empty(editor.HistoryEditorType);
        viewModel.CancelHistoryEditCommand.Execute(null);
        viewModel.SelectedVehicle = null;
        Assert.False(viewModel.RecordUnplannedRepairCommand.CanExecute(null));
        var count = requests.Count;
        viewModel.RecordUnplannedRepairCommand.Execute(null);
        Assert.Equal(count, requests.Count);
    }

    [Fact]
    public async Task Unplanned_repair_failed_save_keeps_inputs_and_can_be_retried_without_duplicate()
    {
        var root = new VehimapDataRoot(_tempRoot, Path.Combine(_tempRoot, "data"), true);
        Directory.CreateDirectory(root.DataPath);
        var store = new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true) { SaveException = new IOException("Test failure") };
        var viewModel = CreateViewModel(root, store);
        viewModel.RecordUnplannedRepairCommand.Execute(null);
        var editor = viewModel.HistoryWorkspace;
        editor.HistoryEditorDate = "09.09.2026";
        editor.HistoryEditorType = "Oprava pružiny";
        await viewModel.SaveHistoryCommand.ExecuteAsync(null);
        Assert.True(editor.IsEditingHistory);
        Assert.True(editor.IsRecordingUnplannedRepair);
        Assert.Equal("Oprava pružiny", editor.HistoryEditorType);
        Assert.StartsWith("Neplánovanou opravu se nepodařilo uložit", editor.HistoryEditorStatus);
        Assert.Equal("Cena neplánované opravy", editor.HistoryEditorCostName);
        Assert.Empty(store.CurrentDataSet.HistoryEntries);
        store.SaveException = null;
        await viewModel.SaveHistoryCommand.ExecuteAsync(null);
        Assert.Single(store.CurrentDataSet.HistoryEntries);
        Assert.False(editor.IsEditingHistory);
    }
}
