// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Vehimap.Application.Services;

namespace Vehimap.Desktop.Services;

public sealed class AvaloniaFileDialogService : IFileDialogService
{
    internal static Window? ActiveOwner =>
        Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows.FirstOrDefault(window => window.IsActive) ?? desktop.MainWindow
            : null;

    public async Task<string?> PickOpenFileAsync(string title, string fileTypeName, string defaultExtension, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ActiveOwner is not { } owner) return null;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(fileTypeName)
                {
                    Patterns = [$"*.{defaultExtension.TrimStart('.')}"]
                }
            ]
        }).ConfigureAwait(true);

        if (files.Count == 0) return null;
        using var file = files[0];
        cancellationToken.ThrowIfCancellationRequested();
        return file.TryGetLocalPath() ?? throw new NotSupportedException("A local file is required.");
    }

    public Task<string?> PickSaveFileAsync(string title, string suggestedFileName, string fileTypeName, string defaultExtension, CancellationToken cancellationToken = default) =>
        PickDestinationAsync(title, suggestedFileName, fileTypeName, defaultExtension, [$"*.{defaultExtension.TrimStart('.')}"], cancellationToken);

    internal static async Task<string?> PickDestinationAsync(string title, string suggestedFileName,
        string fileTypeName, string defaultExtension, IReadOnlyList<string> patterns, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ActiveOwner is not { } owner) return null;
        using var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedFileName,
            ShowOverwritePrompt = true,
            DefaultExtension = defaultExtension.TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType(fileTypeName) { Patterns = patterns.ToArray() }]
        }).ConfigureAwait(true);

        if (file is null) return null;
        cancellationToken.ThrowIfCancellationRequested();
        var path = file.TryGetLocalPath() ?? throw new NotSupportedException("A local file is required.");
        ExportFilePolicy.CheckDestination(path, defaultExtension);
        return path;
    }
}
