// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;

namespace Vehimap.Platform;

public sealed class LegacyUpdateService : IUpdateService
{
    private static readonly HttpClient SharedHttpClient = new();
    private const int ManifestByteLimit = 64 * 1024;
    private const long PackageByteLimit = 512L * 1024 * 1024;

    private readonly IAppBuildInfoProvider _appBuildInfoProvider;
    private readonly HttpClient _httpClient;
    private readonly Func<IAppLocalizer> _localizerProvider;
    private readonly IAppFileSizeFormatService _fileSizeFormatService;
    private AppCulturePreferences _culturePreferences = AppLocaleDefaultsService.GetCurrentCultureDefaults().ToCulturePreferences();

    public LegacyUpdateService(
        IAppBuildInfoProvider appBuildInfoProvider,
        HttpClient? httpClient = null,
        Func<IAppLocalizer>? localizerProvider = null,
        IAppFileSizeFormatService? fileSizeFormatService = null)
    {
        _appBuildInfoProvider = appBuildInfoProvider;
        _httpClient = httpClient ?? SharedHttpClient;
        _localizerProvider = localizerProvider ?? (() => new ResourceAppLocalizer(CultureInfo.CurrentUICulture));
        _fileSizeFormatService = fileSizeFormatService ?? new AppFileSizeFormatService();
    }

    private IAppLocalizer Localizer => _localizerProvider();

    private string L(string key) => Localizer.GetString(key);

    private string LF(string key, params object?[] args) => Localizer.Format(key, args);

