// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Microsoft.Data.Sqlite;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.LegacyCompatibility;

public sealed partial class SqliteStorageCompatibilityTests
{
    [Fact]
    public async Task SQLite_attachment_cleanup_keeps_a_file_referenced_after_the_original_delete()
    {
        var temp = CreateTempRoot("vehimap-attachment-cleanup");
        try
        {
            var root = CreateDataRoot(temp);
            var store = new SqliteVehimapDataStore();
            var data = BuildSampleDataSet();
            var document = data.Records.Single(r => r.Id == "rec_1");
            var path = ManagedAttachmentPathGuard.ResolveManagedAttachmentPath(root.DataPath, document.FilePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, "keep");
            await store.SaveAsync(root, data);
            data.Records.Remove(document);
            await store.SaveAsync(root, data);

            var other = await store.LoadAsync(root);
            other.Records.Add(document with { Id = "new_reference" });
            await store.SaveAsync(root, other);
            Assert.Throws<DataStoreConflictException>(() => store.RunAttachmentCleanup(root, data, () => File.Delete(path)));
            Assert.Equal("keep", await File.ReadAllTextAsync(path));

            other.Records.RemoveAll(r => r.Id == "new_reference");
            await store.SaveAsync(root, other);
            using (SqliteStorageLease.Enter(root))
                Assert.ThrowsAny<IOException>(() => store.RunAttachmentCleanup(root, other, () => File.Delete(path)));
            Assert.True(File.Exists(path));
            store.RunAttachmentCleanup(root, other, () =>
            {
                Assert.ThrowsAny<IOException>(() => SqliteStorageLease.Enter(root).Dispose());
                File.Delete(path);
            });
            Assert.False(File.Exists(path));
            SqliteDataMigrationService.VerifyRoundTrip(other, await store.LoadAsync(root));
        }
        finally { DeleteTempRoot(temp); }
    }

    [Fact]
    public async Task SQLite_snapshot_capacity_error_is_localized_and_the_destination_can_be_retried()
    {
        var temp = CreateTempRoot("vehimap-snapshot-full");
        try
        {
            var source = CreateDataRoot(Path.Combine(temp, "source"));
            var destination = CreateDataRoot(Path.Combine(temp, "destination"));
            var store = new SqliteVehimapDataStore();
            var incoming = RestoreProcessWorker.Data("Incoming");
            incoming.Settings.SetValue("test", "large", new string('x', 1024 * 1024));
            var original = RestoreProcessWorker.Data("Original");
            await store.SaveAsync(source, incoming);
            await store.SaveAsync(destination, original);
            using (var from = OpenDatabase(source))
            using (var to = OpenDatabase(destination))
            using (var command = to.CreateCommand())
            {
                command.CommandText = "PRAGMA page_count;";
                var pages = (long)command.ExecuteScalar()!;
                command.CommandText = $"PRAGMA max_page_count={pages};";
                Assert.Equal(pages, (long)command.ExecuteScalar()!);
                var failure = Assert.Throws<DataStoreFullException>(() => SqliteDatabaseSnapshot.Backup(from, to));
                Assert.Equal(13, Assert.IsType<SqliteException>(failure.InnerException).SqliteErrorCode);
                foreach (var culture in new[] { "cs-CZ", "en-US" })
                {
                    var localizer = new ResourceAppLocalizer(CultureInfo.GetCultureInfo(culture));
                    Assert.Equal(localizer.GetString("Error.Detail.DiskFull"),
                        UserFacingExceptionMessageService.Describe(failure, localizer));
                }
            }
            SqliteDataMigrationService.VerifyRoundTrip(original, await store.LoadAsync(destination));
            SqliteDatabaseSnapshot.Replace(SqliteVehimapDataStore.GetDatabasePath(source),
                SqliteVehimapDataStore.GetDatabasePath(destination));
            SqliteDataMigrationService.VerifyRoundTrip(incoming, await store.LoadAsync(destination));
        }
        finally { DeleteTempRoot(temp); }
    }

