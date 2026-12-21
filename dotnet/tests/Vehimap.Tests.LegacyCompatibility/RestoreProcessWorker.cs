// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Domain.Models;
using Vehimap.Storage.Legacy;
using Vehimap.Storage.Sqlite;

namespace Vehimap.Tests.LegacyCompatibility;

internal static class RestoreProcessWorker
{
    public static async Task<int> Main(string[] args)
    {
        // This executable is only a fault-injection fixture, never shipped with Vehimap.
        if (args is ["capacity-probe", var drive, var token])
            return await RestoreCapacityProbe.RunAsync(drive, token);

        if (args.Length != 3 || args[0] is not ("restore" or "recover" or "package" or "package-recover" or "replace-damaged")) return 2;
        var rootPath = Path.GetFullPath(args[1]);
        if (!rootPath.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(rootPath, "restore-process-fixture"))) return 3;
        var root = new VehimapDataRoot(rootPath, Path.Combine(rootPath, "data"), true);
        void Checkpoint(string phase)
        {
            if (phase != args[2]) return;
            Console.WriteLine($"checkpoint:{phase}");
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        }
        if (args[0] == "package")
        {
            var data = File.Exists(SqliteVehimapDataStore.GetDatabasePath(root))
                ? await new SqliteVehimapDataStore().LoadAsync(root)
                : new VehimapDataSet();
            await new VehiclePackageService(null, Checkpoint)
                .ImportVehicleAsync(Path.Combine(rootPath, "incoming.vehimapvehicle"), root, data);
        }
        else if (args[0] == "package-recover")
        {
            using var lease = SqliteStorageLease.Enter(root);
            await PackageImportJournal.RecoverUnderLeaseAsync(root, CancellationToken.None, Checkpoint);
        }
        else if (args[0] == "replace-damaged")
        {
            var service = new SqliteBackupService(new SqliteVehimapDataStore(), new LegacyBackupService(), Checkpoint);
            var target = await service.InspectAsync(root) ?? throw new InvalidOperationException("Expected a damaged database.");
            await service.RecoverAsync(target, new VehimapBackupBundle(Data("Incoming"), [new("attachments/record.txt", [2, 3, 4])]));
        }
        else if (args[0] == "restore")
        {
            await new SqliteBackupService(new SqliteVehimapDataStore(), new LegacyBackupService(), Checkpoint)
                .RestoreAsync(root, new VehimapBackupBundle(Data("Incoming"), [new("attachments/record.txt", [2, 3, 4])]));
        }
        else
        {
            using var lease = SqliteStorageLease.Enter(root);
            SqliteRestoreJournal.RecoverUnderLease(root, Checkpoint);
        }
        return 0;
    }

    internal static VehimapDataSet Data(string name) => new()
    {
        Vehicles = [new("v1", name, "Osobní vozidla", "", "Test", "", "", "", "", "", "", "")],
        Records = [new("r1", "v1", "Doklad", "Original user title", "", "", "", "",
            Vehimap.Domain.Enums.VehicleRecordAttachmentMode.Managed, "attachments/record.txt", "")]
    };
}
