// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using Vehimap.Application.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;

namespace Vehimap.Storage.Sqlite;

public sealed class SqliteBackupService : IBackupService, IDamagedDatabaseRecovery, ICheckedBackupRestore
{
    private const string ManifestFileName = "manifest.ini";
    private const string ManifestHeader = "# Vehimap backup v7";

    private static readonly string[] LegacyFileNames =
    [
        "vehicles.tsv",
        "history.tsv",
        "fuel.tsv",
        "records.tsv",
        "vehicle_meta.tsv",
        "reminders.tsv",
        "maintenance.tsv",
        "settings.ini"
    ];

    private readonly IVehimapDataStore _dataStore;
    private readonly IBackupService _legacyBackupService;
    private readonly Action<string>? _restoreCheckpoint;

    public SqliteBackupService()
        : this(new SqliteVehimapDataStore(), CreateLegacyBackupService(null))
    {
    }

    public SqliteBackupService(IAppLocalizer localizer)
        : this(new SqliteVehimapDataStore(), CreateLegacyBackupService(localizer))
    {
    }

    public SqliteBackupService(IVehimapDataStore dataStore, IBackupService legacyBackupService)
        : this(dataStore, legacyBackupService, null)
    {
    }

    internal SqliteBackupService(IVehimapDataStore dataStore, IBackupService legacyBackupService, Action<string>? restoreCheckpoint)
    {
        _dataStore = dataStore;
        _legacyBackupService = legacyBackupService;
        _restoreCheckpoint = restoreCheckpoint;
    }

    private static IBackupService CreateLegacyBackupService(IAppLocalizer? localizer) =>
        new LegacyBackupService(localizer);

    public async Task<BackupExportResult> ExportAsync(
        string backupPath,
        VehimapDataRoot dataRoot,
        VehimapDataSet dataSet,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ExportFilePolicy.CheckDestination(backupPath, "vehimapbak");
        using var output = new StagedExportFile(backupPath);
        using var lease = SqliteStorageLease.EnterStable(dataRoot);
        var tempDirectory = CreateTemporaryDirectory("vehimap-backup");
        try
        {
            var tempRoot = new VehimapDataRoot(tempDirectory, tempDirectory, true);
            // The editor may change the live list while the database write is in flight.
            var snapshot = dataSet.DetachedCopy();
            await _dataStore.SaveAsync(tempRoot, snapshot, cancellationToken).ConfigureAwait(false);

            var attachments = await ArchiveAttachments.CopyAsync(dataRoot, snapshot.Records, tempDirectory, cancellationToken)
                .ConfigureAwait(false);

            await File.WriteAllTextAsync(
                    Path.Combine(tempDirectory, ManifestFileName),
                    BuildManifest(),
                    new UTF8Encoding(false),
                    cancellationToken)
                .ConfigureAwait(false);

            AtomicArchiveWriter.CreateFromDirectory(tempDirectory, output, cancellationToken);
            return new BackupExportResult(backupPath, attachments.IncludedCount, attachments.MissingCount);
        }
        finally
        {
            TryDeleteDirectory(tempDirectory);
        }
    }

