// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;

namespace Vehimap.Storage.Sqlite;

internal static class SqliteStorageLease
{
    // Keep the file after closing: deleting a lock file can create two independent
    // locks on Unix. All Vehimap SQLite readers/writers cooperate with this lease.
    public static FileStream Enter(VehimapDataRoot root, bool createDirectory = true)
    {
        if (createDirectory) Directory.CreateDirectory(root.DataPath);
        else if (!Directory.Exists(root.DataPath)) throw new ExistingDatabaseMissingException();
        var path = ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(root.DataPath, ".storage.lock");
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public static FileStream EnterStable(VehimapDataRoot root, bool createDirectory = true)
    {
        var lease = Enter(root, createDirectory);
        try
        {
            if (SqliteRestoreJournal.Exists(root) || PackageImportJournal.Exists(root))
                throw new IOException("Storage recovery is pending; reload the dataset before importing or exporting attachments.");
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public static async Task RecoverUnderLeaseAsync(VehimapDataRoot root, CancellationToken cancellationToken)
    {
        if (PackageImportJournal.Exists(root))
        {
            if (SqliteRestoreJournal.Exists(root))
                throw new InvalidDataException("Conflicting recovery journals; preserve the data folder for recovery.");
            await PackageImportJournal.RecoverUnderLeaseAsync(root, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            SqliteRestoreJournal.RecoverUnderLease(root);
        }
    }
}
