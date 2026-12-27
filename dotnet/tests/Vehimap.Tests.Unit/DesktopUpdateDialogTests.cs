// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.VisualTree;
using Vehimap.Application;
using Vehimap.Application.Models;
using Vehimap.Desktop.Localization;
using Vehimap.Desktop.Services;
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
                // Start on a non-destructive action even when the primary action would install.
                foreach (var name in new[] { "CopyDetailsButton", "CloseButton" })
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
                foreach (var name in new[] { "PrimaryActionButton", "AssetActionButton", "CopyDetailsButton" })
                {
                    SendChord(dialog, PhysicalKey.Tab, RawInputModifiers.None);
                    await SettleForm();
                    var button = dialog.FindControl<Button>(name)!;
                    AssertInViewport(button, dialog);
                    Assert.True(button.IsFocused, name);
                }
                SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
                Assert.Equal(UpdateDialogAction.Close, await result);
            }
            finally { DesktopLocalization.Configure(new AppCulturePreferences(previous)); }
        });

    [Theory]
    [InlineData("close")]
    [InlineData("escape")]
    [InlineData("button")]
    [InlineData("caller")]
    public Task Pending_update_check_can_be_cancelled_before_the_server_responds(string action) =>
        WithFormOwner(async owner =>
        {
            using var caller = new CancellationTokenSource();
            var pending = new TaskCompletionSource<UpdateDialogViewModel>(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = CancellationToken.None;
            var check = new AvaloniaAppShellDialogService().ShowUpdateCheckAsync(owner, token =>
            {
                request = token;
                return pending.Task;
            }, caller.Token);
            await SettleForm();
            var dialog = Assert.IsType<UpdateCheckWindow>(Assert.Single(owner.OwnedWindows));
            var button = dialog.FindControl<Button>("CancelCheckButton")!;
            Assert.True(button.IsFocused);
            AssertInViewport(button, dialog);
            Assert.Equal(DesktopLocalization.Localizer.GetString("UpdateCheck.Cancel"), AutomationProperties.GetName(button));
            Assert.False(dialog.FindControl<Button>("CopyDetailsButton")!.IsEffectivelyVisible);
            Assert.False(dialog.FindControl<Button>("PrimaryActionButton")!.IsEffectivelyVisible);
            if (action == "caller") caller.Cancel();
            else if (action == "close") dialog.Close();
            else SendChord(dialog, action == "escape" ? PhysicalKey.Escape : PhysicalKey.Space, RawInputModifiers.None);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.WaitAsync(TimeSpan.FromSeconds(3)));
            Assert.True(request.IsCancellationRequested);
            Assert.False(dialog.IsVisible);
            pending.SetResult(AvailableUpdate());
            await SettleForm();
            Assert.Empty(owner.OwnedWindows);
            Assert.True(Assert.IsType<UpdateDialogViewModel>(dialog.DataContext).IsChecking);
        });

    [Fact]
    public Task Checking_and_results_share_one_window_and_never_focus_install_automatically() =>
        WithFormOwner(async owner =>
        {
            var pending = new TaskCompletionSource<UpdateDialogViewModel>(TaskCreationOptions.RunContinuationsAsynchronously);
            var check = new AvaloniaAppShellDialogService().ShowUpdateCheckAsync(owner, _ => pending.Task, default);
            await SettleForm();
            var dialog = Assert.IsType<UpdateCheckWindow>(Assert.Single(owner.OwnedWindows));
            Assert.True(dialog.FindControl<Button>("CancelCheckButton")!.IsFocused);
            var ready = AvailableUpdate();
            var displayed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            dialog.DataContextChanged += (_, _) => displayed.TrySetResult();
            pending.SetResult(ready);
            await displayed.Task.WaitAsync(TimeSpan.FromSeconds(3));
            await SettleForm();
            Assert.Same(dialog, Assert.Single(owner.OwnedWindows));
            Assert.False(dialog.FindControl<Button>("CancelCheckButton")!.IsEffectivelyVisible);
            Assert.True(dialog.FindControl<Button>("CopyDetailsButton")!.IsFocused);
            Assert.True(dialog.FindControl<Button>("PrimaryActionButton")!.IsEffectivelyVisible);
            var summary = Assert.Single(dialog.GetVisualDescendants().OfType<TextBlock>(),
                control => AutomationProperties.GetAutomationId(control) == "UpdateSummaryText");
            Assert.Equal(ready.Summary, AutomationProperties.GetName(summary));
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(summary));
            SendChord(dialog, PhysicalKey.Escape, RawInputModifiers.None);
            var (action, result) = await check;
            Assert.Equal(UpdateDialogAction.Close, action);
            Assert.Same(ready.Result, result);
        });

    private static UpdateDialogViewModel AvailableUpdate() => new(new UpdateCheckResult(
        "2.0.0", "2.0.1", true, null, null, null, null, null, true, "Update available"));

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
