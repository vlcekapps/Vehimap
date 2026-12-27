// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Platform;

namespace Vehimap.Desktop.Services;

internal sealed class DesktopSessionController
{
    private const string NotificationsSection = "notifications";
    private const string DesktopLastAlertDayKey = "last_desktop_alert_day";
    private const string DesktopLastAlertSignatureKey = "last_desktop_alert_signature";

    private static readonly string[] NotificationHistoryKeys =
    [
        "last_alert_day",
        "last_alert_signature",
        "last_green_alert_day",
        "last_green_alert_signature",
        "last_reminder_alert_day",
        "last_reminder_alert_signature",
        "last_maintenance_alert_day",
        "last_maintenance_alert_signature",
        DesktopLastAlertDayKey,
        DesktopLastAlertSignatureKey
    ];

    private readonly LegacyVehimapBootstrapper _bootstrapper;
    private readonly IVehimapDataStore _dataStore;
    private readonly IAuditService _auditService;
    private readonly ICostAnalysisService _costAnalysisService;
    private readonly IBackupService _backupService;
    private readonly IAutostartService _autostartService;
    private readonly DesktopSupportedSettingsService _supportedSettingsService;
    private readonly IAppBuildInfoProvider _appBuildInfoProvider;
    private readonly IUpdateService _updateService;
    private readonly IFileAttachmentService _attachmentService;
    private readonly IDataStoreHealthService _dataStoreHealthService;
    private readonly InstallerLocaleSeedService _installerLocaleSeedService;
    private readonly IAppDateFormatService _dateFormatService;
    private readonly IAppPluralizationService _pluralizationService;
    private readonly Action<DesktopSupportedSettingsSnapshot>? _supportedSettingsApplied;
    private readonly Dictionary<string, VehicleMeta> _metaByVehicleId = new(StringComparer.Ordinal);

    public DesktopSessionController(
        LegacyVehimapBootstrapper bootstrapper,
        IVehimapDataStore dataStore,
        IFileAttachmentService attachmentService,
        IAuditService auditService,
        ICostAnalysisService costAnalysisService,
        IBackupService backupService,
        IAutostartService autostartService,
        DesktopSupportedSettingsService supportedSettingsService,
        IAppBuildInfoProvider appBuildInfoProvider,
        IUpdateService updateService,
        IDataStoreHealthService? dataStoreHealthService = null,
        InstallerLocaleSeedService? installerLocaleSeedService = null,
        Action<DesktopSupportedSettingsSnapshot>? supportedSettingsApplied = null,
        IAppDateFormatService? dateFormatService = null,
        IAppPluralizationService? pluralizationService = null)
    {
        _bootstrapper = bootstrapper;
        _dataStore = dataStore;
        _attachmentService = attachmentService;
        _auditService = auditService;
        _costAnalysisService = costAnalysisService;
        _backupService = backupService;
        _autostartService = autostartService;
        _supportedSettingsService = supportedSettingsService;
        _appBuildInfoProvider = appBuildInfoProvider;
        _updateService = updateService;
        _dataStoreHealthService = dataStoreHealthService ?? new NoOpDataStoreHealthService();
        _installerLocaleSeedService = installerLocaleSeedService ?? new InstallerLocaleSeedService();
        _supportedSettingsApplied = supportedSettingsApplied;
        _dateFormatService = dateFormatService ?? new AppDateFormatService();
        _pluralizationService = pluralizationService ?? new AppPluralizationService();
    }

    public VehimapDataRoot? DataRoot { get; private set; }

    public VehimapDataRoot? AttemptedRoot { get; private set; }
    private bool _requiresExistingDatabase;
    public DatabaseRecoveryTarget? RecoveryTarget { get; private set; }

    public VehimapDataSet DataSet { get; private set; } = new();

    public IReadOnlyList<AuditItem> AuditItems { get; private set; } = [];

    public IReadOnlyDictionary<string, VehicleMeta> MetaByVehicleId => _metaByVehicleId;

    public DataMigrationResult? LastMigrationResult { get; private set; }

    public DataStoreHealthReport? LastDataStoreHealthReport { get; private set; }