    [Fact]
    public async Task SQLite_page_limit_during_insert_rolls_back_and_allows_retry()
    {
        var temp = CreateTempRoot("vehimap-sqlite-full");
        try
        {
            var root = CreateDataRoot(temp);
            var store = new SqliteVehimapDataStore();
            var original = BuildSampleDataSet();
            await store.SaveAsync(root, original);
            var edit = original.Copy();
            edit.Settings.SetValue("test", "large", new string('x', 1024 * 1024));
            using (var connection = OpenDatabase(root))
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA page_count;";
                var pages = (long)command.ExecuteScalar()!;
                command.CommandText = $"PRAGMA max_page_count={pages};";
                Assert.Equal(pages, (long)command.ExecuteScalar()!);
                var error = await Assert.ThrowsAsync<DataStoreFullException>(() =>
                    SqliteVehimapDataStore.WriteSnapshotAsync(connection, edit, CancellationToken.None));
                Assert.Equal(13, Assert.IsType<SqliteException>(error.InnerException).SqliteErrorCode);
                foreach (var culture in new[] { "en-US", "cs-CZ" })
                {
                    var localizer = new ResourceAppLocalizer(CultureInfo.GetCultureInfo(culture));
                    Assert.Equal(localizer.GetString("Error.Detail.DiskFull"),
                        UserFacingExceptionMessageService.Describe(error, localizer));
                }
            }
            SqliteDataMigrationService.VerifyRoundTrip(original, await store.LoadAsync(root));
            await store.SaveAsync(root, edit);
            SqliteDataMigrationService.VerifyRoundTrip(edit, await store.LoadAsync(root));
        }
        finally { DeleteTempRoot(temp); }
    }

    [Fact]
    public async Task Repair_schedule_copies_are_independent_and_a_new_commit_does_not_advance_a_stale_copy()
    {
        var temp = CreateTempRoot("vehimap-stale-repair");
        try
        {
            var root = CreateDataRoot(temp);
            var store = new SqliteVehimapDataStore();
            var first = BuildSampleDataSet();
            first.Repairs.Add(new VehicleRepair("repair", "veh_1", "Repair", "", "2026-03-01", "2026-04-04",
                7, VehicleRepair.Waiting, "", "", [new("2026-03-02", "2026-04-03", "2026-04-04", "Original")]));
            await store.SaveAsync(root, first);
            var other = first.Copy();
            var changes = first.Repairs[0].ScheduleChanges;
            changes[0] = changes[0] with { Reason = "Updated" };
            Assert.Equal("Original", other.Repairs[0].ScheduleChanges[0].Reason);
            await store.SaveAsync(root, first);
            await Assert.ThrowsAsync<DataStoreConflictException>(() => store.SaveAsync(root, other));
            SqliteDataMigrationService.VerifyRoundTrip(first, await store.LoadAsync(root));
        }
        finally { DeleteTempRoot(temp); }
    }

    [Fact]
    public async Task Stale_session_cannot_replace_committed_WAL_changes_even_after_export_or_rollback()
    {
        var temp = CreateTempRoot("vehimap-stale-wal");
        try
        {
            var root = CreateDataRoot(temp);
            var store = new SqliteVehimapDataStore();
            await store.SaveAsync(root, BuildSampleDataSet());
            var first = await store.LoadAsync(root);
            var rollback = first.Copy();
            using var other = OpenDatabase(root);
            using var command = other.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; UPDATE vehicles SET name='Newer';";
            command.ExecuteNonQuery();
            Assert.True(new FileInfo(SqliteVehimapDataStore.GetDatabasePath(root) + "-wal").Length > 0);

            first.Settings.SetValue("app", "language", "en-US");
            await new SqliteBackupService().ExportAsync(Path.Combine(temp, "local.vehimapbak"), root, first);
            await Assert.ThrowsAsync<DataStoreConflictException>(() => store.SaveAsync(root, first));
            await Assert.ThrowsAsync<DataStoreConflictException>(() => store.SaveAsync(root, rollback));
            await Assert.ThrowsAsync<DataStoreConflictException>(() => store.SaveAsync(root, new VehimapDataSet()));

            var fresh = await store.LoadAsync(root);
            Assert.Equal("Newer", Assert.Single(fresh.Vehicles).Name);
            Assert.Empty(fresh.Settings.GetValue("app", "language"));
            fresh.Settings.SetValue("app", "language", "cs-CZ");
            await store.SaveAsync(root, fresh);
            await store.SaveAsync(root, fresh);
            SqliteDataMigrationService.VerifyRoundTrip(fresh, await store.LoadAsync(root));
        }
        finally { DeleteTempRoot(temp); }
    }

    [Theory]
    [InlineData("-wal")]
    [InlineData("-shm")]
    [InlineData("-journal")]
    public async Task Missing_database_with_orphaned_sidecar_cannot_be_initialized_or_migrated(string suffix)
    {
        var temp = CreateTempRoot("vehimap-missing-db-sidecar");
        try
        {
            var root = CreateDataRoot(temp);
            var store = new SqliteVehimapDataStore();
            var path = SqliteVehimapDataStore.GetDatabasePath(root);
            await Assert.ThrowsAsync<ExistingDatabaseMissingException>(() => store.LoadExistingAsync(root));
            Assert.False(Directory.Exists(root.DataPath));
            Directory.CreateDirectory(root.DataPath);
            var legacy = Path.Combine(root.DataPath, "settings.ini");
            await File.WriteAllTextAsync(legacy, "[app]");
            await File.WriteAllTextAsync(path + suffix, "preserve");
            var migration = new SqliteDataMigrationService(new LegacyVehimapDataStore(), store);
            await Assert.ThrowsAsync<ExistingDatabaseMissingException>(() => migration.MigrateIfNeededAsync(root));
            await Assert.ThrowsAsync<ExistingDatabaseMissingException>(() => store.LoadAsync(root));
            await Assert.ThrowsAsync<ExistingDatabaseMissingException>(() => store.SaveAsync(root, new VehimapDataSet()));
            await Assert.ThrowsAsync<ExistingDatabaseMissingException>(() =>
                new SqliteBackupService().RestoreAsync(root, Replacement()));
            Assert.False(File.Exists(path));
            Assert.Equal("preserve", await File.ReadAllTextAsync(path + suffix));
            Assert.Equal("[app]", await File.ReadAllTextAsync(legacy));
            Assert.False(Directory.Exists(Path.Combine(root.DataPath, "import-backups")));
            Assert.False(Directory.Exists(Path.Combine(root.DataPath, "migration-backups")));
        }
        finally { DeleteTempRoot(temp); }
    }

    [Fact]
    public async Task Missing_database_during_an_edit_is_not_recreated_from_memory()
    {
        var temp = CreateTempRoot("vehimap-missing-db");
        try
        {
            var root = CreateDataRoot(temp);
            var store = new SqliteVehimapDataStore();
            var data = await store.LoadAsync(root);
            var path = SqliteVehimapDataStore.GetDatabasePath(root);
            File.Move(path, path + ".saved");
            await Assert.ThrowsAsync<DataStoreConflictException>(() => store.SaveAsync(root, data));
            Assert.False(File.Exists(path));
        }
        finally { DeleteTempRoot(temp); }
    }

    [Fact]
    public async Task Successful_restore_rebases_the_restored_copy_but_not_an_older_editor()
    {
        var temp = CreateTempRoot("vehimap-restore-baseline");
        try
        {
            var root = CreateDataRoot(temp);
            var store = new SqliteVehimapDataStore();
            var previous = BuildSampleDataSet("Previous");
            await store.SaveAsync(root, previous);
            var service = new SqliteBackupService();
            var path = Path.Combine(temp, "restore.vehimapbak");
            await service.ExportAsync(path, root, BuildSampleDataSet("Incoming"));
            var bundle = await service.ImportAsync(path);
            bundle.Data.Settings.SetValue("notifications", "last_desktop_alert_day", "");
            await service.RestoreAsync(root, bundle);
            await Assert.ThrowsAsync<DataStoreConflictException>(() => store.SaveAsync(root, previous));
            var restored = bundle.Data.Copy();
            restored.Settings.SetValue("app", "language", "cs-CZ");
            await store.SaveAsync(root, restored);
            SqliteDataMigrationService.VerifyRoundTrip(restored, await store.LoadAsync(root));
        }
        finally { DeleteTempRoot(temp); }
    }

    [Fact]
    public async Task Package_merge_refuses_a_competing_write_after_copy_and_can_retry_after_reload()
    {
        var temp = CreateTempRoot("vehimap-stale-import");
        try
        {
            var root = CreateDataRoot(temp);
            var source = CreateDataRoot(Path.Combine(temp, "source"));
            var store = new SqliteVehimapDataStore();
            var data = BuildSampleDataSet("Original");
            await store.SaveAsync(root, data);
            var file = Path.Combine(source.DataPath, "attachments", "veh_1", "faktura.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, "Attachment");
            var package = Path.Combine(temp, "import.vehimapvehicle");
            var service = new VehiclePackageService(null, phase =>
            {
                if (phase != "before-commit") return;
                using var other = OpenDatabase(root);
                using var command = other.CreateCommand();
                command.CommandText = "UPDATE settings SET setting_value='77';";
                Assert.Equal(1, command.ExecuteNonQuery());
            });
            await service.ExportVehicleAsync(package, source, BuildSampleDataSet("Incoming"), "veh_1");
            await Assert.ThrowsAsync<DataStoreConflictException>(() => service.ImportVehicleAsync(package, root, data));
            Assert.False(PackageImportJournal.Exists(root));
            Assert.Empty(Directory.GetFiles(Path.Combine(root.DataPath, "attachments"), "*", SearchOption.AllDirectories));
            var fresh = await store.LoadAsync(root);
            Assert.Single(fresh.Vehicles);
            Assert.Equal("77", fresh.Settings.GetValue("reminders", "technical_reminder_days"));
            var retry = await new VehiclePackageService().ImportVehicleAsync(package, root, fresh);
            await store.SaveAsync(root, retry.DataSet);
            Assert.Equal(2, (await store.LoadAsync(root)).Vehicles.Count);
        }
        finally { DeleteTempRoot(temp); }
    }
}
