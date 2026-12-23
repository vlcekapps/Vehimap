// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;

namespace Vehimap.Application.Services;

public static class BackupPathPolicy
{
    private const string AutomaticName = "'Vehimap_auto_'yyyy-MM-dd_HH-mm-ss";
    private const string Extension = "'.vehimapbak'";
    private static readonly string[] AutomaticFormats = [AutomaticName + Extension, AutomaticName + ".fffffff" + Extension];

    public static bool IsAutomaticFile(string name, out DateTime timestamp) =>
        DateTime.TryParseExact(name, AutomaticFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp);

    public static string AutomaticDirectory(string dataPath) =>
        ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(dataPath, "auto-backups");

    public static string NewAutomaticFile(string dataPath, DateTime now)
    {
        var directory = AutomaticDirectory(dataPath);
        var path = Path.Combine(directory, now.ToString(AutomaticFormats[1], CultureInfo.InvariantCulture));
        while (Path.Exists(path))
        {
            now = now.AddTicks(1);
            path = Path.Combine(directory, now.ToString(AutomaticFormats[1], CultureInfo.InvariantCulture));
        }
        return path;
    }

    public static string? LocalMigrationFolder(string dataPath, string? stored) =>
        LocalChild(dataPath, "migration-backups", stored);

    public static string? LocalAutomaticFile(string dataPath, string? stored) =>
        LocalChild(dataPath, "auto-backups", stored);

    // A restored setting is metadata, not permission to probe the source machine.
    private static string? LocalChild(string dataPath, string directory, string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored) || string.IsNullOrWhiteSpace(dataPath)) return null;
        try
        {
            var name = Path.GetFileName(stored);
            if (string.IsNullOrEmpty(name) || name is "." or "..") return null;
            var expected = Path.Combine(Path.GetFullPath(dataPath), directory, name);
            if (!string.Equals(stored, expected, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                return null;

            return ManagedAttachmentPathGuard.ResolveRelativePathInsideRoot(dataPath, $"{directory}/{name}");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
