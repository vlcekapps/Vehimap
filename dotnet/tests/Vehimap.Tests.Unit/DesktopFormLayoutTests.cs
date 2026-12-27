// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData("vehicle", "VehicleEditorNameBox", "Vehicle")]
    [InlineData("history", "HistoryEditorDateBox", "History")]
    [InlineData("fuel", "FuelEditorDateBox", "Fuel")]
    [InlineData("reminder", "ReminderEditorTitleBox", "Reminder")]
    [InlineData("maintenance", "MaintenanceEditorTitleBox", "Maintenance")]
    [InlineData("record", "RecordEditorTitleBox", "Record")]
    [InlineData("repair", "RepairTitleBox", "Repair")]
    public Task Form_layout_preserves_drafts_focus_and_actions_across_resizes(string kind, string target, string prefix) =>
        WithFormOwner(async owner =>
        {
            var root = new VehimapDataRoot(_tempRoot, Directory.CreateDirectory(Path.Combine(_tempRoot, "data")).FullName, true);
            var vm = CreateViewModel(root, new MutableStubLegacyDataStore(BuildBaseDataSet(), cloneOnLoad: true));
            var (editor, _) = PrepareDialog(kind, vm);
            var result = editor.ShowDialog<bool>(owner);
            await SettleForm();
            var first = editor.FindControl<Control>(kind switch
            {
                "maintenance" => "MaintenanceTemplateComboBox",
                "record" => "RecordEditorTypeBox",
                _ => target
            })!;
            Assert.True(first.IsFocused);
            var draftField = editor.FindControl<TextBox>(target)!;
            var draft = draftField.Text;
            Assert.False(string.IsNullOrWhiteSpace(draft));
            var fields = FormSection(editor, "form-fields");
            var groups = fields.GetVisualDescendants().OfType<Grid>()
                .Where(g => g.Classes.Contains("form-columns")).ToArray();
            var last = fields.GetVisualDescendants().OfType<TextBox>().Last(t => t.IsEffectivelyVisible && t.IsEffectivelyEnabled);
            Assert.True(last.Focus(NavigationMethod.Tab));
            await SettleForm();
            foreach (var size in new[] { new Size(440, 210), new Size(900, 600), new Size(340, 200) })
            {
                editor.Width = size.Width;
                editor.Height = size.Height;
                await SettleForm();
                Assert.Equal(size, editor.ClientSize);
                Assert.All(groups, g => Assert.Equal(size.Width < 620, g.ColumnDefinitions.Count == 1));
                Assert.True(last.IsFocused);
                Assert.Equal(draft, draftField.Text);
                CheckFormBounds(editor, last);
                foreach (var action in new[] { "Save", "Cancel" })
                {
                    var button = editor.GetVisualDescendants().OfType<Button>().Single(b =>
                        AutomationProperties.GetAutomationId(b) == $"{action}{prefix}Button");
                    AssertInViewport(button, editor);
                }
            }

            Assert.True(first.Focus(NavigationMethod.Tab));
            await SettleForm();
            CheckFormBounds(editor, first);
            SendChord(editor, PhysicalKey.Tab, RawInputModifiers.Shift);
            await SettleForm();
            Assert.True(editor.FindControl<Button>($"Cancel{prefix}Button")!.IsFocused);
            SendChord(editor, PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(await result);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Form_layout_settings_shows_the_first_invalid_field_and_keeps_the_requested_action(bool backup) =>
        WithFormOwner(async owner =>
        {
            var settings = SettingsDialogViewModel.FromSnapshot(
                new DesktopSupportedSettingsSnapshot(30, 30, 31, 1000, false, false, true, true, 7, 10), new string('A', 500));
            settings.GreenCardReminderDays = "-1";
            settings.AutomaticBackupKeepCount = "0";
            var dialog = new SettingsWindow { DataContext = settings, Width = 360, Height = 210 };
            var result = dialog.ShowDialog<SettingsDialogResult?>(owner);
            await SettleForm();
            var key = backup ? PhysicalKey.B : PhysicalKey.S;
            foreach (var name in new[] { "GreenCardReminderDaysBox", "AutomaticBackupKeepCountBox" })
            {
                SendChord(dialog, key, RawInputModifiers.Control);
                await SettleForm();
                Assert.False(result.IsCompleted);
                Assert.False(string.IsNullOrWhiteSpace(settings.StatusMessage));
                var invalid = dialog.FindControl<TextBox>(name)!;
                Assert.True(invalid.IsFocused, name);
                CheckFormBounds(dialog, invalid);
                invalid.Text = "15";
            }
            SendChord(dialog, key, RawInputModifiers.Control);
            var saved = await result;
            Assert.NotNull(saved);
            Assert.Equal(backup, saved.CreateBackupNow);
            Assert.Equal(15, saved.Snapshot.GreenCardReminderDays);
            Assert.Equal(15, saved.Snapshot.AutomaticBackupKeepCount);
        });

    [Fact]
    public Task Form_layout_only_adds_a_tab_stop_for_overflowing_messages() =>
        WithFormOwner(async owner =>
        {
            var settings = SettingsDialogViewModel.FromSnapshot(
                new DesktopSupportedSettingsSnapshot(30, 30, 31, 1000, false, false, true, true, 7, 10), "Ready");
            settings.StatusMessage = "Ready";
            var dialog = new SettingsWindow { DataContext = settings, Width = 360, Height = 210 };
            var result = dialog.ShowDialog<SettingsDialogResult?>(owner);
            await SettleForm();
            var message = FormSection(dialog, "form-message");
            var backup = dialog.FindControl<Button>("CreateAutomaticBackupButton")!;
            var save = dialog.FindControl<Button>("SaveSettingsButton")!;
            Assert.False(message.IsTabStop);
            Assert.True(backup.Focus(NavigationMethod.Tab));
            SendChord(dialog, PhysicalKey.Tab, RawInputModifiers.None);
            Assert.True(save.IsFocused);

            settings.StatusMessage = string.Join(Environment.NewLine, Enumerable.Repeat("Long message", 20));
            await SettleForm();
            Assert.True(message.IsTabStop);
            SendChord(dialog, PhysicalKey.Tab, RawInputModifiers.Shift);
            Assert.True(message.IsFocused);
            SendChord(dialog, PhysicalKey.PageDown, RawInputModifiers.None);
            await SettleForm();
            Assert.True(message.Offset.Y > 0);
            SendChord(dialog, PhysicalKey.Tab, RawInputModifiers.None);
            Assert.True(save.IsFocused);
            settings.StatusMessage = "Ready";
            await SettleForm();
            Assert.False(message.IsTabStop);
            SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Null(await result);
        });

    [Fact]
    public Task Form_layout_maintenance_error_and_date_remain_visible_with_a_long_description() =>
        WithFormOwner(async owner =>
        {
            var model = new MaintenanceCompletionDialogViewModel(new string('V', 300), new string('P', 300),
                new string('S', 300), true, "invalid", "1234");
            var dialog = new MaintenanceCompletionWindow { DataContext = model, Width = 360, Height = 210 };
            var result = dialog.ShowDialog<MaintenanceCompletionDialogResult?>(owner);
            await SettleForm();
            var field = dialog.FindControl<TextBox>("MaintenanceCompletionDateBox")!;
            Assert.True(field.IsFocused);
            CheckFormBounds(dialog, field);
            Assert.True(dialog.FindControl<Button>("SaveMaintenanceCompletionButton")!.Focus());
            SendChord(dialog, PhysicalKey.S, RawInputModifiers.Control);
            await SettleForm();
            Assert.False(result.IsCompleted);
            Assert.True(field.IsFocused);
            Assert.NotEmpty(model.ErrorMessage);
            CheckFormBounds(dialog, field);
            SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Null(await result);
        });

    [Theory]
    [InlineData("settings")]
    [InlineData("maintenance")]
    [InlineData("bundle")]
    public Task Only_closing_the_form_itself_cancels_the_dialog(string kind) =>
        WithFormOwner(async owner =>
        {
            Window dialog = kind switch
            {
                "settings" => new SettingsWindow { DataContext = SettingsDialogViewModel.FromSnapshot(
                    new DesktopSupportedSettingsSnapshot(30, 30, 31, 1000, false, false, true, true, 7, 10), "Ready") },
                "maintenance" => new MaintenanceCompletionWindow { DataContext =
                    new MaintenanceCompletionDialogViewModel("Car", "Service", "Ready", true, "2.9.2026", "1234") },
                _ => new VehicleStarterBundleWindow()
            };
            var result = dialog.ShowDialog(owner);
            try
            {
                await SettleForm();
                owner.Close();
                Assert.True(dialog.IsVisible && owner.IsVisible);
                Assert.False(result.IsCompleted);
                SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
                await result.WaitAsync(TimeSpan.FromSeconds(3));
                Assert.True(owner.IsVisible);
            }
            finally { if (dialog.IsVisible) dialog.Close(); }
        });

    private static async Task WithFormOwner(Func<Window, Task> test)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(MainWindowViewModelEditingTests));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await session.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            try { await test(owner); }
            finally { owner.Close(); }
            return true;
        }, timeout.Token);
    }

    private static async Task SettleForm() =>
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

    private static ScrollViewer FormSection(Window dialog, string name) =>
        dialog.GetVisualDescendants().OfType<ScrollViewer>().Single(v => v.Classes.Contains(name));

    private static void CheckFormBounds(Window dialog, Control field)
    {
        var fields = FormSection(dialog, "form-fields");
        var status = FormSection(dialog, "form-message");
        Assert.True(fields.Viewport.Height >= 32, $"Field viewport {fields.Viewport}");
        Assert.True(fields.Extent.Width <= fields.Viewport.Width + 1);
        AssertInViewport(fields, dialog);
        AssertInViewport(status, dialog);
        AssertInViewport(field, fields, allowTallField: true);
    }

    private static void AssertInViewport(Control control, Control viewport, bool allowTallField = false)
    {
        var point = control.TranslatePoint(default, viewport)!.Value;
        var height = control.Bounds.Height;
        var visible = Math.Min(point.Y + height, viewport.Bounds.Height) - Math.Max(0, point.Y);
        Assert.True(control.IsEffectivelyVisible && control.Bounds.Width > 0 && height > 0
            && point.X >= -1 && point.X + control.Bounds.Width <= viewport.Bounds.Width + 1
            && visible >= (allowTallField ? Math.Min(height, viewport.Bounds.Height) : height) - 1,
            $"{control.Name ?? control.GetType().Name} at {point} size {control.Bounds.Size} is outside {viewport.Bounds.Size}");
    }
}
