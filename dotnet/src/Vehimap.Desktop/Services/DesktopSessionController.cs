// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Desktop.Localization;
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
    public DatabaseRecoveryTarget? RecoveryTarget { get; private set; }

    public VehimapDataSet DataSet { get; private set; } = new();

    public IReadOnlyList<AuditItem> AuditItems { get; private set; } = [];

    public IReadOnlyDictionary<string, VehicleMeta> MetaByVehicleId => _metaByVehicleId;

    public DataMigrationResult? LastMigrationResult { get; private set; }

    public DataStoreHealthReport? LastDataStoreHealthReport { get; private set; }

    public DesktopSupportedSettingsSnapshot CurrentSupportedSettings { get; private set; } =
        new(30, 30, 31, 1000, false, false, false, false, 1, 30);

    public bool IsLoaded => DataRoot is not null;

    public async Task<DesktopSessionLoadResult> LoadAsync(string appBasePath, CancellationToken cancellationToken = default,
        VehimapDataRoot? recoveryRoot = null)
    {
        RecoveryTarget = null;
        AttemptedRoot = recoveryRoot ?? _bootstrapper.ResolveRoot(appBasePath);
        VehimapBootstrapResult result;
        try
        {
            result = await _bootstrapper.LoadRootAsync(AttemptedRoot, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !IsLoaded && recoveryRoot is null
            && _backupService is IDamagedDatabaseRecovery recovery)
        {
            RecoveryTarget = await ProbeRecoveryAsync(recovery, AttemptedRoot, cancellationToken).ConfigureAwait(false);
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

        await _dataStore.SaveAsync(DataRoot, DataSet, cancellationToken).ConfigureAwait(false);
    }

    public void RestoreDataSet(VehimapDataSet dataSet)
    {
        DataSet = dataSet;
        AuditItems = DataRoot is null ? [] : _auditService.BuildAudit(DataRoot, DataSet);
        RebuildMetaLookup();
        CurrentSupportedSettings = _supportedSettingsService.Read(DataSet.Settings, CurrentSupportedSettings.RunAtStartup);
        ApplySupportedSettings(CurrentSupportedSettings);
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

    public async Task<BackupRestoreResult> RestoreBackupAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        if (DataRoot is null)
        {
            return new BackupRestoreResult(null, 0);
        }

        var bundle = await _backupService.ImportAsync(backupPath, cancellationToken).ConfigureAwait(false);
        ResetNotificationHistory(bundle.Data.Settings);
        var result = await _backupService.RestoreAsync(DataRoot, bundle, cancellationToken).ConfigureAwait(false);
        RestoreDataSet(CloneDataSet(bundle.Data));
        LastDataStoreHealthReport = await _dataStoreHealthService.CheckAsync(DataRoot, cancellationToken).ConfigureAwait(false);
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
        await _autostartService.SetEnabledAsync(snapshot.RunAtStartup, cancellationToken).ConfigureAwait(false);
        await PersistSettingsMutationAsync(
                settings =>
                {
                    _supportedSettingsService.Apply(settings, snapshot);
                    ResetNotificationHistory(settings);
                },
                cancellationToken)
            .ConfigureAwait(false);
        CurrentSupportedSettings = snapshot;
        ApplySupportedSettings(CurrentSupportedSettings);
    }

    public async Task<bool> ShouldShowAndRememberDueNotificationAsync(string notificationKey, DateOnly today, CancellationToken cancellationToken = default)
    {
        if (DataRoot is null || string.IsNullOrWhiteSpace(notificationKey) || string.Equals(notificationKey, "none", StringComparison.Ordinal))
        {
            return false;
        }

        var todayKey = today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var lastDay = DataSet.Settings.GetValue(NotificationsSection, DesktopLastAlertDayKey, string.Empty).Trim();
        var lastSignature = DataSet.Settings.GetValue(NotificationsSection, DesktopLastAlertSignatureKey, string.Empty).Trim();
        if (string.Equals(lastDay, todayKey, StringComparison.Ordinal)
            && string.Equals(lastSignature, notificationKey, StringComparison.Ordinal))
        {
            return false;
        }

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

    public string GetAutomaticBackupDirectoryPath() =>
        GetAutomaticBackupDirectory();

    public string GetPreMigrationBackupPath()
    {
        var lastRunPath = LastMigrationResult?.PreMigrationBackupPath;
        if (!string.IsNullOrWhiteSpace(lastRunPath))
        {
            return lastRunPath;
        }

        return DataSet.Settings.GetValue("migration", "pre_migration_backup_path", string.Empty).Trim();
    }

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
            TrimAutomaticBackupFiles();
            return new AutomaticBackupResult(false, false, string.Empty, LO("AutomaticBackup.Result.NotDue"));
        }

        return await CreateAutomaticBackupAsync(cancellationToken).ConfigureAwait(false);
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
            var backupPath = GetAutomaticBackupPath(now);
            Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
            var exportResult = await _backupService.ExportAsync(backupPath, DataRoot, DataSet, cancellationToken).ConfigureAwait(false);
            await PersistSettingsMutationAsync(
                    settings =>
                    {
                        settings.SetValue("backups", "last_automatic_backup_stamp", now.ToString("yyyyMMddHHmmss"));
                        settings.SetValue("backups", "last_automatic_backup_path", backupPath);
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            TrimAutomaticBackupFiles();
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

    private string GetAutomaticBackupPath(DateTime now)
    {
        return Path.Combine(GetAutomaticBackupDirectory(), $"Vehimap_auto_{now:yyyy-MM-dd_HH-mm-ss}.vehimapbak");
    }

    private string GetAutomaticBackupLastStamp()
    {
        var stamp = DataSet.Settings.GetValue("backups", "last_automatic_backup_stamp", string.Empty).Trim();
        return stamp.Length == 14 && stamp.All(char.IsDigit) ? stamp : string.Empty;
    }

    private string GetAutomaticBackupLastPath() =>
        DataSet.Settings.GetValue("backups", "last_automatic_backup_path", string.Empty).Trim();

    private string FormatAutomaticBackupStamp(string stamp)
    {
        return DateTime.TryParseExact(stamp, "yyyyMMddHHmmss", null, DateTimeStyles.None, out var parsed)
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

        if (!DateTime.TryParseExact(lastStamp, "yyyyMMddHHmmss", null, DateTimeStyles.None, out var lastBackup))
        {
            return true;
        }

        return (now.Date - lastBackup.Date).TotalDays >= CurrentSupportedSettings.AutomaticBackupIntervalDays;
    }

    private void TrimAutomaticBackupFiles()
    {
        var backupDirectory = GetAutomaticBackupDirectory();
        if (string.IsNullOrWhiteSpace(backupDirectory) || !Directory.Exists(backupDirectory))
        {
            return;
        }

        var files = Directory
            .GetFiles(backupDirectory, "*.vehimapbak", SearchOption.TopDirectoryOnly)
            .OrderByDescending(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ToList();

        while (files.Count > CurrentSupportedSettings.AutomaticBackupKeepCount)
        {
            try
            {
                File.Delete(files[^1]);
            }
            catch
            {
            }

            files.RemoveAt(files.Count - 1);
        }
    }

    private async Task PersistSettingsMutationAsync(Action<VehimapSettings> updateSettings, CancellationToken cancellationToken)
    {
        var rollbackDataSet = CloneDataSet(DataSet);
        var rollbackSupportedSettings = CurrentSupportedSettings;

        try
        {
            updateSettings(DataSet.Settings);
            await PersistAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            RestoreDataSet(rollbackDataSet);
            CurrentSupportedSettings = rollbackSupportedSettings;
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
