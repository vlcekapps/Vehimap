// SPDX-License-Identifier: GPL-3.0-or-later
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using Vehimap.Application.Abstractions;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.LegacyCompatibility;

public sealed partial class SqliteStorageCompatibilityTests
{
    private static VehimapBackupBundle Replacement() =>
        new(RestoreProcessWorker.Data("Incoming"), [new("attachments/record.txt", [2, 3, 4])]);

    private static async Task<VehimapDataRoot> DamagedFixture(string directory)
    {
        var root = CreateDataRoot(directory);
        Directory.CreateDirectory(root.DataPath);
        await File.WriteAllTextAsync(SqliteVehimapDataStore.GetDatabasePath(root), "damaged database");
        return root;
    }

    [Theory]
    [InlineData("recovery-prepared")]
    [InlineData("original-database-moved")]
    [InlineData("originals-preserved")]
    [InlineData("recovery-attachments-installed")]
    [InlineData("recovery-database-installed")]
    [InlineData("recovery-committed")]
    [InlineData("recovery-rollback-attachments")]
    [InlineData("recovery-rollback-database")]
    public async Task Killed_emergency_restore_never_opens_a_mixed_or_empty_dataset(string phase)
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = await DamagedFixture(directory);
            var rollback = phase.StartsWith("recovery-rollback", StringComparison.Ordinal);
            await KillAtCheckpoint(directory, "replace-damaged", rollback ? "recovery-database-installed" : phase);
            if (rollback) await KillAtCheckpoint(directory, "recover", phase);
            Assert.True(SqliteRestoreJournal.Exists(root));
            var store = new SqliteVehimapDataStore();
            var restored = phase == "recovery-committed";
            if (restored)
            {
                Assert.Equal("Incoming", Assert.Single((await store.LoadAsync(root)).Vehicles).Name);
            }
            else
            {
                await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => store.LoadAsync(root));
                Assert.NotNull(await new SqliteBackupService().InspectAsync(root));
            }
            var original = restored ? Assert.Single(Directory.GetDirectories(Path.Combine(root.DataPath, "import-backups"))) : root.DataPath;
            Assert.Equal("damaged database", await File.ReadAllTextAsync(Path.Combine(original, "vehimap.db")));
            Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(Path.Combine(original, "attachments", "record.txt")));
            if (restored)
                Assert.Equal(new byte[] { 2, 3, 4 }, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, "attachments", "record.txt")));
            Assert.False(SqliteRestoreJournal.Exists(root));
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Emergency_restore_retries_do_not_stage_another_copy_while_recovery_is_pending()
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = await DamagedFixture(directory);
            var checkpoints = new List<string>();
            var service = new SqliteBackupService(new SqliteVehimapDataStore(), new LegacyBackupService(), checkpoints.Add);
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            await KillAtCheckpoint(directory, "replace-damaged", "originals-preserved");
            var journalPath = Path.Combine(root.DataPath, SqliteRestoreJournal.FileName);
            var journal = await File.ReadAllBytesAsync(journalPath);
            var pending = Assert.Single(Directory.GetDirectories(root.DataPath, ".restore-*"));
            for (var attempt = 0; attempt < 2; attempt++)
            {
                await Assert.ThrowsAsync<IOException>(() => service.RecoverAsync(target, Replacement()));
                Assert.Equal(pending, Assert.Single(Directory.GetDirectories(root.DataPath, ".restore-*")));
                Assert.Equal(journal, await File.ReadAllBytesAsync(journalPath));
                Assert.Empty(checkpoints);
            }

            using (SqliteStorageLease.Enter(root)) SqliteRestoreJournal.RecoverUnderLease(root);
            Assert.Equal(target, await service.InspectAsync(root));
            Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, "attachments", "record.txt")));
            await service.RecoverAsync(target, Replacement());
            Assert.Equal("Incoming", Assert.Single((await new SqliteVehimapDataStore().LoadAsync(root)).Vehicles).Name);
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Emergency_restore_does_not_accumulate_empty_safety_copies_when_original_attachment_is_locked()
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = await DamagedFixture(directory);
            var service = new SqliteBackupService();
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            var backups = Path.Combine(root.DataPath, "import-backups");
            using (File.Open(Path.Combine(root.DataPath, "attachments", "record.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                await Assert.ThrowsAsync<IOException>(() => service.RecoverAsync(target, Replacement()));
                Assert.Empty(Directory.GetDirectories(root.DataPath, ".restore-*"));
                Assert.False(SqliteRestoreJournal.Exists(root));
                if (Directory.Exists(backups)) Assert.Empty(Directory.GetDirectories(backups));
            }
            Assert.Equal(target, await service.InspectAsync(root));
            await service.RecoverAsync(target, Replacement());
            Assert.Single(Directory.GetDirectories(backups));
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Emergency_restore_maps_sqlite_capacity_errors_before_installation()
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = await DamagedFixture(directory);
            var service = new SqliteBackupService(new SqliteVehimapDataStore(), new LegacyBackupService(), phase =>
            {
                if (phase == "recovery-staged") throw new SqliteException("SQLITE_FULL", 13);
            });
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            var error = await Assert.ThrowsAsync<DataStoreFullException>(() => service.RecoverAsync(target, Replacement()));
            Assert.IsType<SqliteException>(error.InnerException);
            Assert.Equal(target, await service.InspectAsync(root));
            Assert.Empty(Directory.GetDirectories(root.DataPath, ".restore-*"));
        }
        finally { DeleteTempRoot(directory); }
    }

    [Theory]
    [InlineData("recovery-staged")]
    [InlineData("original-database-moved")]
    [InlineData("originals-preserved")]
    [InlineData("recovery-database-installed")]
    public async Task Injected_disk_full_leaves_original_database_and_attachments_retryable(string failurePoint)
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = await DamagedFixture(directory);
            var service = new SqliteBackupService(new SqliteVehimapDataStore(), new LegacyBackupService(), phase =>
            {
                if (phase == failurePoint) throw new IOException("Simulated disk full", unchecked((int)0x80070070));
            });
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            await Assert.ThrowsAsync<IOException>(() => service.RecoverAsync(target, Replacement()));
            Assert.False(SqliteRestoreJournal.Exists(root));
            Assert.Equal(target, await service.InspectAsync(root));
            Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, "attachments", "record.txt")));
            await new SqliteBackupService().RecoverAsync(target, Replacement());
            Assert.Equal("Incoming", Assert.Single((await new SqliteVehimapDataStore().LoadAsync(root)).Vehicles).Name);
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Emergency_restore_preserves_evidence_when_rollback_itself_is_interrupted()
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = await DamagedFixture(directory);
            var parked = Path.Combine(directory, "parked.db");
            string SafetyFile() => Path.Combine(Assert.Single(Directory.GetDirectories(
                Path.Combine(root.DataPath, "import-backups"))), "vehimap.db");
            var service = new SqliteBackupService(new SqliteVehimapDataStore(), new LegacyBackupService(), phase =>
            {
                if (phase != "recovery-database-installed") return;
                File.Move(SafetyFile(), parked);
                throw new IOException("Interrupt replacement");
            });
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            await Assert.ThrowsAsync<RestoreRollbackPendingException>(() => service.RecoverAsync(target, Replacement()));
            Assert.True(SqliteRestoreJournal.Exists(root));
            var store = new SqliteVehimapDataStore();
            await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadExistingAsync(root));
            Assert.Equal("damaged database", await File.ReadAllTextAsync(parked));
            Assert.True(SqliteRestoreJournal.Exists(root));
            File.Move(parked, SafetyFile());
            await Assert.ThrowsAsync<SqliteException>(() => store.LoadExistingAsync(root));
            Assert.False(SqliteRestoreJournal.Exists(root));
            Assert.Equal(target, await service.InspectAsync(root));
            Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, "attachments", "record.txt")));
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Emergency_restore_preserves_unsupported_schema_and_retries_only_cleanup_after_commit()
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = CreateDataRoot(directory);
            var database = SqliteVehimapDataStore.GetDatabasePath(root);
            await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = database, Pooling = false }.ToString()))
            {
                await connection.OpenAsync();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE schema_migrations SET id = 'future' WHERE id = '2.0-initial';";
                Assert.Equal(1, await command.ExecuteNonQueryAsync());
            }
            var before = await File.ReadAllBytesAsync(database);
            var service = new SqliteBackupService(new SqliteVehimapDataStore(), new LegacyBackupService(), phase =>
            {
                if (phase == "recovery-committed") throw new UnauthorizedAccessException("Simulated cleanup failure");
            });
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            var result = await service.RecoverAsync(target, Replacement());
            Assert.True(result.CleanupPending);
            Assert.Equal(1, result.RestoredAttachmentCount);
            Assert.True(SqliteRestoreJournal.Exists(root));
            var restored = await new SqliteVehimapDataStore().LoadExistingAsync(root);
            Assert.Equal("Incoming", Assert.Single(restored.Vehicles).Name);
            Assert.False(SqliteRestoreJournal.Exists(root));
            Assert.Equal(before, await File.ReadAllBytesAsync(Path.Combine(result.PreRestoreBackupPath!, "vehimap.db")));
        }
        finally { DeleteTempRoot(directory); }
    }

    [Theory]
    [InlineData(SqliteRestoreJournal.FileName)]
    [InlineData(PackageImportJournal.FileName)]
    public async Task Backup_import_never_replays_a_journal_from_the_archive(string journal)
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var service = new SqliteBackupService();
            var archive = Path.Combine(directory, "snapshot.vehimapbak");
            await service.ExportAsync(archive, CreateDataRoot(directory), RestoreProcessWorker.Data("Original"));
            using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
                zip.CreateEntry(journal);
            var error = await Assert.ThrowsAsync<InvalidDataException>(() => service.ImportAsync(archive));
            Assert.Contains("pending storage operation", error.Message);
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Emergency_restore_preserves_raw_sidecars_and_rejects_stale_targets()
    {
        var directory = await PrepareProcessFixture(false);
        try
        {
            var root = CreateDataRoot(directory);
            var service = new SqliteBackupService();
            Assert.Null(await service.InspectAsync(root));
            Assert.False(Directory.Exists(root.DataPath));
            await DamagedFixture(directory);
            var database = SqliteVehimapDataStore.GetDatabasePath(root);
            var stale = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
                await File.WriteAllTextAsync(database + suffix, suffix);
            await Assert.ThrowsAsync<IOException>(() => service.RecoverAsync(stale, Replacement()));
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            var result = await service.RecoverAsync(target, Replacement());
            foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
            {
                Assert.Equal(suffix, await File.ReadAllTextAsync(Path.Combine(result.PreRestoreBackupPath!, "vehimap.db" + suffix)));
                Assert.False(File.Exists(database + suffix));
            }
            Assert.Null(await service.InspectAsync(root));
            await Assert.ThrowsAsync<IOException>(() => service.RecoverAsync(target, Replacement()));
            Assert.Equal("Incoming", Assert.Single((await new SqliteVehimapDataStore().LoadAsync(root)).Vehicles).Name);
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Emergency_restore_accepts_a_managed_document_without_an_assigned_file()
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = await DamagedFixture(directory);
            var service = new SqliteBackupService();
            var data = RestoreProcessWorker.Data("Incoming");
            data.Records[0] = data.Records[0] with { FilePath = "" };
            var archive = Path.Combine(directory, "no-file.vehimapbak");
            await service.ExportAsync(archive, root, data);
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            await service.RecoverAsync(target, await service.ImportAsync(archive));
            var restored = await new SqliteVehimapDataStore().LoadAsync(root);
            Assert.Equal(data.Records[0], Assert.Single(restored.Records));
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Emergency_restore_refuses_missing_attachments_cancellation_and_pending_import()
    {
        var directory = await PrepareProcessFixture(true);
        try
        {
            var root = await DamagedFixture(directory);
            var service = new SqliteBackupService();
            var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
            await Assert.ThrowsAsync<MissingRecoveryAttachmentException>(() => service.RecoverAsync(target, Replacement() with { Attachments = [] }));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RecoverAsync(target, Replacement(), new CancellationToken(true)));
            await File.WriteAllTextAsync(Path.Combine(root.DataPath, PackageImportJournal.FileName), "pending");
            await Assert.ThrowsAsync<IOException>(() => service.RecoverAsync(target, Replacement()));
            Assert.False(SqliteRestoreJournal.Exists(root));
            Assert.Equal("damaged database", await File.ReadAllTextAsync(SqliteVehimapDataStore.GetDatabasePath(root)));
            Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, "attachments", "record.txt")));
        }
        finally { DeleteTempRoot(directory); }
    }
}
