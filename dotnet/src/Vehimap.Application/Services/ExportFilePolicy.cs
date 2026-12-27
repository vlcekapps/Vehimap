// SPDX-License-Identifier: GPL-3.0-or-later
namespace Vehimap.Application.Services;

public sealed class ExportDestinationException(string extensions) : IOException("Invalid export destination.")
{
    public string Extensions { get; } = extensions;
}

public static class ExportFilePolicy
{
    // A native picker's type filter is a suggestion, not a restriction on the typed name.
    public static void CheckDestination(string path, string defaultExtension)
    {
        string[] allowed = defaultExtension.TrimStart('.').ToLowerInvariant() switch
        {
            "html" => [".html", ".htm"],
            "ics" => [".ics"],
            "tsv" => [".tsv"],
            "vehimapbak" => [".vehimapbak"],
            "vehimapvehicle" => [".vehimapvehicle"],
            _ => throw new ArgumentOutOfRangeException(nameof(defaultExtension))
        };
        var fileName = FileNameOnly(path);
        if (ManagedAttachmentPathGuard.IsInvalidSegment(fileName)
            || !allowed.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(fileName)))
        {
            throw new ExportDestinationException(string.Join(", ", allowed));
        }
    }

    // An imported record can have been written on a different operating system.
    public static string FileNameOnly(string? path) =>
        Path.GetFileName((path ?? string.Empty).Replace('\\', '/'));
}
