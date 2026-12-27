// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.LegacyCompatibility;

// Only the opt-in workflow can run this probe. Never take a path or a fill size from test data.
internal static class RestoreCapacityProbe
{
    private const int MiB = 1024 * 1024;
    private const int ImageLimit = 128 * MiB;

    internal static async Task<int> RunAsync(string path, string token)
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true"
            || Environment.GetEnvironmentVariable("VEHIMAP_RUNNER_ENVIRONMENT") != "github-hosted"
            || !Guid.TryParseExact(token, "N", out _) || !Path.IsPathFullyQualified(path)
            || path.Length != 3 || !string.Equals(path, Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase))
            return 3;

        var drive = new DriveInfo(path);
        if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS"
            || drive.TotalSize is < 100 * MiB or > ImageLimit
            || drive.VolumeLabel != "VM-" + token[..16]
            || !File.Exists(Path.Combine(path, token + ".fixture")))
            return 3;

        foreach (var phase in new[] { "staging", "safety", "replacement", "rollback", "rollback-copy" })
        {
            await RunCaseAsync(drive, phase);
            Console.WriteLine($"PASS {phase}: constrained space, original database and attachment verified, retry succeeded.");
        }
        foreach (var phase in new[] { "attachment", "database", "rollback" })
        {
            await RunEmergencyCaseAsync(drive, phase);
            Console.WriteLine($"PASS emergency-{phase}: capacity error, damaged database, sidecars and attachment verified, retry succeeded.");
        }
        return 0;
    }

    private static async Task RunEmergencyCaseAsync(DriveInfo drive, string phase)
    {
        var directory = Path.Combine(drive.Name, Guid.NewGuid().ToString("N"));
        var root = new VehimapDataRoot(directory, Path.Combine(directory, "data"), true);
        var store = new SqliteVehimapDataStore();
        const string relativeFile = "attachments/record.txt";
        Directory.CreateDirectory(Path.Combine(root.DataPath, "attachments"));
        var originals = new Dictionary<string, byte[]>
        {
            ["vehimap.db"] = "damaged database"u8.ToArray(),
            ["vehimap.db-wal"] = [1, 2],
            ["vehimap.db-shm"] = [3, 4],
            ["vehimap.db-journal"] = [5, 6],
            [relativeFile] = [7, 8]
        };
        foreach (var (name, bytes) in originals)
            await File.WriteAllBytesAsync(Path.Combine(root.DataPath, name), bytes);

        var incoming = RestoreProcessWorker.Data("Incoming");
        if (phase == "database") incoming.Settings.SetValue("test", "large", new string('x', 6 * MiB));
        byte[] replacement = phase == "attachment" ? new byte[4 * MiB] : [2, 3, 4];
        var bundle = new VehimapBackupBundle(incoming, [new(relativeFile, replacement)]);
        var filler = Path.Combine(directory, "pressure.bin");
        var lateWrite = Path.Combine(directory, "late-write.bin");
        var lastPhase = "before-staging-complete";
        var service = new SqliteBackupService(store, new LegacyBackupService(), checkpoint =>
        {
            lastPhase = checkpoint;
            if (phase != "rollback" || checkpoint != "recovery-database-installed") return;
            LimitFreeSpace(drive, filler);
            // Force a real failed allocation before commit. A tiny NTFS journal may be resident.
            File.WriteAllBytes(lateWrite, new byte[4 * MiB]);
            Assert.Fail("Unexpectedly wrote the entire late allocation.");
        });
        var target = Assert.IsType<DatabaseRecoveryTarget>(await service.InspectAsync(root));
        if (phase != "rollback") LimitFreeSpace(drive, filler);
        var error = await Record.ExceptionAsync(() => service.RecoverAsync(target, bundle));
        AssertCapacityError(error);
        Assert.Equal(phase == "rollback" ? "recovery-database-installed" : "before-staging-complete", lastPhase);
        Assert.False(SqliteRestoreJournal.Exists(root));
        Assert.Empty(Directory.GetDirectories(root.DataPath, ".restore-*"));
        Assert.Equal(target, await service.InspectAsync(root));
        foreach (var (name, bytes) in originals)
            Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, name)));

        File.Delete(filler);
        File.Delete(lateWrite);
        var result = await new SqliteBackupService().RecoverAsync(target, bundle);
        foreach (var (name, bytes) in originals)
            Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(result.PreRestoreBackupPath!, name)));
        SqliteDataMigrationService.VerifyRoundTrip(incoming, await store.LoadAsync(root));
        Assert.True(replacement.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(root.DataPath, relativeFile))));
        Assert.False(SqliteRestoreJournal.Exists(root));
    }

    private static async Task RunCaseAsync(DriveInfo drive, string phase)
    {
        var directory = Path.Combine(drive.Name, Guid.NewGuid().ToString("N"));
        var root = new VehimapDataRoot(directory, Path.Combine(directory, "data"), true);
        var store = new SqliteVehimapDataStore();
        var original = RestoreProcessWorker.Data("Original");
        await store.SaveAsync(root, original);
        var liveFile = Path.Combine(root.DataPath, "attachments", "record.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(liveFile)!);
        var originalBytes = new byte[4 * MiB];
        Random.Shared.NextBytes(originalBytes);
        await File.WriteAllBytesAsync(liveFile, originalBytes);
        var incoming = RestoreProcessWorker.Data("Incoming");
        if (phase == "replacement") incoming.Settings.SetValue("test", "large", new string('x', 6 * MiB));
        byte[] replacement = phase == "staging" ? new byte[4 * MiB] : [2, 3, 4];
        var bundle = new VehimapBackupBundle(incoming, [new("attachments/record.txt", replacement)]);
        var filler = Path.Combine(directory, "pressure.bin");
        var lastPhase = "before-restore";
        using var cancel = new CancellationTokenSource();
        var service = new SqliteBackupService(store, new LegacyBackupService(), checkpoint =>
        {
            lastPhase = checkpoint;
            if (phase == "replacement" && checkpoint == "attachments-installed")
                LimitFreeSpace(drive, filler);
            if (phase is "rollback" or "rollback-copy" && checkpoint == "database-installed")
            {
                if (phase == "rollback-copy")
                {
                    // This test must exercise the copy fallback, not the rename fast path.
                    var backup = Assert.Single(Directory.GetDirectories(Path.Combine(root.DataPath, "import-backups")));
                    var moved = Path.Combine(backup, SqliteRestoreJournal.ReplacedAttachments);
                    Directory.Move(moved, Path.Combine(backup, "unavailable-original"));
                }
                LimitFreeSpace(drive, filler);
                cancel.Cancel(); // Trigger rollback, not a synthetic disk-full exception.
            }
        });

        if (phase is "staging" or "safety") LimitFreeSpace(drive, filler);
        var failure = await Record.ExceptionAsync(() => service.RestoreAsync(root, bundle, cancel.Token));
        if (phase == "rollback")
            Assert.IsAssignableFrom<OperationCanceledException>(failure);
        else if (phase == "rollback-copy")
            AssertCapacityError(Assert.IsType<RestoreRollbackPendingException>(failure).InnerException);
        else
            AssertCapacityError(failure);
        Assert.Equal(phase switch
        {
            "replacement" => "attachments-installed",
            "rollback" or "rollback-copy" => "database-installed",
            _ => "before-restore"
        }, lastPhase);
        var backupRoot = Path.Combine(root.DataPath, "import-backups");
        Assert.Equal(phase != "staging", Directory.Exists(backupRoot));
        if (phase is "staging" or "safety")
        {
            Assert.False(SqliteRestoreJournal.Exists(root));
            Assert.Empty(Directory.GetDirectories(root.DataPath, ".restore-*"));
            if (phase == "safety") Assert.Empty(Directory.GetDirectories(backupRoot));
        }
        else if (phase == "rollback-copy")
        {
            var backup = Assert.Single(Directory.GetDirectories(backupRoot));
            Assert.True(SqliteRestoreJournal.Exists(root));
            var journal = await File.ReadAllBytesAsync(Path.Combine(root.DataPath, SqliteRestoreJournal.FileName));
            for (var attempt = 0; attempt < 2; attempt++)
            {
                AssertCapacityError(await Record.ExceptionAsync(() => store.LoadAsync(root)));
                Assert.Empty(Directory.GetDirectories(backup, "recovery-*"));
                Assert.Equal(journal, await File.ReadAllBytesAsync(Path.Combine(root.DataPath, SqliteRestoreJournal.FileName)));
                Assert.True(originalBytes.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(backup, "attachments", "record.txt"))));
            }
        }
        else
        {
            // The original 4 MiB directory fits by rename even with only 2 MiB free.
            Assert.False(SqliteRestoreJournal.Exists(root));
            var backup = Assert.Single(Directory.GetDirectories(backupRoot));
            Assert.False(Directory.Exists(Path.Combine(backup, SqliteRestoreJournal.ReplacedAttachments)));
            Assert.True(originalBytes.AsSpan().SequenceEqual(File.ReadAllBytes(liveFile)));
            Assert.True(originalBytes.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(backup, "attachments", "record.txt"))));
        }

        File.Delete(filler);
        SqliteDataMigrationService.VerifyRoundTrip(original, await store.LoadAsync(root));
        Assert.False(SqliteRestoreJournal.Exists(root));
        Assert.True(originalBytes.AsSpan().SequenceEqual(File.ReadAllBytes(liveFile)));
        await new SqliteBackupService().RestoreAsync(root, bundle);
        SqliteDataMigrationService.VerifyRoundTrip(incoming, await store.LoadAsync(root));
        Assert.True(replacement.AsSpan().SequenceEqual(File.ReadAllBytes(liveFile)));
        Assert.False(SqliteRestoreJournal.Exists(root));
    }

    private static void LimitFreeSpace(DriveInfo drive, string path)
    {
        var length = drive.AvailableFreeSpace - 2 * MiB;
        Assert.InRange(length, MiB, ImageLimit);
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.SetLength(length);
            stream.Flush(flushToDisk: true);
        }
        Assert.InRange(drive.AvailableFreeSpace, MiB, 3 * MiB);
    }

    private static void AssertCapacityError(Exception? error)
    {
        Assert.NotNull(error);
        Assert.True(error is DataStoreFullException or IOException { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) },
            error.ToString());
        foreach (var culture in new[] { "cs-CZ", "en-US" })
        {
            var localizer = new ResourceAppLocalizer(CultureInfo.GetCultureInfo(culture));
            Assert.Equal(localizer.GetString("Error.Detail.DiskFull"), UserFacingExceptionMessageService.Describe(error, localizer));
        }
    }
}

public sealed partial class SqliteStorageCompatibilityTests
{
    [Fact]
    public async Task Not_a_disposable_volume_is_rejected_before_the_capacity_probe_can_write()
    {
        var token = Guid.NewGuid().ToString("N");
        Assert.Equal(3, await RestoreCapacityProbe.RunAsync(Path.GetTempPath(), token));
        Assert.Equal(3, await RestoreCapacityProbe.RunAsync(Path.GetPathRoot(AppContext.BaseDirectory)!, "not-a-token"));
        if (OperatingSystem.IsWindows())
            Assert.Equal(3, await RestoreCapacityProbe.RunAsync(Path.GetPathRoot(Environment.SystemDirectory)!, token));
    }
}