    public DesktopSupportedSettingsSnapshot CurrentSupportedSettings { get; private set; } =
        new(30, 30, 31, 1000, false, false, false, false, 1, 30);

    public bool IsLoaded => DataRoot is not null;
    private int _writeInProgress;
    internal bool IsPersisting => Volatile.Read(ref _writeInProgress) != 0;

    internal void SuspendUntilReload()
    {
        DataRoot = null;
        RecoveryTarget = null;
        LastMigrationResult = null;
        LastDataStoreHealthReport = null;
        DataSet = new VehimapDataSet();
        AuditItems = [];
        _metaByVehicleId.Clear();
    }

    public async Task<DesktopSessionLoadResult> LoadAsync(string appBasePath, CancellationToken cancellationToken = default,
        VehimapDataRoot? recoveryRoot = null)
    {
        RecoveryTarget = null;
        // A portable directory appearing/disappearing must not redirect an active
        // session to a different fleet, even when retrying after a failed load.
        AttemptedRoot ??= recoveryRoot ?? _bootstrapper.ResolveRoot(appBasePath);
        if (recoveryRoot is not null && AttemptedRoot != recoveryRoot)
            throw new DataStoreConflictException();
        VehimapBootstrapResult result;
        try
        {
            result = (_requiresExistingDatabase || recoveryRoot is not null) && _dataStore is IExistingDataStore existing
                ? new VehimapBootstrapResult(AttemptedRoot,
                    await existing.LoadExistingAsync(AttemptedRoot, cancellationToken).ConfigureAwait(false))
                : await _bootstrapper.LoadRootAsync(AttemptedRoot, cancellationToken).ConfigureAwait(false);
            _requiresExistingDatabase = true;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ExistingDatabaseMissingException)
            && !IsLoaded && recoveryRoot is null
            && !UserFacingExceptionMessageService.IsStorageFull(ex)
            && _backupService is IDamagedDatabaseRecovery recovery)
        {
            RecoveryTarget = await ProbeRecoveryAsync(recovery, AttemptedRoot, cancellationToken).ConfigureAwait(false);
            if (RecoveryTarget is not null) _requiresExistingDatabase = true;
            throw;
        }
        var installerLocaleSeedResult = await _installerLocaleSeedService
            .ApplyIfPresentAsync(result.DataRoot, result.DataSet.Settings, cancellationToken)
            .ConfigureAwait(false);
        if (installerLocaleSeedResult.SettingsChanged)
        {
            ResetNotificationHistory(result.DataSet.Settings);
            await _dataStore.SaveAsync(result.DataRoot, result.DataSet, cancellationToken).ConfigureAwait(false);
        }

        _installerLocaleSeedService.CompleteSeed(installerLocaleSeedResult);
        CurrentSupportedSettings = _supportedSettingsService.Read(result.DataSet.Settings);
        ApplySupportedSettings(CurrentSupportedSettings);
        var audit = _auditService.BuildAudit(result.DataRoot, result.DataSet);

        var costSummary = _costAnalysisService.BuildYearToDateSummary(result.DataSet, DateOnly.FromDateTime(DateTime.Today));
        bool? autostartEnabled = null;
        try
        {
            autostartEnabled = await _autostartService.IsEnabledAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            autostartEnabled = null;
        }

        CurrentSupportedSettings = _supportedSettingsService.Read(result.DataSet.Settings, autostartEnabled);
        ApplySupportedSettings(CurrentSupportedSettings);
        LastDataStoreHealthReport = await _dataStoreHealthService.CheckAsync(result.DataRoot, cancellationToken).ConfigureAwait(false);
        DataRoot = result.DataRoot;
        DataSet = result.DataSet;
        LastMigrationResult = result.MigrationResult;
        AuditItems = audit;
        RebuildMetaLookup();

