// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Data.Sqlite;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;
using static Vehimap.Storage.Sqlite.SqliteRestoreJournal;
using static Vehimap.Storage.Sqlite.SqliteStoragePaths;

namespace Vehimap.Storage.Sqlite;

// All operations run under the storage lease. SQLite's backup API cannot snapshot
// an unreadable database, so preserve the original files without opening for write.
internal static class DamagedDatabaseRestore
{
    private static readonly string[] Names =
        [DatabaseFileName, DatabaseFileName + "-wal", DatabaseFileName + "-shm", DatabaseFileName + "-journal"];

    internal static async Task<DatabaseRecoveryTarget?> InspectUnderLeaseAsync(
        VehimapDataRoot root, CancellationToken cancellationToken)
    {
        var database = SafePath(root.DataPath, DatabaseFileName);
        if (!File.Exists(database)) return null;
        foreach (var name in Names) SafePath(root.DataPath, name);
        // A bad header plus a hot journal can make even a read-only SQLite open
        // request recovery writes. Do not ask SQLite to process those files.
        var header = new byte[16];
        using (var stream = new FileStream(database, FileMode.Open, FileAccess.Read, FileShare.None))
            stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        if (!header.AsSpan().SequenceEqual("SQLite format 3\0"u8))
            return new DatabaseRecoveryTarget(root, Fingerprint(DatabaseHashes(root)));
        try
        {
            await SqliteVehimapDataStore.ReadUnderLeaseAsync(root, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException
            or SqliteException { SqliteErrorCode: 11 or 26 }) // SQLITE_CORRUPT or SQLITE_NOTADB, not BUSY/IOERR.
        {
            return new DatabaseRecoveryTarget(root, Fingerprint(DatabaseHashes(root)));
        }
    }

    private static string?[] DatabaseHashes(VehimapDataRoot root) =>
        Names.Select(name =>
        {
            var path = SafePath(root.DataPath, name);
            if (Directory.Exists(path)) throw new InvalidDataException("A database path is a directory.");
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        }).ToArray();

    private static string Fingerprint(string?[] hashes) => string.Join(":", hashes);

    internal static async Task<BackupRestoreResult> InstallUnderLeaseAsync(DatabaseRecoveryTarget target, VehimapDataRoot staging,
        int attachmentCount, Action<string>? checkpoint, CancellationToken cancellationToken)
    {
        var root = target.Root;
        if (Exists(root) || PackageImportJournal.Exists(root))
            throw new IOException("Resolve pending storage recovery before replacing a database.");
        if (target != await InspectUnderLeaseAsync(root, cancellationToken).ConfigureAwait(false))
            throw new IOException("Database changed since the failed load.");

        var hashes = DatabaseHashes(root);
        if (hashes[0] is null || target.Fingerprint != Fingerprint(hashes))
            throw new IOException("Database changed before recovery.");
        var attachments = SafePath(root.DataPath, AttachmentsDirectoryName);
        if (File.Exists(attachments)) throw new InvalidDataException("Invalid attachment directory.");
        var hadAttachments = Directory.Exists(attachments);
        var id = Guid.NewGuid().ToString("N");
        var backup = SafePath(root.DataPath, $"{ImportBackupsDirectoryName}/{id}");
        var journal = new RestoreJournal(2, id, true, hadAttachments, hashes[0]!,
            hadAttachments ? HashTree(attachments) : string.Empty, false, hashes);
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(backup);
        try
        {
            Write(root, journal);
        }
        catch
        {
            // Before publication no original has moved. Only remove an empty directory.
            if (!Exists(root))
            {
                try { Directory.Delete(backup); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
        try
        {
            checkpoint?.Invoke("recovery-prepared");
            for (var i = 0; i < Names.Length; i++)
            {
                if (hashes[i] is null) continue;
                File.Move(SafePath(root.DataPath, Names[i]), SafePath(backup, Names[i]));
                if (i == 0) checkpoint?.Invoke("original-database-moved");
            }
            if (hadAttachments)
                Directory.Move(attachments, SafePath(backup, AttachmentsDirectoryName));
            checkpoint?.Invoke("originals-preserved");
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(GetAttachmentsPath(staging), attachments);
            checkpoint?.Invoke("recovery-attachments-installed");
            File.Move(GetDatabasePath(staging), SafePath(root.DataPath, DatabaseFileName));
            checkpoint?.Invoke("recovery-database-installed");
            cancellationToken.ThrowIfCancellationRequested();
            Commit(root, journal);
        }
        catch
        {
            RollBackUnderLease(root);
            throw;
        }
        // The commit marker is durable. A cleanup failure must not invite a second
        // restore: the next load will retry the journal before opening the data.
        try
        {
            checkpoint?.Invoke("recovery-committed");
            RecoverUnderLease(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Keep the committed journal and safety directory intact.
            return new BackupRestoreResult(backup, attachmentCount, CleanupPending: true);
        }
        return new BackupRestoreResult(backup, attachmentCount);
    }

    internal static void Recover(VehimapDataRoot root, RestoreJournal journal, string backup, Action<string>? checkpoint)
    {
        if (journal.RawHashes is not { } hashes || hashes.Length != Names.Length ||
            hashes[0] is null || hashes[0] != journal.DatabaseHash || !journal.HadDatabase)
            throw new InvalidDataException("Invalid database recovery journal.");
        if (journal.Committed)
        {
            if (!File.Exists(SafePath(root.DataPath, DatabaseFileName)) ||
                !Directory.Exists(SafePath(root.DataPath, AttachmentsDirectoryName)))
                throw new InvalidDataException("The committed replacement is incomplete.");
            return;
        }

        // A crash can split the originals across both directories, even during
        // rollback. Verify every original before moving anything on this attempt.
        for (var i = 0; i < Names.Length; i++)
        {
            var saved = SafePath(backup, Names[i]);
            var live = SafePath(root.DataPath, Names[i]);
            if (hashes[i] is not null && Hash(File.Exists(saved) ? saved : live) != hashes[i])
                throw new InvalidDataException("Original database file changed during recovery.");
        }
        var savedAttachments = SafePath(backup, AttachmentsDirectoryName);
        var attachments = SafePath(root.DataPath, AttachmentsDirectoryName);
        if (journal.HadAttachments &&
            HashTree(Directory.Exists(savedAttachments) ? savedAttachments : attachments) != journal.AttachmentsHash)
            throw new InvalidDataException("Original attachments changed during recovery.");

        if (Directory.Exists(savedAttachments) || !journal.HadAttachments)
        {
            if (Directory.Exists(attachments))
                Directory.Move(attachments, SafePath(backup, $"interrupted-attachments-{Guid.NewGuid():N}"));
            if (journal.HadAttachments) Directory.Move(savedAttachments, attachments);
        }
        checkpoint?.Invoke("recovery-rollback-attachments");
        for (var i = Names.Length - 1; i >= 0; i--)
        {
            var saved = SafePath(backup, Names[i]);
            if (hashes[i] is not null && !File.Exists(saved)) continue;
            var live = SafePath(root.DataPath, Names[i]);
            if (File.Exists(live)) File.Move(live, SafePath(backup, $"interrupted-{Guid.NewGuid():N}-{Names[i]}"));
            if (hashes[i] is not null) File.Move(saved, live);
        }
        checkpoint?.Invoke("recovery-rollback-database");
    }
}
