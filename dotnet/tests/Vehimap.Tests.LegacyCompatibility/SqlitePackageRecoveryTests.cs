// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Models;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.LegacyCompatibility;

public sealed partial class SqliteStorageCompatibilityTests
{
    [Theory]
    [InlineData("prepared", true)]
    [InlineData("file-created", true)]
    [InlineData("before-commit", true)]
    [InlineData("transaction-open", true)]
    [InlineData("committed", true)]
    [InlineData("before-commit", false)]
    [InlineData("transaction-open", false)]
    [InlineData("committed", false)]
    public async Task Killed_package_import_recovers_by_committed_reference_on_restart(string phase, bool existing)
    {
        var directory = await PrepareProcessFixture(existing);
        var root = CreateDataRoot(directory);
        try
        {
            var package = await CreateIncomingPackage(directory);
            await KillAtCheckpoint(directory, "package", phase);
            Assert.True(PackageImportJournal.Exists(root));
            Assert.Equal(DataStoreHealthStatus.Error, (await new SqliteDataStoreHealthService().CheckAsync(root)).Status);
            var store = new SqliteVehimapDataStore();
            await Assert.ThrowsAsync<IOException>(() => store.SaveAsync(root, new VehimapDataSet()));
            await Assert.ThrowsAsync<IOException>(() => new VehiclePackageService().ImportVehicleAsync(package, root, new()));
            await Assert.ThrowsAsync<IOException>(() => new SqliteBackupService().ExportAsync(Path.Combine(directory, "out.vehimapbak"), root, new()));
            Assert.True(PackageImportJournal.Exists(root));

            var migration = new SqliteDataMigrationService(new LegacyVehimapDataStore(), store);
            Assert.False((await migration.MigrateIfNeededAsync(root)).Migrated);
            Assert.False(PackageImportJournal.Exists(root));
            var loaded = await store.LoadAsync(root);
            var committed = phase == "committed";
            Assert.Equal((existing ? 1 : 0) + (committed ? 1 : 0), loaded.Vehicles.Count);
            if (existing)
            {
                Assert.Contains(loaded.Vehicles, v => v.Id == "v1" && v.Name == "Original");
                Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, "attachments", "record.txt")));
            }
            if (!committed)
            {
                var active = Path.Combine(root.DataPath, "attachments");
                Assert.Equal(existing ? 1 : 0, Directory.Exists(active) ? Directory.GetFiles(active, "*", SearchOption.AllDirectories).Length : 0);
                if (phase != "prepared")
                {
                    var quarantined = Assert.Single(Directory.GetFiles(Path.Combine(root.DataPath, "import-backups"), "record.txt", SearchOption.AllDirectories));
                    Assert.Equal(phase == "file-created" ? Array.Empty<byte>() : new byte[] { 2, 3, 4 }, await File.ReadAllBytesAsync(quarantined));
                }
                loaded = (await new VehiclePackageService().ImportVehicleAsync(package, root, loaded)).DataSet;
            }
            else
            {
                Assert.False(Directory.Exists(Path.Combine(root.DataPath, "import-backups")));
            }
            var incoming = Assert.Single(loaded.Vehicles, v => v.Name == "Incoming");
            var record = Assert.Single(loaded.Records, r => r.VehicleId == incoming.Id);
            Assert.Equal(new byte[] { 2, 3, 4 }, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, record.FilePath)));
            SqliteDataMigrationService.VerifyRoundTrip(loaded, await store.LoadAsync(root));
            if (committed)
            {
                var backup = new SqliteBackupService();
                var archive = Path.Combine(directory, "recovered.vehimapbak");
                var restored = CreateDataRoot(Path.Combine(directory, "restored"));
                await backup.ExportAsync(archive, root, loaded);
                await backup.RestoreAsync(restored, await backup.ImportAsync(archive));
                SqliteDataMigrationService.VerifyRoundTrip(loaded, await store.LoadAsync(restored));
                Assert.Equal(new byte[] { 2, 3, 4 }, await File.ReadAllBytesAsync(Path.Combine(restored.DataPath, record.FilePath)));
            }
            AssertLiveLegacyFilesAbsent(root);
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Package_cleanup_failure_after_commit_keeps_the_vehicle_and_requires_reload()
    {
        var directory = await PrepareProcessFixture(true);
        var root = CreateDataRoot(directory);
        try
        {
            var package = await CreateIncomingPackage(directory);
            var service = new VehiclePackageService(null, phase =>
            {
                if (phase == "committed") throw new IOException("Injected journal cleanup failure");
            });
            var store = new SqliteVehimapDataStore();
            var current = await store.LoadAsync(root);
            var result = await service.ImportVehicleAsync(package, root, current);
            Assert.True(result.RecoveryPending);
            Assert.Equal(2, result.DataSet.Vehicles.Count);
            await Assert.ThrowsAsync<IOException>(() => store.SaveAsync(root, current));
            Assert.True(PackageImportJournal.Exists(root));
            SqliteDataMigrationService.VerifyRoundTrip(result.DataSet, await store.LoadAsync(root));
            Assert.False(PackageImportJournal.Exists(root));
            var record = Assert.Single(result.DataSet.Records, r => r.VehicleId == result.ImportedVehicleId);
            Assert.Equal(new byte[] { 2, 3, 4 }, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, record.FilePath)));
        }
        finally { DeleteTempRoot(directory); }
    }

    [Fact]
    public async Task Killed_package_recovery_after_quarantine_is_repeatable()
    {
        var directory = await PrepareProcessFixture(true);
        var root = CreateDataRoot(directory);
        try
        {
            await CreateIncomingPackage(directory);
            await KillAtCheckpoint(directory, "package", "before-commit");
            await KillAtCheckpoint(directory, "package-recover", "quarantined");
            Assert.True(PackageImportJournal.Exists(root));
            var loaded = await new SqliteVehimapDataStore().LoadAsync(root);
            Assert.False(PackageImportJournal.Exists(root));
            SqliteDataMigrationService.VerifyRoundTrip(RestoreProcessWorker.Data("Original"), loaded);
            var quarantine = Assert.Single(Directory.GetDirectories(Path.Combine(root.DataPath, "import-backups")));
            Assert.Equal(new byte[] { 2, 3, 4 }, await File.ReadAllBytesAsync(Path.Combine(quarantine, "record.txt")));
        }
        finally { DeleteTempRoot(directory); }
    }

    [Theory]
    [InlineData("journal")]
    [InlineData("database")]
    [InlineData("link")]
    public async Task Package_recovery_preserves_files_when_evidence_is_unsafe(string damage)
    {
        var directory = await PrepareProcessFixture(true);
        var root = CreateDataRoot(directory);
        string? link = null;
        try
        {
            await CreateIncomingPackage(directory);
            await KillAtCheckpoint(directory, "package", "before-commit");
            var original = Path.Combine(root.DataPath, "attachments", "record.txt");
            var folder = Assert.Single(Directory.GetDirectories(Path.Combine(root.DataPath, "attachments"), "import-*", SearchOption.AllDirectories));
            if (damage == "journal")
            {
                var path = Path.Combine(root.DataPath, PackageImportJournal.FileName);
                var text = await File.ReadAllTextAsync(path);
                await File.WriteAllTextAsync(path, text.Replace("\"HadDatabase\":true", "\"HadDatabase\":false"));
            }
            else if (damage == "database")
            {
                File.Move(SqliteVehimapDataStore.GetDatabasePath(root), Path.Combine(directory, "preserved.db"));
            }
            else
            {
                var outside = Path.Combine(directory, "outside");
                Directory.Move(folder, outside);
                Directory.CreateSymbolicLink(folder, outside);
                link = folder;
            }

            await Assert.ThrowsAsync<InvalidDataException>(() => new SqliteVehimapDataStore().LoadAsync(root));
            Assert.True(PackageImportJournal.Exists(root));
            Assert.Equal(damage != "database", File.Exists(SqliteVehimapDataStore.GetDatabasePath(root)));
            Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(original));
            Assert.Equal(new byte[] { 2, 3, 4 }, await File.ReadAllBytesAsync(Path.Combine(folder, "record.txt")));
        }
        finally
        {
            if (link is not null) Directory.Delete(link);
            DeleteTempRoot(directory);
        }
    }

    private static async Task<string> CreateIncomingPackage(string directory)
    {
        var source = CreateDataRoot(Path.Combine(directory, "source"));
        Directory.CreateDirectory(Path.Combine(source.DataPath, "attachments"));
        await File.WriteAllBytesAsync(Path.Combine(source.DataPath, "attachments", "record.txt"), [2, 3, 4]);
        var package = Path.Combine(directory, "incoming.vehimapvehicle");
        await new VehiclePackageService().ExportVehicleAsync(package, source, RestoreProcessWorker.Data("Incoming"), "v1");
        return package;
    }
}
