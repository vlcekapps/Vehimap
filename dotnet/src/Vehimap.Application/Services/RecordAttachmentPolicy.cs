// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;

namespace Vehimap.Application.Services;

public static class RecordAttachmentPolicy
{
    // Attachments can come from someone else's vehicle package. Storing a file
    // must not imply permission to start arbitrary programs via the OS shell.
    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".txt", ".rtf", ".csv", ".docx", ".xlsx", ".odt", ".ods",
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".avif"
    };

    public static bool CanOpenDocument(string path) => DocumentExtensions.Contains(Path.GetExtension(path));

    // Managed copies travel with the vehicle. Do not copy entire data sets
    // (including automatic snapshots and SQLite journals) into a single record.
    public static bool IsVehimapDataFile(string path)
    {
        var name = Path.GetFileName(path);
        return name.Equals("vehimap.db", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("vehimap.db-", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".vehimapbak", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".vehimapvehicle", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsInManagedDirectory(VehimapDataRoot root, string resolvedPath)
    {
        var directory = ResolveFileTarget(Path.GetFullPath(Path.Combine(root.DataPath, ManagedAttachmentPathGuard.AttachmentsDirectoryName)));
        if (directory.Length == 0) return true;
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return resolvedPath.Equals(directory, comparison)
            || resolvedPath.StartsWith(directory + Path.DirectorySeparatorChar, comparison);
    }

    // Windows paths are already checked for reparse points by ResolveExternal.
    // On Unix a parent directory can be a link too (e.g. /tmp on macOS).
    // Resolve only during attachment edits/cleanup, not on every list refresh.
    public static string ResolveFileTarget(string fullPath)
    {
        if (fullPath.Length == 0 || OperatingSystem.IsWindows()) return fullPath;
        try
        {
            var remaining = 32;
            return ResolveSegments(fullPath, Path.GetPathRoot(fullPath)!, ref remaining);
        }
        catch (Exception ex) when (IsPathError(ex))
        {
            return string.Empty;
        }

        static string ResolveSegments(string path, string current, ref int remaining)
        {
            if (Path.IsPathRooted(path)) current = Path.GetPathRoot(path)!;
            foreach (var segment in path.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                var next = Path.GetFullPath(segment, current);
                if (new FileInfo(next).LinkTarget is not { } target)
                    current = next;
                else
                {
                    if (--remaining < 0) throw new IOException("Too many symbolic links.");
                    current = ResolveSegments(target, current, ref remaining);
                }
            }
            return current;
        }
    }

    // Only the read side tolerates malformed links. Imports and writes still
    // go through the strict managed path guard and must fail on an invalid path.
    public static string ResolveForDisplay(
        VehimapDataRoot? root, VehicleRecord record, Func<string, string> resolveManaged)
    {
        if (root is null || string.IsNullOrWhiteSpace(record.FilePath))
            return string.Empty;
        if (record.AttachmentMode == VehicleRecordAttachmentMode.External)
            return ResolveExternal(root, record.FilePath);

        try
        {
            return resolveManaged(record.FilePath);
        }
        catch (Exception ex) when (IsPathError(ex))
        {
            return string.Empty;
        }
    }

    public static string ResolveExternal(VehimapDataRoot? root, string? input)
    {
        if (root is null || string.IsNullOrWhiteSpace(input) || input.Any(char.IsControl))
            return string.Empty;

        var path = input.Trim();
        // Reject network, device, URI, alternate-stream and drive-relative
        // paths before the first filesystem probe, including during startup.
        if (path.Replace('\\', '/').StartsWith("//", StringComparison.Ordinal)
            || (Path.IsPathRooted(path) && !Path.IsPathFullyQualified(path))
            || path.AsSpan(OperatingSystem.IsWindows() && Path.IsPathFullyQualified(path) ? 2 : 0).Contains(':'))
            return string.Empty;

        try
        {
            var fullPath = Path.GetFullPath(path, root.AppBasePath);
            if (OperatingSystem.IsWindows())
            {
                if (fullPath.StartsWith(@"\\", StringComparison.Ordinal)
                    || new DriveInfo(fullPath).DriveType == DriveType.Network)
                    return string.Empty;

                // Check ancestors first so a local junction cannot forward a
                // subsequent existence check to a remote destination.
                var current = Path.GetPathRoot(fullPath)!;
                foreach (var segment in fullPath[current.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (ManagedAttachmentPathGuard.IsInvalidSegment(segment))
                        return string.Empty;
                    current = Path.Combine(current, segment);
                    try
                    {
                        if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                            return string.Empty;
                    }
                    catch (FileNotFoundException) { break; }
                    catch (DirectoryNotFoundException) { break; }
                }
            }

            return fullPath;
        }
        catch (Exception ex) when (IsPathError(ex))
        {
            return string.Empty;
        }
    }

    private static bool IsPathError(Exception ex) =>
        ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
