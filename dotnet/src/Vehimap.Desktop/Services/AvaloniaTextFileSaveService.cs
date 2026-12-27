// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;

namespace Vehimap.Desktop.Services;

public sealed class AvaloniaTextFileSaveService : ITextFileSaveService
{
    private readonly IAppLocalizer _localizer;

    public AvaloniaTextFileSaveService(IAppLocalizer? localizer = null)
    {
        _localizer = localizer ?? new ResourceAppLocalizer();
    }

    public async Task<string?> SaveTextAsync(string title, string suggestedFileName, string content, CancellationToken cancellationToken = default)
    {
        return await SaveTextAsync(
                title,
                suggestedFileName,
                content,
                _localizer.GetString("AppShell.FileDialog.CalendarFileType"),
                "ics",
                ["*.ics"],
                cancellationToken)
            .ConfigureAwait(true);
    }

    public async Task<string?> SaveTextAsync(
        string title,
        string suggestedFileName,
        string content,
        string fileTypeName,
        string defaultExtension,
        IReadOnlyList<string> patterns,
        CancellationToken cancellationToken = default)
    {
        var path = await AvaloniaFileDialogService.PickDestinationAsync(
            title, suggestedFileName, fileTypeName, defaultExtension, patterns, cancellationToken).ConfigureAwait(true);
        if (path is null) return null;
        await WriteExportAsync(path, defaultExtension, content, cancellationToken).ConfigureAwait(false);
        return path;
    }

    internal static async Task WriteExportAsync(string path, string defaultExtension, string content, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ExportFilePolicy.CheckDestination(path, defaultExtension);
        using var output = new StagedExportFile(path);
        await using (var stream = output.Create(asynchronous: true))
        {
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false, true));
            await writer.WriteAsync(content.AsMemory(), cancellationToken).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        output.Commit(cancellationToken);
    }
}
