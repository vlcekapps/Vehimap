// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;

namespace Vehimap.Storage.Sqlite;

internal static class ArchiveAttachments
{
    internal static async Task<(int IncludedCount, int MissingCount)> CopyAsync(
        VehimapDataRoot source, IEnumerable<VehicleRecord> records, string archiveRoot, CancellationToken token)
    {
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        int included = 0, missing = 0;
        foreach (var record in records)
        {
            token.ThrowIfCancellationRequested();
            if (record.AttachmentMode != VehicleRecordAttachmentMode.Managed) continue;
            var relative = SqliteStoragePaths.NormalizeAttachmentRelativePath(record.FilePath);
            if (relative.Length == 0 || !seen.Add(relative)) continue;

            var sourcePath = SqliteStoragePaths.ResolveManagedAttachmentPath(source, relative);
            if (!File.Exists(sourcePath))
            {
                missing++;
                continue;
            }

            // Resolve from the archive root, not from attachments/: a vehicle directory
            // named "data" is not the optional legacy prefix of a managed path.
            var target = ManagedAttachmentPathGuard.ResolveManagedAttachmentPath(archiveRoot, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input = File.OpenRead(sourcePath);
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
            await input.CopyToAsync(output, token).ConfigureAwait(false);
            included++;
        }
        return (included, missing);
    }
}