        return new DesktopSessionLoadResult(
            result.DataRoot,
            result.DataSet,
            AuditItems,
            MetaByVehicleId,
            costSummary,
            CurrentSupportedSettings);
    }

    public async Task PersistAsync(CancellationToken cancellationToken = default)
    {
        if (DataRoot is null)
        {
            return;
        }

        BeginWrite();
        try
        {
            await _dataStore.SaveAsync(DataRoot, DataSet, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _writeInProgress, 0);
        }
    }

    private void BeginWrite()
    {
        // Settings and evidence share one mutable dataset. Never queue a
        // second snapshot while the first one can still be rolled back.
        if (Interlocked.CompareExchange(ref _writeInProgress, 1, 0) != 0)
            throw new DataStoreConflictException();
    }

    internal void RunAttachmentCleanup(Action cleanup)
    {
        if (DataRoot is null) throw new DataStoreConflictException();
        if (_dataStore is ICheckedAttachmentCleanup store)
            store.RunAttachmentCleanup(DataRoot, DataSet, cleanup);
        else
            cleanup();
    }

    public void RestoreDataSet(VehimapDataSet dataSet)
    {
        DataSet = dataSet;
        CurrentSupportedSettings = _supportedSettingsService.Read(DataSet.Settings, CurrentSupportedSettings.RunAtStartup);
        ApplySupportedSettings(CurrentSupportedSettings);
        AuditItems = DataRoot is null ? [] : _auditService.BuildAudit(DataRoot, DataSet);
        RebuildMetaLookup();
    }

    private void RebuildMetaLookup()
    {
        _metaByVehicleId.Clear();
        foreach (var meta in DataSet.VehicleMetaEntries.GroupBy(item => item.VehicleId, StringComparer.Ordinal))
        {
            _metaByVehicleId[meta.Key] = meta.First();
        }
    }

    public async Task<BackupExportResult> ExportBackupAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        if (DataRoot is null)
        {
            return new BackupExportResult(backupPath, 0, 0);
        }

        return await _backupService.ExportAsync(backupPath, DataRoot, DataSet, cancellationToken).ConfigureAwait(false);
    }

    public Task<(VehimapBackupBundle Bundle, int Missing)> ReadBackupAsync(string path, CancellationToken token) =>
        Task.Run(async () =>
        {
            var bundle = await _backupService.ImportAsync(path, token).ConfigureAwait(false);
            var expected = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (var record in bundle.Data.Records)
            {
                token.ThrowIfCancellationRequested();
                if (record.AttachmentMode == VehicleRecordAttachmentMode.Managed
                    && !string.IsNullOrWhiteSpace(record.FilePath))
                    expected.Add(ManagedAttachmentPathGuard.NormalizeAttachmentRelativePath(record.FilePath));
            }
            foreach (var file in bundle.Attachments)
                expected.Remove(ManagedAttachmentPathGuard.NormalizeAttachmentRelativePath(file.RelativePath));
            return (bundle, expected.Count);
        }, token);

    public async Task<BackupRestoreResult> RestoreBackupAsync(VehimapBackupBundle bundle, CancellationToken cancellationToken = default)
    {
        if (DataRoot is null) throw new InvalidOperationException("No dataset loaded.");
        ResetNotificationHistory(bundle.Data.Settings);
        var root = DataRoot;
        var current = DataSet;
        var result = await Task.Run(() => _backupService is ICheckedBackupRestore checkedRestore
            ? checkedRestore.RestoreIfUnchangedAsync(root, bundle, current, cancellationToken)
            : _backupService.RestoreAsync(root, bundle, cancellationToken), cancellationToken).ConfigureAwait(true);

        // The replacement is committed. A late cancellation must not leave the old
        // session on screen or report that the user should repeat the restore.
        LastMigrationResult = null;
        if (result.CleanupPending || result.ReloadRequired)
        {
            SuspendUntilReload();
            return result;
        }
        try
        {
            RestoreDataSet(CloneDataSet(bundle.Data));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The archive was installed, even if rebuilding projections failed.
            SuspendUntilReload();
            return result with { ReloadRequired = true };
        }
        try
        {
            LastDataStoreHealthReport = await Task.Run(() => _dataStoreHealthService.CheckAsync(root, CancellationToken.None))
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            LastDataStoreHealthReport = new DataStoreHealthReport(DataStoreHealthStatus.Warning,
                LO("AppShell.ImportBackup.CheckFailed"), [UserFacingError(ex)], Path.Combine(root.DataPath, "vehimap.db"), root.DataPath);
        }
        return result;
    }

    private static async Task<DatabaseRecoveryTarget?> ProbeRecoveryAsync(IDamagedDatabaseRecovery recovery,
        VehimapDataRoot root, CancellationToken cancellationToken)
    {
        try
        {
            return await recovery.InspectAsync(root, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception probe) when (probe is not OperationCanceledException)
        {
            // A locked, inaccessible or interrupted dataset cannot authorize replacement.
            return null;
        }
    }

    public async Task<BackupRestoreResult> RecoverDatabaseAsync(string backupPath, DatabaseRecoveryTarget confirmed,
        CancellationToken cancellationToken)
    {
        if (IsLoaded || RecoveryTarget != confirmed || _backupService is not IDamagedDatabaseRecovery recovery)
            throw new InvalidOperationException("The selected database is no longer a recovery target.");
        // Check before extracting a potentially large archive. Storage checks again at installation.
        if (await ProbeRecoveryAsync(recovery, confirmed.Root, cancellationToken).ConfigureAwait(false) != confirmed)
        {
            RecoveryTarget = null;
            throw new DataStoreConflictException();
        }
        var bundle = await _backupService.ImportAsync(backupPath, cancellationToken).ConfigureAwait(false);
        ResetNotificationHistory(bundle.Data.Settings);
        try
        {
            var result = await recovery.RecoverAsync(confirmed, bundle, cancellationToken).ConfigureAwait(false);
            RecoveryTarget = null;
            return result;
        }
        catch (RestoreRollbackPendingException)
        {
            RecoveryTarget = null;
            throw;
        }
        catch
        {
            // Only a completed rollback to the same originals allows another attempt.
            if (await ProbeRecoveryAsync(recovery, confirmed.Root, CancellationToken.None).ConfigureAwait(false) != confirmed)
                RecoveryTarget = null;
            throw;
        }
    }

    public async Task<DataStoreHealthReport> CheckDataStoreHealthAsync(CancellationToken cancellationToken = default)
    {
        if (DataRoot is null)
        {
            return new DataStoreHealthReport(
                DataStoreHealthStatus.Error,
                LO("DataStoreHealth.NotLoaded.Summary"),
                [LO("DataStoreHealth.NotLoaded.Detail")],
                string.Empty,
                string.Empty);
        }

        LastDataStoreHealthReport = await _dataStoreHealthService.CheckAsync(DataRoot, cancellationToken).ConfigureAwait(false);
        return LastDataStoreHealthReport;
    }

    public DesktopSupportedSettingsSnapshot ReadSupportedSettings() =>
        CurrentSupportedSettings;

    public CostAnalysisSummary BuildCurrentCostSummary() =>
        _costAnalysisService.BuildYearToDateSummary(DataSet, DateOnly.FromDateTime(DateTime.Today));

    public CostAnalysisSummary BuildCostSummary(DateOnly periodStart, DateOnly periodEnd) =>
        _costAnalysisService.BuildPeriodSummary(DataSet, periodStart, periodEnd);

    public async Task ApplySupportedSettingsAsync(DesktopSupportedSettingsSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        var oldAutostart = CurrentSupportedSettings.RunAtStartup;
        var changeAutostart = snapshot.RunAtStartup != oldAutostart;
        if (changeAutostart)
            await _autostartService.SetEnabledAsync(snapshot.RunAtStartup, cancellationToken);
        try
        {
            await PersistSettingsMutationAsync(
                settings =>
                {
                    _supportedSettingsService.Apply(settings, snapshot);
                    ResetNotificationHistory(settings);
                },
                cancellationToken);
        }
        catch
        {
            if (changeAutostart)
                await _autostartService.SetEnabledAsync(oldAutostart, CancellationToken.None);
            throw;
        }
        CurrentSupportedSettings = snapshot;
        ApplySupportedSettings(CurrentSupportedSettings);
    }

    public bool IsDueNotificationNew(string notificationKey, DateOnly today)
    {
        if (DataRoot is null || string.IsNullOrWhiteSpace(notificationKey) || string.Equals(notificationKey, "none", StringComparison.Ordinal))
        {
            return false;
        }

        var todayKey = today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var lastDay = DataSet.Settings.GetValue(NotificationsSection, DesktopLastAlertDayKey, string.Empty).Trim();
        var lastSignature = DataSet.Settings.GetValue(NotificationsSection, DesktopLastAlertSignatureKey, string.Empty).Trim();
        return !string.Equals(lastDay, todayKey, StringComparison.Ordinal)
            || !string.Equals(lastSignature, notificationKey, StringComparison.Ordinal);
    }

    public async Task<bool> RememberDueNotificationAsync(string notificationKey, DateOnly today, CancellationToken cancellationToken = default)
    {
        if (!IsDueNotificationNew(notificationKey, today)) return false;
        var todayKey = today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        try
        {
            await PersistSettingsMutationAsync(
                    settings =>
                    {
                        settings.SetValue(NotificationsSection, DesktopLastAlertDayKey, todayKey);
                        settings.SetValue(NotificationsSection, DesktopLastAlertSignatureKey, notificationKey);
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    public AppBuildInfo GetAppInfo() => _appBuildInfoProvider.GetCurrent();

    public Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default) =>
        _updateService.CheckForUpdatesAsync(_appBuildInfoProvider.GetCurrent().AppVersion, cancellationToken);

    public Task<UpdateInstallResult> PrepareInstallAsync(
        UpdateCheckResult result,
        IProgress<UpdateInstallProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        _updateService.PrepareInstallAsync(result, progress, cancellationToken);

    public string ResolveManagedAttachmentPath(string relativePath)
    {
        if (DataRoot is null || string.IsNullOrWhiteSpace(relativePath))
        {
            return string.Empty;
        }

        return _attachmentService.ResolveManagedAttachmentPath(DataRoot, relativePath);
    }

    public string BuildAutomaticBackupStatusText()
    {
        var backupDirectoryLabel = GetAutomaticBackupDirectoryLabel();
        var lastStamp = GetAutomaticBackupLastStamp();
        var lastPath = GetAutomaticBackupLastPath();

        if (string.IsNullOrWhiteSpace(lastStamp))
        {
            return LFO("AutomaticBackup.Status.NoBackupYet", backupDirectoryLabel);
        }

        var status = LFO("AutomaticBackup.Status.LastBackup", backupDirectoryLabel, FormatAutomaticBackupStamp(lastStamp));
        if (!string.IsNullOrWhiteSpace(lastPath) && File.Exists(lastPath))
        {
            status += LFO("AutomaticBackup.Status.FileName", Path.GetFileName(lastPath));
        }

        return status;
    }

    public string GetAutomaticBackupDirectoryPath()
    {
        if (DataRoot is null) return string.Empty;
        try { return BackupPathPolicy.AutomaticDirectory(DataRoot.DataPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return string.Empty;
        }
    }

    public string GetPreMigrationBackupPath() => DataRoot is null ? string.Empty :
        BackupPathPolicy.LocalMigrationFolder(DataRoot.DataPath, LastMigrationResult?.PreMigrationBackupPath
            ?? DataSet.Settings.GetValue("migration", "pre_migration_backup_path")) ?? string.Empty;

    public async Task<AutomaticBackupResult> RunAutomaticBackupCheckAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        if (DataRoot is null)
        {
            return new AutomaticBackupResult(false, true, string.Empty, LO("AutomaticBackup.Result.NoData"));
        }

        if (!force && !CurrentSupportedSettings.AutomaticBackupsEnabled)
        {
            return new AutomaticBackupResult(false, false, string.Empty, LO("AutomaticBackup.Result.Disabled"));
        }

        if (!force && !IsAutomaticBackupDue(DateTime.Now))
        {
            return new AutomaticBackupResult(false, false, string.Empty, LO("AutomaticBackup.Result.NotDue"));
        }

        return await CreateAutomaticBackupAsync(cancellationToken);
    }

    public async Task<AutomaticBackupResult> CreateAutomaticBackupAsync(CancellationToken cancellationToken = default)
    {
        if (DataRoot is null)
        {
            return new AutomaticBackupResult(false, true, string.Empty, LO("AutomaticBackup.Result.NoData"));
        }

        try
        {
            var now = DateTime.Now;
            var backupPath = BackupPathPolicy.NewAutomaticFile(DataRoot.DataPath, now);
            Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
            var source = DataSet;
            var exportResult = await _backupService.ExportAsync(backupPath, DataRoot, source, cancellationToken);
            var message = LFO("AutomaticBackup.Result.Created", backupPath);
            if (exportResult.IncludedManagedAttachmentCount > 0)
            {
                message += LP(
                    "AutomaticBackup.Result.IncludedAttachments",
                    exportResult.IncludedManagedAttachmentCount,
                    exportResult.IncludedManagedAttachmentCount);
            }

            if (exportResult.MissingManagedAttachmentCount > 0)
            {
                message += LP(
                    "AutomaticBackup.Result.MissingAttachments",
                    exportResult.MissingManagedAttachmentCount,
                    exportResult.MissingManagedAttachmentCount);
            }

            // The archive already exists. Never stamp a replacement dataset or trim
            // previous backups if the bookkeeping write cannot be committed.
            try
            {
                if (!ReferenceEquals(DataSet, source)) throw new DataStoreConflictException();
                await PersistSettingsMutationAsync(settings =>
                {
                    settings.SetValue("backups", "last_automatic_backup_stamp", now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture));
                    settings.SetValue("backups", "last_automatic_backup_path", backupPath);
                }, cancellationToken);
            }
            catch (Exception ex)
            {
                return new AutomaticBackupResult(true, true, backupPath,
                    message + " " + LFO("AutomaticBackup.Result.MetadataFailed", UserFacingError(ex)));
            }
            if (exportResult.MissingManagedAttachmentCount == 0 && !TrimAutomaticBackupFiles(backupPath))
                message += " " + LO("AutomaticBackup.Result.RetentionFailed");
            return new AutomaticBackupResult(true, false, backupPath, message);
        }
        catch (Exception ex)
        {
            return new AutomaticBackupResult(false, true, string.Empty, LFO("AutomaticBackup.Result.Failed", UserFacingError(ex)));
        }
    }

    private string GetAutomaticBackupDirectory()
    {
        return DataRoot is null
            ? string.Empty
            : Path.Combine(DataRoot.DataPath, "auto-backups");
    }

    private string GetAutomaticBackupDirectoryLabel()
    {
        if (DataRoot is null)
        {
            return "data\\auto-backups";
        }

        return DataRoot.IsPortable
            ? "data\\auto-backups"
            : GetAutomaticBackupDirectory();
    }

    private string GetAutomaticBackupLastStamp()
    {
        var stamp = DataSet.Settings.GetValue("backups", "last_automatic_backup_stamp", string.Empty).Trim();
        return stamp.Length == 14 && stamp.All(char.IsDigit) ? stamp : string.Empty;
    }

    private string GetAutomaticBackupLastPath() =>
        DataRoot is null ? string.Empty : BackupPathPolicy.LocalAutomaticFile(DataRoot.DataPath,
            DataSet.Settings.GetValue("backups", "last_automatic_backup_path")) ?? string.Empty;

    private string FormatAutomaticBackupStamp(string stamp)
    {
        return DateTime.TryParseExact(stamp, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? _dateFormatService.FormatDateTime(parsed, new AppCulturePreferences(
                CurrentSupportedSettings.Language,
                CurrentSupportedSettings.ThousandsSeparator,
                CurrentSupportedSettings.DecimalSeparator))
            : LO("AutomaticBackup.Status.NeverCreated");
    }

    private bool IsAutomaticBackupDue(DateTime now)
    {
        var lastStamp = GetAutomaticBackupLastStamp();
        if (string.IsNullOrWhiteSpace(lastStamp))
        {
            return true;
        }

        if (!DateTime.TryParseExact(lastStamp, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lastBackup))
        {
            return true;
        }

        return lastBackup > now || (now.Date - lastBackup.Date).TotalDays >= CurrentSupportedSettings.AutomaticBackupIntervalDays;
    }

    private bool TrimAutomaticBackupFiles(string completed)
    {
        // Never evict a complete copy on a timer tick or after a partial export.
        try
        {
            var directory = BackupPathPolicy.AutomaticDirectory(DataRoot!.DataPath);
            if (!File.Exists(completed)) return false;
            var older = new List<(string Path, DateTime Timestamp)>();
            foreach (var file in Directory.EnumerateFiles(directory, "*.vehimapbak"))
            {
                if (file == completed || !BackupPathPolicy.IsAutomaticFile(Path.GetFileName(file), out var stamp)
                    || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                older.Add((file, stamp));
            }

            foreach (var item in older.OrderByDescending(file => file.Timestamp).Skip(Math.Max(0, CurrentSupportedSettings.AutomaticBackupKeepCount - 1)))
            {
                File.Delete(ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(DataRoot.DataPath,
                    $"auto-backups/{Path.GetFileName(item.Path)}"));
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    internal async Task PersistSettingsMutationAsync(Action<VehimapSettings> updateSettings, CancellationToken cancellationToken)
    {
        BeginWrite();
        try
        {
            await SaveSettingsCoreAsync(updateSettings, cancellationToken);
        }
        finally
        {
            Volatile.Write(ref _writeInProgress, 0);
        }
    }

    private async Task SaveSettingsCoreAsync(Action<VehimapSettings> updateSettings, CancellationToken cancellationToken)
    {
        var source = DataSet;
        var root = DataRoot ?? throw new DataStoreConflictException();
        var settings = source.Settings;
        var previous = settings.Sections.ToDictionary(pair => pair.Key,
            pair => new Dictionary<string, string>(pair.Value, pair.Value.Comparer), settings.Sections.Comparer);

        try
        {
            updateSettings(settings);
            await _dataStore.SaveAsync(root, source, cancellationToken);
            if (!ReferenceEquals(DataSet, source)) throw new DataStoreConflictException();
        }
        catch
        {
            // A late preference or notification failure must never replace a
            // reloaded fleet or roll back unrelated records in the session.
            settings.Sections.Clear();
            foreach (var (section, values) in previous) settings.Sections.Add(section, values);
            throw;
        }
    }

    private static VehimapDataSet CloneDataSet(VehimapDataSet source) => source.Copy();

    private static void ResetNotificationHistory(VehimapSettings settings)
    {
        foreach (var key in NotificationHistoryKeys)
        {
            settings.SetValue(NotificationsSection, key, string.Empty);
        }
    }

    private sealed class NoOpDataStoreHealthService : IDataStoreHealthService
    {
        public Task<DataStoreHealthReport> CheckAsync(VehimapDataRoot dataRoot, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new DataStoreHealthReport(
                DataStoreHealthStatus.Healthy,
                LO("DataStoreHealth.NoOp.Summary"),
                [LO("DataStoreHealth.NoOp.Detail")],
                Path.Combine(dataRoot.DataPath, "vehimap.db"),
                dataRoot.DataPath));
        }
    }

    private void ApplySupportedSettings(DesktopSupportedSettingsSnapshot settings)
    {
        _supportedSettingsApplied?.Invoke(settings);
        if (_costAnalysisService is LegacyCostAnalysisService legacyCostAnalysisService)
        {
            legacyCostAnalysisService.ApplySupportedSettings(settings);
        }

        if (_updateService is LegacyUpdateService legacyUpdateService)
        {
            legacyUpdateService.ApplySupportedSettings(settings);
        }
    }

    private static string LO(string key) => DesktopLocalization.Localizer.GetString(key);

    private static string LFO(string key, params object?[] args) => DesktopLocalization.Localizer.Format(key, args);

    private string LP(string keyPrefix, int count, params object?[] args) =>
        _pluralizationService.Format(DesktopLocalization.Localizer, keyPrefix, count, args);

    private static string UserFacingError(Exception exception) =>
        UserFacingExceptionMessageService.Describe(exception, DesktopLocalization.Localizer);
}

internal sealed record DesktopSessionLoadResult(
    VehimapDataRoot DataRoot,
    VehimapDataSet DataSet,
    IReadOnlyList<AuditItem> AuditItems,
    IReadOnlyDictionary<string, VehicleMeta> MetaByVehicleId,
    CostAnalysisSummary CostSummary,
    DesktopSupportedSettingsSnapshot SupportedSettings);
