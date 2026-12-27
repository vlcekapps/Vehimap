// SPDX-License-Identifier: GPL-3.0-or-later
using System.IO.Compression;

namespace Vehimap.Application.Services;

public static class AtomicArchiveWriter
{
    public static void CreateFromDirectory(string sourceDirectory, string archivePath, CancellationToken cancellationToken = default)
    {
        using var output = new StagedExportFile(archivePath);
        CreateFromDirectory(sourceDirectory, output, cancellationToken);
    }

    public static void CreateFromDirectory(string sourceDirectory, StagedExportFile output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(output.TemporaryPath)!);
        using (var stream = output.Create())
        {
            ZipFile.CreateFromDirectory(sourceDirectory, stream, CompressionLevel.Optimal, includeBaseDirectory: false);
        }
        SafeDataArchive.Validate(output.TemporaryPath, cancellationToken);
        output.Commit(cancellationToken);
    }
}
