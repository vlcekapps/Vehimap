// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Vehimap.Application;
using Vehimap.Application.Models;
using Vehimap.Platform;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class AppShellServicesTests
{
    private AppBuildInfo SafetyBuildInfo(string manifestName = "audit-manifest.ini") => new(
        "Vehimap", "2.0.0", "2.0.0.0", "Published", Path.Combine(_tempRoot, "Vehimap.exe"),
        "Windows", ".NET 10", $"https://example.com/{manifestName}", "https://example.com/releases",
        Path.Combine(_tempRoot, "Vehimap.Updater.exe"), true, "stable");

    private static UpdateCheckResult InstallerUpdate() => new("2.0.0", "2.0.1", true, null, null,
        "https://example.com/setup.exe", new string('a', 64), 16, true, "", AssetKind: "installer");

    [Theory]
    [InlineData("channel")]
    [InlineData("http")]
    [InlineData("hash")]
    [InlineData("kind")]
    [InlineData("unpublished")]
    [InlineData("downgrade")]
    [InlineData("foreign-origin")]
    [InlineData("too-large")]
    public async Task Update_install_rejects_unsafe_metadata_without_a_network_request(string invalid)
    {
        var update = InstallerUpdate();
        var info = SafetyBuildInfo();
        switch (invalid)
        {
            case "channel": update = update with { ReleaseChannel = "nightly" }; break;
            case "http": update = update with { AssetUrl = "http://example.com/setup.exe" }; break;
            case "hash": update = update with { Sha256 = new string('z', 64) }; break;
            case "kind": update = update with { AssetKind = "unknown" }; break;
            case "unpublished": info = info with { IsPublishedBuild = false }; break;
            case "downgrade": update = update with { LatestVersion = "1.9.9" }; break;
            case "foreign-origin": update = update with { AssetUrl = "https://other.example.com/setup.exe" }; break;
            case "too-large": update = update with { AssetSize = long.MaxValue }; break;
        }
        var handler = new CountingUpdateHandler([1, 2, 3]);
        using var http = new HttpClient(handler);
        var result = await new LegacyUpdateService(new StubBuildInfoProvider(info), http, EnglishLocalizer).PrepareInstallAsync(update);
        Assert.False(result.IsReady);
        Assert.Null(result.InstallPlan);
        Assert.Equal(0, handler.Requests);
    }

    [Theory]
    [InlineData("nightly", false)]
    [InlineData("nigthly", false)]
    [InlineData("", false)]
    [InlineData("stable", true)]
    public async Task Update_check_accepts_only_the_matching_release_channel(string channel, bool available)
    {
        using var http = new HttpClient(new StubHttpMessageHandler(Encoding.UTF8.GetBytes($"[release]\nversion=2.1.0\nchannel={channel}\n")));
        var result = await new LegacyUpdateService(new StubBuildInfoProvider(SafetyBuildInfo()), http, EnglishLocalizer).CheckForUpdatesAsync("2.0.0");
        Assert.Equal(available, result.IsUpdateAvailable);
        if (available)
        {
            Assert.Equal("2.1.0", result.LatestVersion);
            Assert.Null(result.FailureReason);
        }
        else Assert.NotNull(result.FailureReason);
    }

    [Fact]
    public async Task Published_update_check_ignores_local_manifest_override()
    {
        var name = $"audit-{Guid.NewGuid():N}.ini";
        var path = Path.Combine(AppContext.BaseDirectory, "update", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await File.WriteAllTextAsync(path, "[release]\nversion=99.0.0\nchannel=stable\n");
            var handler = new CountingUpdateHandler(Encoding.UTF8.GetBytes("[release]\nversion=2.0.1\nchannel=stable\n"));
            using var http = new HttpClient(handler);
            var result = await new LegacyUpdateService(new StubBuildInfoProvider(SafetyBuildInfo(name)), http, EnglishLocalizer).CheckForUpdatesAsync("2.0.0");
            Assert.Equal("2.0.1", result.LatestVersion);
            Assert.Equal(1, handler.Requests);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Update_check_propagates_user_cancellation()
    {
        using var http = new HttpClient(new CountingUpdateHandler([]));
        var service = new LegacyUpdateService(new StubBuildInfoProvider(SafetyBuildInfo()), http, EnglishLocalizer);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CheckForUpdatesAsync("2.0.0", new CancellationToken(true)));
    }

    [Fact]
    public async Task Oversized_download_is_stopped_before_reporting_excess_bytes()
    {
        var handler = new CountingUpdateHandler(new byte[200_000], chunked: true);
        using var http = new HttpClient(handler);
        var progress = new ImmediateUpdateProgress();
        var result = await new LegacyUpdateService(new StubBuildInfoProvider(SafetyBuildInfo()), http, EnglishLocalizer)
            .PrepareInstallAsync(InstallerUpdate(), progress);
        Assert.False(result.IsReady);
        Assert.Null(result.InstallPlan);
        Assert.All(progress.Values, item => Assert.InRange(item.BytesReceived, 0, 16));
    }

    [Theory]
    [InlineData("notes_url=file:///C:/test.txt")]
    [InlineData("notes_url=https://user@example.com/release")]
    [InlineData("notes_url=custom:open")]
    [InlineData("asset_url=http://example.com/setup.exe")]
    [InlineData("asset_url=https://example.com.other.test/setup.exe")]
    [InlineData("asset_url=../setup.exe")]
    [InlineData("channel=nightly\nCHANNEL=stable")]
    public async Task Unsafe_or_ambiguous_release_metadata_cannot_reach_manual_actions(string metadata)
    {
        using var http = new HttpClient(new CountingUpdateHandler(Encoding.UTF8.GetBytes($"[release]\nversion=2.1.0\n{metadata}")));
        var result = await new LegacyUpdateService(new StubBuildInfoProvider(SafetyBuildInfo()), http, EnglishLocalizer)
            .CheckForUpdatesAsync("2.0.0");
        Assert.NotNull(result.FailureReason);
        Assert.False(result.IsUpdateAvailable);
        Assert.False(result.CanInstallAutomatically);
        Assert.Null(result.AssetUrl);
        Assert.Equal(SafetyBuildInfo().ReleaseNotesUrl, result.NotesUrl);
    }

    [Theory]
    [InlineData("stable")]
    [InlineData("nightly")]
    [InlineData("beta")]
    public async Task Shipped_manifests_match_their_channel_tag_and_platform_only(string channel)
    {
        foreach (var rid in new[] { "win-x64", "linux-x64", "osx-x64", "osx-arm64" })
        {
            var name = ReleaseChannelService.GetUpdateManifestFileName(channel, rid);
            var content = await File.ReadAllBytesAsync(Path.Combine(FindRepositoryRoot(), "update", name));
            var info = SafetyBuildInfo(name) with
            {
                ReleaseNotesUrl = AssemblyAppBuildInfoProvider.DefaultReleaseNotesUrl,
                ReleaseChannel = channel, ApplicationName = ReleaseChannelService.GetApplicationName(channel)
            };
            using var http = new HttpClient(new CountingUpdateHandler(content));
            var result = await new LegacyUpdateService(new StubBuildInfoProvider(info), http, EnglishLocalizer)
                .CheckForUpdatesAsync("0.0.1");
            Assert.True(result.IsUpdateAvailable, name);
            Assert.NotNull(result.AssetUrl);
            Assert.NotNull(result.NotesUrl);
            Assert.False(LegacyUpdateService.MatchesRelease(info, result.LatestVersion, result.AssetKind,
                result.NotesUrl, result.AssetUrl.Replace("/vlcekapps/", "/someone-else/")));
            Assert.False(LegacyUpdateService.MatchesRelease(info, result.LatestVersion, result.AssetKind,
                result.NotesUrl, result.AssetUrl.Replace(rid, "wrong-platform")));
            Assert.False(LegacyUpdateService.MatchesRelease(info, result.LatestVersion, result.AssetKind,
                result.NotesUrl + "/other", result.AssetUrl));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Oversized_manifests_are_rejected_even_without_length(bool chunked)
    {
        var content = Encoding.UTF8.GetBytes("[release]\nversion=2.0.1\n#" + new string('a', 65536));
        using var http = new HttpClient(new CountingUpdateHandler(content, chunked));
        var result = await new LegacyUpdateService(new StubBuildInfoProvider(SafetyBuildInfo()), http, EnglishLocalizer)
            .CheckForUpdatesAsync("2.0.0");
        Assert.False(result.IsUpdateAvailable);
        Assert.NotNull(result.FailureReason);
    }

    [Fact]
    public async Task Cancellation_during_verification_does_not_prepare_an_installer()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var cancellation = new CancellationTokenSource();
        var data = new byte[16];
        using var http = new HttpClient(new CountingUpdateHandler(data));
        var service = new LegacyUpdateService(new StubBuildInfoProvider(SafetyBuildInfo()), http, EnglishLocalizer);
        var update = InstallerUpdate() with { Sha256 = Convert.ToHexString(SHA256.HashData(data)) };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.PrepareInstallAsync(update, new CancelDuringVerification(cancellation), cancellation.Token));
        Assert.True(cancellation.IsCancellationRequested);
    }

    [Fact]
    public async Task Incorrect_hash_reports_a_localized_reason_and_no_plan()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var http = new HttpClient(new CountingUpdateHandler(new byte[16]));
        var service = new LegacyUpdateService(new StubBuildInfoProvider(SafetyBuildInfo()), http, CzechLocalizer);
        var result = await service.PrepareInstallAsync(InstallerUpdate());
        Assert.False(result.IsReady);
        Assert.Null(result.InstallPlan);
        Assert.Contains("neprošel kontrolou SHA-256", result.Message);
    }

    private sealed class CancelDuringVerification(CancellationTokenSource cancellation) : IProgress<UpdateInstallProgress>
    {
        public void Report(UpdateInstallProgress value)
        {
            if (value.IsIndeterminate) cancellation.Cancel();
        }
    }

    private sealed class ImmediateUpdateProgress : IProgress<UpdateInstallProgress>
    {
        public List<UpdateInstallProgress> Values { get; } = [];
        public void Report(UpdateInstallProgress value) => Values.Add(value);
    }

    private sealed class CountingUpdateHandler(byte[] content, bool chunked = false) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests++;
            HttpContent body = chunked ? new UnknownLengthContent(content) : new ByteArrayContent(content);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }

    private sealed class UnknownLengthContent(byte[] content) : HttpContent
    {
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(content).AsTask();
    }
}