    public async Task<VehimapBackupBundle> ImportAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (SafeDataArchive.HasLegacyBackupHeader(backupPath))
            return await _legacyBackupService.ImportAsync(backupPath, cancellationToken).ConfigureAwait(false);
        var tempDirectory = CreateTemporaryDirectory("vehimap-backup-import");
        try
        {
            await SafeDataArchive.ExtractAsync(backupPath, tempDirectory, cancellationToken).ConfigureAwait(false);

            if (!IsSqliteBackup(tempDirectory))
            {
                throw new InvalidDataException("Archive is not a supported SQLite backup.");
            }

            var tempRoot = new VehimapDataRoot(tempDirectory, tempDirectory, true);
            if (SqliteRestoreJournal.Exists(tempRoot) || PackageImportJournal.Exists(tempRoot))
                throw new InvalidDataException("A backup cannot contain a pending storage operation.");
            var data = await _dataStore.LoadAsync(tempRoot, cancellationToken).ConfigureAwait(false);
            var attachments = await ReadAttachmentsAsync(tempRoot, cancellationToken).ConfigureAwait(false);
            return new VehimapBackupBundle(data, attachments);
        }
        finally
        {
            TryDeleteDirectory(tempDirectory);
        }
    }

    public async Task<DatabaseRecoveryTarget?> InspectAsync(VehimapDataRoot root, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var lease = SqliteStorageLease.EnterStable(root);
        return await DamagedDatabaseRestore.InspectUnderLeaseAsync(root, cancellationToken).ConfigureAwait(false);
    }

    public Task<BackupRestoreResult> RecoverAsync(DatabaseRecoveryTarget target, VehimapBackupBundle backup,
        CancellationToken cancellationToken = default) =>
        RestoreCoreAsync(target.Root, backup, target, cancellationToken);

    public Task<BackupRestoreResult> RestoreAsync(
        VehimapDataRoot dataRoot,
        VehimapBackupBundle backupBundle,
        CancellationToken cancellationToken = default) =>
        RestoreCoreAsync(dataRoot, backupBundle, null, cancellationToken);

    public Task<BackupRestoreResult> RestoreIfUnchangedAsync(VehimapDataRoot root, VehimapBackupBundle backup,
        VehimapDataSet current, CancellationToken cancellationToken = default) =>
        RestoreCoreAsync(root, backup, null, cancellationToken, current.PersistedSnapshot ?? throw new DataStoreConflictException());

    private async Task<BackupRestoreResult> RestoreCoreAsync(
        VehimapDataRoot dataRoot, VehimapBackupBundle backupBundle,
        DatabaseRecoveryTarget? recoveryTarget, CancellationToken cancellationToken, VehimapDataSet? expected = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(dataRoot.DataPath);
        // A pending operation must block emergency replacement before it consumes
        // space for another copy. The staged database has its own, separate lease.
        using var recoveryLease = recoveryTarget is null ? null : SqliteStorageLease.EnterStable(dataRoot);
        var stagingPath = Path.Combine(dataRoot.DataPath, $".restore-{Guid.NewGuid():N}");
        var stagingRoot = new VehimapDataRoot(stagingPath, stagingPath, true);
        var installing = false;
        try
        {
            Directory.CreateDirectory(SqliteStoragePaths.GetAttachmentsPath(stagingRoot));
            var paths = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (var attachment in backupBundle.Attachments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var targetPath = SqliteStoragePaths.ResolveManagedAttachmentPath(stagingRoot, attachment.RelativePath);
                if (string.IsNullOrEmpty(targetPath) || !paths.Add(targetPath))
                    throw new InvalidDataException("Backup contains an empty or duplicate attachment path.");
                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                await File.WriteAllBytesAsync(targetPath, attachment.Content, cancellationToken).ConfigureAwait(false);
            }
            // Validate the incoming database before touching any live file, including
            // malformed rows that would cause the real SQLite transaction to fail.
            await _dataStore.SaveAsync(stagingRoot, backupBundle.Data.DetachedCopy(), cancellationToken).ConfigureAwait(false);
            if (recoveryTarget is not null)
                SqliteDatabaseSnapshot.ConsolidateStagedDatabase(SqliteStoragePaths.GetDatabasePath(stagingRoot));
            var verified = await _dataStore.LoadAsync(stagingRoot, cancellationToken).ConfigureAwait(false);
            SqliteDataMigrationService.VerifyRoundTrip(backupBundle.Data, verified);
            foreach (var record in verified.Records.Where(r => r.AttachmentMode == VehicleRecordAttachmentMode.Managed
                && !string.IsNullOrWhiteSpace(r.FilePath)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var attachment = SqliteStoragePaths.ResolveManagedAttachmentPath(stagingRoot, record.FilePath);
                if (recoveryTarget is not null && !File.Exists(attachment))
                    throw new MissingRecoveryAttachmentException();
            }
            if (recoveryTarget is not null)
            {
                // Only move a self-contained database. Never pair a staged WAL
                // with the unreadable database's original sidecars.
                var stagedDb = SqliteStoragePaths.GetDatabasePath(stagingRoot);
                if (File.Exists(stagedDb + "-wal") || File.Exists(stagedDb + "-journal"))
                    throw new InvalidDataException("Staged database is not self-contained.");
                _restoreCheckpoint?.Invoke("recovery-staged");
                installing = true;
                var backup = await DamagedDatabaseRestore.InstallUnderLeaseAsync(
                    recoveryTarget, stagingRoot, _restoreCheckpoint, cancellationToken).ConfigureAwait(false);
                return new BackupRestoreResult(backup, paths.Count);
            }
            using var lease = SqliteStorageLease.EnterStable(dataRoot);
            if (expected is not null)
            {
                var database = SqliteRestoreJournal.SafePath(dataRoot.DataPath, SqliteStoragePaths.DatabaseFileName);
                if (!File.Exists(database) || !SqliteDataMigrationService.SameData(expected,
                        await SqliteVehimapDataStore.ReadUnderLeaseAsync(dataRoot, cancellationToken).ConfigureAwait(false)))
                    throw new DataStoreConflictException();
            }
            var attachmentsRoot = SqliteRestoreJournal.SafePath(dataRoot.DataPath, SqliteStoragePaths.AttachmentsDirectoryName);
            var hadAttachments = Directory.Exists(attachmentsRoot);
            var backupRoot = SqliteRestoreJournal.SafePath(dataRoot.DataPath, SqliteStoragePaths.ImportBackupsDirectoryName);
            var preRestoreBackupPath = Path.Combine(backupRoot, Guid.NewGuid().ToString("N"));
            RestoreJournal journal;
            try
            {
                BackupCurrentDataBeforeRestore(dataRoot, preRestoreBackupPath, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                journal = SqliteRestoreJournal.Prepare(dataRoot, preRestoreBackupPath,
                    File.Exists(SqliteStoragePaths.GetDatabasePath(dataRoot)), hadAttachments);
            }
            catch
            {
                // Only this attempt's unpublished copy is disposable. Live files are still untouched.
                if (!SqliteRestoreJournal.Exists(dataRoot)) SqliteRestoreJournal.TryDiscardScratch(preRestoreBackupPath);
                throw;
            }
            installing = true;
            try
            {
                _restoreCheckpoint?.Invoke("prepared");
                if (hadAttachments)
                    Directory.Move(attachmentsRoot, Path.Combine(preRestoreBackupPath, SqliteRestoreJournal.ReplacedAttachments));
                _restoreCheckpoint?.Invoke("attachments-removed");
                Directory.Move(SqliteStoragePaths.GetAttachmentsPath(stagingRoot), attachmentsRoot);
                _restoreCheckpoint?.Invoke("attachments-installed");
                cancellationToken.ThrowIfCancellationRequested();
                SqliteDatabaseSnapshot.Replace(SqliteStoragePaths.GetDatabasePath(stagingRoot),
                    SqliteRestoreJournal.SafePath(dataRoot.DataPath, SqliteStoragePaths.DatabaseFileName));
                _restoreCheckpoint?.Invoke("database-installed");
                cancellationToken.ThrowIfCancellationRequested();
                SqliteRestoreJournal.Commit(dataRoot, journal);
            }
            catch
            {
                // A failed rollback keeps the journal and all safety files, so normal
                // storage access fails closed or retries recovery on the next start.
                RollBackUnderLease(dataRoot);
                throw;
            }
            backupBundle.Data.PersistedSnapshot = verified.PersistedSnapshot;
            // Never report a failed replacement once its commit marker is durable.
            // Leave cleanup for the next load if the journal cannot be retired now.
            try
            {
                _restoreCheckpoint?.Invoke("committed");
                SqliteRestoreJournal.RecoverUnderLease(dataRoot);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return new BackupRestoreResult(preRestoreBackupPath, paths.Count, CleanupPending: true);
            }
            return new BackupRestoreResult(preRestoreBackupPath, paths.Count);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 13)
        {
            // Schema creation and journal consolidation can also report SQLITE_FULL.
            throw new DataStoreFullException(ex);
        }
        finally
        {
            // A journal from an earlier attempt never owns this attempt's staging directory.
            if (!installing || !SqliteRestoreJournal.Exists(dataRoot)) TryDeleteDirectory(stagingPath);
        }
    }

    private static void RollBackUnderLease(VehimapDataRoot root)
    {
        try { SqliteRestoreJournal.RecoverUnderLease(root); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
        {
            throw new RestoreRollbackPendingException(ex is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 13 }
                ? new DataStoreFullException(ex) : ex);
        }
    }

    private static string BuildManifest()
    {
        var builder = new StringBuilder();
        builder.AppendLine(ManifestHeader);
        builder.AppendLine("storage=sqlite");
        builder.AppendLine("schema=2.0");
        builder.AppendLine("database=vehimap.db");
        builder.AppendLine("attachments=attachments");
        builder.AppendLine($"created_utc={DateTime.UtcNow:O}");
        return builder.ToString();
    }

    private static bool IsSqliteBackup(string directory)
    {
        var manifestPath = Path.Combine(directory, ManifestFileName);
        var databasePath = Path.Combine(directory, SqliteStoragePaths.DatabaseFileName);
        if (!File.Exists(manifestPath) || !File.Exists(databasePath))
        {
            return false;
        }

        var firstLine = File.ReadLines(manifestPath, Encoding.UTF8).FirstOrDefault() ?? string.Empty;
        return string.Equals(firstLine.Trim(), ManifestHeader, StringComparison.Ordinal);
    }

    private static async Task<IReadOnlyList<ManagedAttachment>> ReadAttachmentsAsync(
        VehimapDataRoot tempRoot,
        CancellationToken cancellationToken)
    {
        var attachmentsRoot = SqliteStoragePaths.GetAttachmentsPath(tempRoot);
        if (!Directory.Exists(attachmentsRoot))
        {
            return [];
        }

        var attachments = new List<ManagedAttachment>();
        foreach (var file in Directory.GetFiles(attachmentsRoot, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relativeToAttachments = Path.GetRelativePath(attachmentsRoot, file).Replace('\\', '/');
            var relativePath = $"{SqliteStoragePaths.AttachmentsDirectoryName}/{relativeToAttachments}";
            var content = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
            attachments.Add(new ManagedAttachment(relativePath, content));
        }

        return attachments;
    }

    private static void BackupCurrentDataBeforeRestore(VehimapDataRoot dataRoot, string backupPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(backupPath);

        var databasePath = SqliteRestoreJournal.SafePath(dataRoot.DataPath, SqliteStoragePaths.DatabaseFileName);
        if (File.Exists(databasePath))
        {
            SqliteDatabaseSnapshot.Copy(databasePath, Path.Combine(backupPath, SqliteStoragePaths.DatabaseFileName));
        }

        foreach (var legacyFileName in LegacyFileNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourcePath = SqliteRestoreJournal.SafePath(dataRoot.DataPath, legacyFileName);
            if (File.Exists(sourcePath))
            {
                File.Copy(sourcePath, Path.Combine(backupPath, legacyFileName), overwrite: true);
            }
        }

        var attachmentsRoot = SqliteRestoreJournal.SafePath(dataRoot.DataPath, SqliteStoragePaths.AttachmentsDirectoryName);
        if (Directory.Exists(attachmentsRoot))
        {
            SqliteRestoreJournal.CopyDirectory(attachmentsRoot, Path.Combine(backupPath, SqliteStoragePaths.AttachmentsDirectoryName), cancellationToken);
        }
    }

    private static string CreateTemporaryDirectory(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
        }
    }
}
