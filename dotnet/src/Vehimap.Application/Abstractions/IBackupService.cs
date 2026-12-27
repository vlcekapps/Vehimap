// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Models;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Abstractions;

public interface IBackupService
{
    Task<BackupExportResult> ExportAsync(string backupPath, VehimapDataRoot dataRoot, VehimapDataSet dataSet, CancellationToken cancellationToken = default);
    Task<VehimapBackupBundle> ImportAsync(string backupPath, CancellationToken cancellationToken = default);
    Task<BackupRestoreResult> RestoreAsync(VehimapDataRoot dataRoot, VehimapBackupBundle backupBundle, CancellationToken cancellationToken = default);
}

// A desktop restore must still target the dataset that was shown at confirmation.
public interface ICheckedBackupRestore
{
    Task<BackupRestoreResult> RestoreIfUnchangedAsync(VehimapDataRoot root, VehimapBackupBundle backup,
        VehimapDataSet current, CancellationToken cancellationToken = default);
}

// Only an explicitly confirmed recovery may replace an unreadable live database.
public interface IDamagedDatabaseRecovery
{
    Task<DatabaseRecoveryTarget?> InspectAsync(VehimapDataRoot root, CancellationToken cancellationToken = default);
    Task<BackupRestoreResult> RecoverAsync(DatabaseRecoveryTarget target, VehimapBackupBundle backup,
        CancellationToken cancellationToken = default);
}

public sealed record DatabaseRecoveryTarget(VehimapDataRoot Root, string Fingerprint);

public sealed class MissingRecoveryAttachmentException() : IOException("Recovery requires all referenced managed attachments.");

public sealed class RestoreRollbackPendingException(Exception cause)
    : IOException("Restore rollback needs to complete before using the data folder.", cause);
