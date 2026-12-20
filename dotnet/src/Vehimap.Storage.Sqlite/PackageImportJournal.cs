// SPDX-License-Identifier: GPL-3.0-or-later
using System.Security.Cryptography;
using System.Text.Json;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Domain.Enums;

namespace Vehimap.Storage.Sqlite;

// Each import owns one fresh directory, never the vehicle's whole attachment tree.
internal sealed record PackageImportJournal(Guid Operation, string VehicleId, bool HadDatabase)
{
    internal const string FileName = ".package-import.json";
    private const int MaxBytes = 16 * 1024;
    private sealed record Envelope(int Version, PackageImportJournal Journal, string Sha256);

    internal string RelativeDirectory => $"attachments/{VehicleId}/import-{Operation:N}";

    internal static bool Exists(VehimapDataRoot root) =>
        Path.Exists(Path.Combine(root.DataPath, FileName));

    private string ResolveDirectory(VehimapDataRoot root)
    {
        if (Operation == Guid.Empty || string.IsNullOrWhiteSpace(VehicleId) || VehicleId.Contains('/')
            || VehicleId.Contains('\\') || VehicleId != VehicleId.Trim())
            throw new InvalidDataException("Invalid package import identity.");
        return SqliteStoragePaths.ResolveManagedAttachmentPath(root, RelativeDirectory);
    }

    internal void Prepare(VehimapDataRoot root)
    {
        if (Path.Exists(ResolveDirectory(root)))
            throw new IOException("Package import directory already exists.");
        var path = ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(root.DataPath, FileName);
        var temp = ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(root.DataPath, $"{FileName}.{Operation:N}.tmp");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Envelope(1, this, Checksum()));
        if (bytes.Length > MaxBytes)
            throw new InvalidDataException("Package import identity is too long.");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: false);
        }
        finally { File.Delete(temp); }
    }

    private string Checksum() => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(this)));

    internal static void Finish(VehimapDataRoot root) =>
        File.Delete(ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(root.DataPath, FileName));

    internal static async Task RecoverUnderLeaseAsync(
        VehimapDataRoot root, CancellationToken cancellationToken, Action<string>? checkpoint = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(root.DataPath, FileName);
        if (new FileInfo(path).Length > MaxBytes)
            throw new InvalidDataException("Package import journal is too large.");
        Envelope? envelope;
        try { envelope = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(path)); }
        catch (JsonException ex) { throw new InvalidDataException("Invalid package import journal.", ex); }
        if (envelope is not { Version: 1, Journal: { } journal } || envelope.Sha256 != journal.Checksum())
            throw new InvalidDataException("Unsupported or damaged package import journal.");

        var directory = journal.ResolveDirectory(root);
        var committed = await journal.IsCommittedAsync(root, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (committed && !Directory.Exists(directory))
            throw new InvalidDataException("Committed package attachment directory is missing.");
        if (!committed && Path.Exists(directory))
        {
            // Quarantine rather than delete. A crash after the move only leaves the journal to clear.
            var quarantine = ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(root.DataPath,
                $"{SqliteStoragePaths.ImportBackupsDirectoryName}/interrupted-package-{journal.Operation:N}");
            Directory.CreateDirectory(Path.GetDirectoryName(quarantine)!);
            Directory.Move(directory, quarantine);
            checkpoint?.Invoke("quarantined");
        }
        Finish(root);
    }

    internal async Task<bool> IsCommittedAsync(VehimapDataRoot root, CancellationToken cancellationToken)
    {
        var database = ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(root.DataPath, SqliteStoragePaths.DatabaseFileName);
        if (!File.Exists(database))
        {
            if (!HadDatabase && !Path.Exists(database)) return false;
            throw new InvalidDataException("Package recovery requires the original database.");
        }

        // SQLite, not a second file flag, settles a crash immediately after COMMIT.
        var data = await SqliteVehimapDataStore.ReadUnderLeaseAsync(root, cancellationToken).ConfigureAwait(false);
        var prefix = RelativeDirectory + "/";
        var references = data.Records.Where(record => record.AttachmentMode == VehicleRecordAttachmentMode.Managed
            && SqliteStoragePaths.NormalizeAttachmentRelativePath(record.FilePath)
                .StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        var committed = references.Count != 0;
        if (references.Any(record => record.VehicleId != VehicleId)
            || committed != data.Vehicles.Any(vehicle => vehicle.Id == VehicleId))
            throw new InvalidDataException("Package references disagree with the database; preserve the data folder.");
        return committed;
    }
}
