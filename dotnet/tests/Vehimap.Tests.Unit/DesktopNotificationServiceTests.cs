// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Desktop.Services;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class DesktopNotificationServiceTests
{
    [Fact]
    public async Task Show_async_uses_windows_presenter_before_falling_back()
    {
        var provider = new StubBuildInfoProvider();
        var service = new DesktopNotificationService(provider, () => true);
        var invoked = false;

        service.WindowsNotificationPresenter = (title, message, _) =>
        {
            invoked = true;
            Assert.Equal("Vehimap upozornění", title);
            Assert.Equal("Propadlá technická kontrola", message);
            return Task.FromResult(true);
        };

        service.InlineNotificationPresenter = (_, _, _) =>
        {
            Assert.Fail("Inline notifikace se nemá použít, pokud se podaří spustit Windows presenter.");
            return Task.CompletedTask;
        };

        await service.ShowAsync("Vehimap upozornění", "Propadlá technická kontrola");

        Assert.True(invoked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Show_async_falls_back_to_inline_notification_when_windows_presenter_fails(bool throws)
    {
        var provider = new StubBuildInfoProvider();
        var service = new DesktopNotificationService(provider, () => true);
        var inlineInvoked = false;

        service.WindowsNotificationPresenter = (_, _, _) => throws
            ? Task.FromException<bool>(new InvalidOperationException())
            : Task.FromResult(false);
        service.InlineNotificationPresenter = (title, message, _) =>
        {
            inlineInvoked = true;
            Assert.Equal("Vehimap upozornění", title);
            Assert.Equal("Propadlá technická kontrola", message);
            return Task.CompletedTask;
        };

        await service.ShowAsync("Vehimap upozornění", "Propadlá technická kontrola");

        Assert.True(inlineInvoked);
    }

    [Fact]
    public async Task Show_async_uses_inline_notification_directly_on_non_windows_platforms()
    {
        var provider = new StubBuildInfoProvider();
        var service = new DesktopNotificationService(provider, () => false);
        var inlineInvoked = false;

        service.WindowsNotificationPresenter = (_, _, _) =>
        {
            Assert.Fail("Windows presenter se na ne-Windows platformě nemá volat.");
            return Task.FromResult(true);
        };
        service.InlineNotificationPresenter = (title, message, _) =>
        {
            inlineInvoked = true;
            Assert.Equal("Vehimap upozornění", title);
            Assert.Equal("Propadlá technická kontrola", message);
            return Task.CompletedTask;
        };

        await service.ShowAsync("Vehimap upozornění", "Propadlá technická kontrola");

        Assert.True(inlineInvoked);
    }

    [Fact]
    public async Task Cancellation_during_native_notification_does_not_open_another_window()
    {
        using var stop = new CancellationTokenSource();
        var service = new DesktopNotificationService(new StubBuildInfoProvider(), () => true);
        service.WindowsNotificationPresenter = (_, _, _) => { stop.Cancel(); return Task.FromResult(false); };
        service.InlineNotificationPresenter = (_, _, _) => throw new InvalidOperationException();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ShowAsync("Title", "Body", stop.Token));
    }

    [Fact]
    public void Notification_limits_keep_unicode_intact_and_do_not_truncate_at_embedded_nul()
    {
        Assert.Equal("A B", DesktopNotificationService.NormalizeNotificationText("A\0B", 8));
        Assert.Equal("A…", DesktopNotificationService.NormalizeNotificationText("A\U0001F697BC", 3));
        Assert.Empty(DesktopNotificationService.NormalizeNotificationText("ABC", 0));
    }

    [Fact]
    public void Normalize_notification_text_truncates_and_flattens_multiline_content()
    {
        var value = DesktopNotificationService.NormalizeNotificationText("První řádek\r\nDruhý řádek s delším obsahem", 18);

        Assert.DoesNotContain('\r', value);
        Assert.DoesNotContain('\n', value);
        Assert.True(value.Length <= 18);
    }

    private sealed class StubBuildInfoProvider : IAppBuildInfoProvider
    {
        public AppBuildInfo GetCurrent() => new(
            "Vehimap",
            "1.0.2",
            "1.0.2.0",
            "vývojový Avalonia shell",
            @"C:\vehimap\Vehimap.exe",
            "Windows",
            ".NET 10",
            "https://example.com/latest.ini",
            "https://example.com/release",
            @"C:\vehimap\Vehimap.Updater.exe",
            true);
    }
}
