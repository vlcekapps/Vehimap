// SPDX-License-Identifier: GPL-3.0-or-later
namespace Vehimap.Application.Services;

public sealed class ExportConflictException() : IOException("Export destination changed.");

// Capture the destination before preparing a potentially large archive. Never truncate the
// previous export while the replacement is still being written or validated.
public sealed class StagedExportFile : IDisposable
{
    private readonly string _target;
    private readonly (long Size, DateTime Written)? _original;
    private bool _ownsFile;

    public StagedExportFile(string path)
    {
        _target = Path.GetFullPath(path);
        _original = InspectTarget();
        TemporaryPath = Path.Combine(Path.GetDirectoryName(_target)!, $".vehimap-export-{Guid.NewGuid():N}.tmp");
    }

    internal string TemporaryPath { get; }

    public FileStream Create(bool asynchronous = false)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = asynchronous ? FileOptions.Asynchronous : FileOptions.None
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        var stream = new FileStream(TemporaryPath, options);
        _ownsFile = true;
        return stream;
    }

    public void Commit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_ownsFile) throw new InvalidOperationException();
        if (InspectTarget() != _original) throw new ExportConflictException();
        File.Move(TemporaryPath, _target, overwrite: _original.HasValue);
        _ownsFile = false;
    }

    private (long, DateTime)? InspectTarget()
    {
        var file = new FileInfo(_target);
        if (!file.Exists) return null;
        if ((file.Attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
            throw new UnauthorizedAccessException();
        return (file.Length, file.LastWriteTimeUtc);
    }

    public void Dispose()
    {
        if (_ownsFile) File.Delete(TemporaryPath);
        _ownsFile = false;
    }
}
