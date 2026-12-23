// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Input;
using Vehimap.Application;
using Vehimap.Application.Models;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class MainWindowViewModelEditingTests
{
    [Theory]
    [InlineData("cs-CZ")]
    [InlineData("en-US")]
    public Task Manual_update_actions_fit_and_details_scroll_by_keyboard(string language) =>
        WithFormOwner(async owner =>
        {
            var previous = DesktopLocalization.CurrentCulture.Name;
            try
            {
                DesktopLocalization.Configure(new AppCulturePreferences(language));
                var update = new UpdateCheckResult("2.0.0", "2.0.1", true, "2026-01-02",
                    "https://example.com/notes", "https://example.com/" + new string('a', 250),
                    new string('a', 64), 10000, false, "Update");
                var dialog = new UpdateCheckWindow
                {
                    DataContext = new UpdateDialogViewModel(update, DesktopLocalization.Localizer),
                    Width = 320, Height = 250
                };
                var result = dialog.ShowDialog<UpdateDialogAction>(owner);
                await SettleForm();
                foreach (var name in new[] { "PrimaryActionButton", "AssetActionButton", "CopyDetailsButton", "CloseButton" })
                {
                    var button = dialog.FindControl<Button>(name)!;
                    AssertInViewport(button, dialog);
                    Assert.True(button.IsFocused, name);
                    SendChord(dialog, PhysicalKey.Tab, RawInputModifiers.None);
                    await SettleForm();
                }
                var viewer = dialog.FindControl<ScrollViewer>("UpdateDetailsScrollViewer")!;
                Assert.True(viewer.IsFocused);
                Assert.True(viewer.Viewport.Height >= 32 && viewer.Extent.Width <= viewer.Viewport.Width + 1);
                SendChord(dialog, PhysicalKey.PageDown, RawInputModifiers.None);
                await SettleForm();
                Assert.True(viewer.Offset.Y > 0);
                SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
                Assert.Equal(UpdateDialogAction.Close, await result);
            }
            finally { DesktopLocalization.Configure(new AppCulturePreferences(previous)); }
        });

    [Theory]
    [InlineData("close")]
    [InlineData("escape")]
    [InlineData("button")]
    public Task Update_cancellation_waits_for_cleanup_and_rejects_late_success(string action) =>
        WithFormOwner(async owner =>
        {
            var download = new TaskCompletionSource<UpdateInstallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var model = new UpdateInstallProgressDialogViewModel();
            var token = CancellationToken.None;
            IProgress<UpdateInstallProgress>? progress = null;
            var discarded = false;
            var dialog = new UpdateInstallProgressWindow
            {
                Width = 320, Height = 200, DataContext = model,
                PrepareInstallAsync = (reporter, ct) =>
                {
                    progress = reporter;
                    token = ct;
                    return download.Task;
                }
            };
            var result = dialog.ShowDialog<UpdateInstallResult>(owner);
            await SettleForm();
            var button = dialog.FindControl<Button>("CancelButton")!;
            Assert.True(button.IsFocused);
            AssertInViewport(button, dialog);
            Assert.NotNull(progress);
            progress.Report(new UpdateInstallProgress("Downloading", 10, 100));
            await SettleForm();
            if (action == "close") dialog.Close();
            else SendChord(dialog, action == "escape" ? PhysicalKey.Escape : PhysicalKey.Space, RawInputModifiers.None);
            Assert.True(token.IsCancellationRequested);
            var status = model.StatusMessage;
            progress.Report(new UpdateInstallProgress("Late progress", 100, 100));
            SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
            await SettleForm();
            Assert.False(result.IsCompleted);
            Assert.False(button.IsEnabled);
            Assert.Equal(status, model.StatusMessage);
            Assert.Equal(10, model.ProgressValue);
            download.SetResult(new UpdateInstallResult(true, "Ready", new UpdateInstallPlan(
                "test", "test", "test", "test", 0, "2.0.1") { DiscardStagedFiles = () => discarded = true }));
            var cancelled = await result;
            Assert.True(discarded);
            Assert.True(cancelled.WasCancelled);
            Assert.False(cancelled.IsReady);
            Assert.Null(cancelled.InstallPlan);
            Assert.Equal(10, model.ProgressValue);
        });

    [Fact]
    public Task Update_closed_before_background_dispatch_never_starts_preparation() =>
        WithFormOwner(async owner =>
        {
            var started = false;
            var dialog = new UpdateInstallProgressWindow
            {
                DataContext = new UpdateInstallProgressDialogViewModel(),
                PrepareInstallAsync = (_, _) =>
                {
                    started = true;
                    return Task.FromResult(new UpdateInstallResult(false, "Failed", null));
                }
            };
            var result = dialog.ShowDialog<UpdateInstallResult>(owner);
            dialog.Close();
            Assert.True((await result).WasCancelled);
            Assert.False(started);
        });
}