    public void ApplySupportedSettings(DesktopSupportedSettingsSnapshot settings)
    {
        _culturePreferences = new AppCulturePreferences(
            settings.Language,
            settings.ThousandsSeparator,
            settings.DecimalSeparator);
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken cancellationToken = default)
    {
        var appInfo = _appBuildInfoProvider.GetCurrent();
        try
        {
            var manifest = await LoadManifestAsync(appInfo, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(manifest.Channel, appInfo.ReleaseChannel, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(LF("UpdateService.Check.ChannelMismatch", manifest.Channel, appInfo.ReleaseChannel));
            if (!MatchesRelease(appInfo, manifest.Version, manifest.AssetKind, manifest.NotesUrl, manifest.AssetUrl))
                throw new InvalidDataException(L("UpdateManifest.Error.InvalidMetadata"));
            var comparison = SemVersionService.Compare(currentVersion, manifest.Version);
            var automaticInstallUnavailableReason = comparison < 0
                ? BuildAutomaticInstallUnavailableReason(appInfo, manifest)
                : null;
            var canInstallAutomatically = comparison < 0 && automaticInstallUnavailableReason is null;

            if (comparison < 0)
            {
                var sizeText = manifest.AssetSize is > 0
                    ? LF("UpdateService.Check.UpdateAvailableSizeSuffix", _fileSizeFormatService.FormatBytes(manifest.AssetSize.Value, _culturePreferences))
                    : string.Empty;
                return new UpdateCheckResult(
                    currentVersion,
                    manifest.Version,
                    true,
                    manifest.PublishedAt,
                    manifest.NotesUrl,
                    manifest.AssetUrl,
                    manifest.AssetSha256,
                    manifest.AssetSize,
                    canInstallAutomatically,
                    LF("UpdateService.Check.UpdateAvailable", manifest.Version, sizeText),
                    null,
                    automaticInstallUnavailableReason,
                    manifest.AssetKind,
                    manifest.Channel);
            }

            if (comparison > 0)
            {
                return new UpdateCheckResult(
                    currentVersion,
                    manifest.Version,
                    false,
                    manifest.PublishedAt,
                    manifest.NotesUrl,
                    manifest.AssetUrl,
                    manifest.AssetSha256,
                    manifest.AssetSize,
                    false,
                    LF("UpdateService.Check.LocalNewer", currentVersion, manifest.Version),
                    null,
                    null,
                    manifest.AssetKind,
                    manifest.Channel);
            }

            return new UpdateCheckResult(
                currentVersion,
                manifest.Version,
                false,
                manifest.PublishedAt,
                manifest.NotesUrl,
                manifest.AssetUrl,
                manifest.AssetSha256,
                manifest.AssetSize,
                false,
                LF("UpdateService.Check.Current", currentVersion),
                null,
                null,
                manifest.AssetKind,
                manifest.Channel);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (UpdateManifestUnavailableException ex)
        {
            return new UpdateCheckResult(
                currentVersion,
                string.Empty,
                false,
                null,
                appInfo.ReleaseNotesUrl,
                null,
                null,
                null,
                false,
                ex.Message);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                currentVersion,
                string.Empty,
                false,
                null,
                appInfo.ReleaseNotesUrl,
                null,
                null,
                null,
                false,
                L("UpdateService.Check.Failed"),
                L(ex is HttpRequestException or OperationCanceledException
                    ? "UpdateService.NetworkError" : "UpdateService.Check.FailureReason"));
        }
    }

    public async Task<UpdateInstallResult> PrepareInstallAsync(
        UpdateCheckResult update,
        IProgress<UpdateInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var appInfo = _appBuildInfoProvider.GetCurrent();

        if (!OperatingSystem.IsWindows())
        {
            return new UpdateInstallResult(false, L("UpdateService.Install.WindowsOnly"), null);
        }

        if (!update.IsUpdateAvailable || !SemVersionService.IsValid(update.LatestVersion)
            || SemVersionService.Compare(appInfo.AppVersion, update.LatestVersion) >= 0)
        {
            return new UpdateInstallResult(false, L("UpdateService.Install.NoUpdate"), null);
        }

        if (!update.CanInstallAutomatically)
        {
            return new UpdateInstallResult(false, L("UpdateService.Install.ManualOnly"), null);
        }

        if (!appInfo.IsPublishedBuild)
            return new UpdateInstallResult(false, L("UpdateService.Install.PublishedBuildOnly"), null);
        if (!string.Equals(update.ReleaseChannel, appInfo.ReleaseChannel, StringComparison.OrdinalIgnoreCase))
            return new UpdateInstallResult(false, LF("UpdateService.Check.ChannelMismatch", update.ReleaseChannel, appInfo.ReleaseChannel), null);

        if (!MatchesRelease(appInfo, update.LatestVersion, update.AssetKind, update.NotesUrl, update.AssetUrl))
            return new UpdateInstallResult(false, L("UpdateManifest.Error.InvalidMetadata"), null);

        if (!ValidateInstallMetadata(update.AssetUrl, update.AssetKind, update.Sha256, update.AssetSize, out var validationError))
        {
            return new UpdateInstallResult(false, validationError, null);
        }

        if (IsArchiveAsset(update.AssetKind) && !File.Exists(appInfo.UpdaterPath))
        {
            return new UpdateInstallResult(false, L("UpdateService.Install.UpdaterMissing"), null);
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), $"VehimapDesktopUpdate_{Guid.NewGuid():N}");
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(tempRoot);
            var downloadPath = IsInstallerAsset(update.AssetKind)
                ? Path.Combine(tempRoot, "vehimap-update-setup.exe")
                : Path.Combine(tempRoot, "vehimap-update.zip");
            var extractRoot = Path.Combine(tempRoot, "payload");

            var totalBytes = update.AssetSize!.Value;
            progress?.Report(new UpdateInstallProgress(L("UpdateService.Install.DownloadProgress"), 0, totalBytes));
            await DownloadAsync(update.AssetUrl!, downloadPath, totalBytes, progress, cancellationToken).ConfigureAwait(false);
            progress?.Report(new UpdateInstallProgress(L("UpdateService.Install.VerifyProgress"), totalBytes, totalBytes, true));
            await ValidateDownloadedAssetAsync(downloadPath, totalBytes, update.Sha256!, cancellationToken).ConfigureAwait(false);

            if (IsInstallerAsset(update.AssetKind))
            {
                progress?.Report(new UpdateInstallProgress(L("UpdateService.Install.InstallerReadyProgress"), totalBytes, totalBytes));
                cancellationToken.ThrowIfCancellationRequested();
                var installerPlan = new UpdateInstallPlan(
                    downloadPath,
                    tempRoot,
                    AppContext.BaseDirectory,
                    appInfo.ApplicationPath,
                    Process.GetCurrentProcess().Id,
                    update.LatestVersion,
                    "installer",
                    downloadPath) { DiscardStagedFiles = () => TryDeleteDirectory(tempRoot) };

                return new UpdateInstallResult(true, L("UpdateService.Install.InstallerReadyResult"), installerPlan);
            }

            await SafeDataArchive.ExtractAsync(downloadPath, extractRoot, cancellationToken).ConfigureAwait(false);
            var sourceDirectory = ResolvePayloadRoot(extractRoot);
            // Run outside the installation: the update also replaces the helper and its runtime.
            var helperDirectory = Path.Combine(tempRoot, "updater-host");
            Directory.CreateDirectory(helperDirectory);
            foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(appInfo.UpdaterPath)!))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The updater runtime contains a linked file.");
                File.Copy(file, Path.Combine(helperDirectory, Path.GetFileName(file)));
            }
            var archivePlan = new UpdateInstallPlan(
                Path.Combine(helperDirectory, Path.GetFileName(appInfo.UpdaterPath)),
                sourceDirectory,
                AppContext.BaseDirectory,
                appInfo.ApplicationPath,
                Process.GetCurrentProcess().Id,
                update.LatestVersion,
                "archive") { DiscardStagedFiles = () => TryDeleteDirectory(tempRoot) };

            progress?.Report(new UpdateInstallProgress(L("UpdateService.Install.ArchiveReadyProgress"), totalBytes, totalBytes));
            cancellationToken.ThrowIfCancellationRequested();
            return new UpdateInstallResult(true, L("UpdateService.Install.ArchiveReadyResult"), archivePlan);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryDeleteDirectory(tempRoot);
            throw;
        }
        catch (Exception ex)
        {
            TryDeleteDirectory(tempRoot);
            var message = ex switch
            {
                UpdateDownloadException => ex.Message,
                HttpRequestException or OperationCanceledException => L("UpdateService.NetworkError"),
                _ => L("UpdateService.Install.PrepareFailed")
            };
            return new UpdateInstallResult(false, message, null);
        }
    }

    private async Task<LegacyUpdateManifest> LoadManifestAsync(AppBuildInfo appInfo, CancellationToken cancellationToken)
    {
        var manifestFileName = GetManifestFileName(appInfo.UpdateManifestUrl);
        var localManifestPath = appInfo.IsPublishedBuild ? null : FindLocalManifestPath(AppContext.BaseDirectory, manifestFileName);
        if (!string.IsNullOrWhiteSpace(localManifestPath))
        {
            var localManifest = await TryLoadLocalManifestAsync(localManifestPath, cancellationToken).ConfigureAwait(false);
            if (localManifest is not null)
            {
                return localManifest;
            }
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_httpClient.Timeout > TimeSpan.Zero && _httpClient.Timeout < TimeSpan.FromSeconds(25)
            ? _httpClient.Timeout : TimeSpan.FromSeconds(25));
        using var request = new HttpRequestMessage(HttpMethod.Get, appInfo.UpdateManifestUrl);
        request.Headers.UserAgent.ParseAdd($"{appInfo.ApplicationName}/{appInfo.AppVersion}");
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound && IsDotnetReleaseManifestFileName(manifestFileName))
            {
                throw new UpdateManifestUnavailableException(L("UpdateService.Check.DotnetManifestUnavailable"));
            }

            throw new InvalidOperationException(LF("UpdateService.Check.ServerHttp", (int)response.StatusCode));
        }

        if (response.Content.Headers.ContentLength > ManifestByteLimit)
            throw new DataArchiveLimitException();
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        return await ReadManifestAsync(stream, timeout.Token).ConfigureAwait(false);
    }

    private async Task<LegacyUpdateManifest> ReadManifestAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await SafeDataArchive.CopyBoundedAsync(stream, buffer, ManifestByteLimit, cancellationToken).ConfigureAwait(false);
        buffer.Position = 0;
        using var reader = new StreamReader(buffer);
        return LegacyUpdateManifestParser.Parse(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false), Localizer);
    }

    private async Task<LegacyUpdateManifest?> TryLoadLocalManifestAsync(string localManifestPath, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(localManifestPath);
            return await ReadManifestAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? FindLocalManifestPath(string startPath, string manifestFileName)
    {
        var current = new DirectoryInfo(startPath);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "update", manifestFileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        return null;
    }

    private static string GetManifestFileName(string updateManifestUrl)
    {
        if (Uri.TryCreate(updateManifestUrl, UriKind.Absolute, out var manifestUri))
        {
            var manifestName = Path.GetFileName(manifestUri.AbsolutePath);
            if (!string.IsNullOrWhiteSpace(manifestName))
            {
                return manifestName;
            }
        }

        var fallbackName = Path.GetFileName(updateManifestUrl);
        return string.IsNullOrWhiteSpace(fallbackName) ? "latest.ini" : fallbackName;
    }

    private static bool IsDotnetReleaseManifestFileName(string manifestFileName) =>
        manifestFileName.StartsWith("latest-dotnet-", StringComparison.OrdinalIgnoreCase)
        && manifestFileName.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);

    private string? BuildAutomaticInstallUnavailableReason(AppBuildInfo appInfo, LegacyUpdateManifest manifest)
    {
        if (!OperatingSystem.IsWindows())
        {
            return L("UpdateService.Install.WindowsOnlyDetailed");
        }

        if (!appInfo.IsPublishedBuild)
        {
            return L("UpdateService.Install.PublishedBuildOnly");
        }

        if (IsArchiveAsset(manifest.AssetKind) && !File.Exists(appInfo.UpdaterPath))
        {
            return L("UpdateService.Install.UpdaterMissing");
        }

        if (!ValidateInstallMetadata(manifest.AssetUrl, manifest.AssetKind, manifest.AssetSha256, manifest.AssetSize, out var validationError))
        {
            return validationError;
        }

        return null;
    }

    private bool ValidateInstallMetadata(string? url, string kind, string? sha256, long? size, out string error)
    {
        if (!LegacyUpdateManifestParser.IsWebLink(url))
        {
            error = L("UpdateService.Install.InvalidAssetUrl");
            return false;
        }

        if (!IsArchiveAsset(kind) && !IsInstallerAsset(kind))
        {
            error = L("UpdateService.Install.InvalidAssetKind");
            return false;
        }

        if (string.IsNullOrWhiteSpace(sha256) || sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
        {
            error = L("UpdateService.Install.InvalidSha256");
            return false;
        }

        if (size is null or <= 0 or > PackageByteLimit)
        {
            error = L("UpdateService.Install.InvalidAssetSize");
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool IsInstallerAsset(string? assetKind) =>
        string.Equals(assetKind, "installer", StringComparison.OrdinalIgnoreCase);

    private static bool IsArchiveAsset(string? assetKind) =>
        string.IsNullOrWhiteSpace(assetKind)
        || string.Equals(assetKind, "archive", StringComparison.OrdinalIgnoreCase);

    internal static bool MatchesRelease(AppBuildInfo app, string version, string kind, string? notesUrl, string? assetUrl)
    {
        var root = app.ReleaseNotesUrl.TrimEnd('/');
        var origin = new Uri(root).GetLeftPart(UriPartial.Authority);
        bool IsReleaseLink(string? url) => url is null || (LegacyUpdateManifestParser.IsWebLink(url)
            && new Uri(url).GetLeftPart(UriPartial.Authority).Equals(origin, StringComparison.OrdinalIgnoreCase));
        if (!IsReleaseLink(notesUrl) || !IsReleaseLink(assetUrl)) return false;

        // GitHub hosts many unrelated projects. Pin the repository, tag and file before following CDN redirects.
        if (!origin.Equals("https://github.com", StringComparison.OrdinalIgnoreCase)) return true;
        var tag = app.ReleaseChannel switch
        {
            ReleaseChannelService.Nightly => "dotnet-nightly",
            ReleaseChannelService.Beta => $"dotnet-beta-v{version}",
            _ => $"dotnet-v{version}"
        };
        if (notesUrl != null && notesUrl != root && notesUrl != $"{root}/tag/{tag}") return false;
        if (assetUrl is null) return true;
        var manifest = GetManifestFileName(app.UpdateManifestUrl);
        var prefix = ReleaseChannelService.GetUpdateManifestFileName(app.ReleaseChannel, "")[..^4];
        if (!manifest.StartsWith(prefix, StringComparison.Ordinal) || !manifest.EndsWith(".ini", StringComparison.Ordinal))
            return false;
        var runtime = manifest[prefix.Length..^4];
        var extension = runtime.StartsWith("linux-", StringComparison.Ordinal) ? "tar.gz" : "zip";
        var file = IsInstallerAsset(kind)
            ? $"vehimap-desktop-{app.ReleaseChannel}-{version}-{runtime}-setup.exe"
            : $"vehimap-desktop-{version}-{runtime}.{extension}";
        return assetUrl == $"{root}/download/{tag}/{file}";
    }

    private async Task DownloadAsync(
        string downloadUrl,
        string destinationPath,
        long expectedSize,
        IProgress<UpdateInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new UpdateDownloadException(LF("UpdateService.Download.HttpFailed", (int)response.StatusCode));
        }

        if (response.Content.Headers.ContentLength is { } declaredSize && declaredSize != expectedSize)
            throw new UpdateDownloadException(L("UpdateService.Download.SizeMismatch"));
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idle.CancelAfter(_httpClient.Timeout);
        var reportTimer = Stopwatch.StartNew();
        var receivedBytes = 0L;
        var buffer = new byte[81920];
        await using var sourceStream = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
        await using var destinationStream = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        while (true)
        {
            var read = await sourceStream.ReadAsync(buffer.AsMemory(), idle.Token).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            if (read > expectedSize - receivedBytes)
                throw new UpdateDownloadException(L("UpdateService.Download.SizeMismatch"));
            idle.CancelAfter(_httpClient.Timeout);
            await destinationStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            receivedBytes += read;
            if (reportTimer.ElapsedMilliseconds >= 500 || receivedBytes == expectedSize)
            {
                progress?.Report(new UpdateInstallProgress(L("UpdateService.Install.DownloadProgress"), receivedBytes, expectedSize));
                reportTimer.Restart();
            }
        }
    }

    private async Task ValidateDownloadedAssetAsync(string path, long expectedSize, string expectedSha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var stream = File.OpenRead(path);
        if (stream.Length != expectedSize)
        {
            throw new UpdateDownloadException(L("UpdateService.Download.SizeMismatch"));
        }

        var actualSha256 = Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
        if (!string.Equals(actualSha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateDownloadException(L("UpdateService.Download.HashMismatch"));
        }
    }

    private sealed class UpdateDownloadException(string message) : Exception(message);

    private static string ResolvePayloadRoot(string extractRoot)
    {
        var directories = Directory.GetDirectories(extractRoot);
        var files = Directory.GetFiles(extractRoot);
        if (files.Length == 0 && directories.Length == 1)
        {
            return directories[0];
        }

        return extractRoot;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
        catch
        {
        }
    }

    private sealed class UpdateManifestUnavailableException : Exception
    {
        public UpdateManifestUnavailableException(string message)
            : base(message)
        {
        }
    }
}
