// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Vehimap.Desktop.Services;

public sealed class AvaloniaFilePickerService : IFilePickerService
{
    public async Task<string?> PickFileAsync(string title, CancellationToken cancellationToken = default)
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } mainWindow } desktop)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var owner = desktop.Windows.FirstOrDefault(window => window.IsActive) ?? mainWindow;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        }).ConfigureAwait(true);

        if (files.Count == 0) return null;
        using var file = files[0];
        cancellationToken.ThrowIfCancellationRequested();
        return file.TryGetLocalPath() ?? throw new NotSupportedException("A local attachment is required.");
    }
}
