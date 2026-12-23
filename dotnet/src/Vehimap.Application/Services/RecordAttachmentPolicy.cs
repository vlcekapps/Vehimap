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
