// SPDX-License-Identifier: GPL-3.0-or-later
using System.Security;
using System.Text.Json;
using Vehimap.Application.Abstractions;

namespace Vehimap.Application.Services;

public static class UserFacingExceptionMessageService
{
    public static bool IsStorageFull(Exception exception) =>
        exception is DataStoreFullException || exception.GetBaseException() is IOException io
        && (io.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027)
            || (!OperatingSystem.IsWindows() && io.HResult == 28));

    public static string Describe(Exception exception, IAppLocalizer? localizer = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var resolvedLocalizer = localizer ?? new ResourceAppLocalizer();
        if (IsStorageFull(exception)) return resolvedLocalizer.GetString("Error.Detail.DiskFull");
        var effectiveException = exception.GetBaseException();
        var resourceKey = effectiveException switch
        {
            DataArchiveLimitException => "Error.Detail.ArchiveLimitExceeded",
            MissingRecoveryAttachmentException => "Recovery.MissingAttachment",
            DataStoreConflictException => "Error.Detail.DataStoreConflict",
            UnauthorizedAccessException or SecurityException => "Error.Detail.AccessDenied",
            FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException => "Error.Detail.FileOrFolderUnavailable",
            HttpRequestException => "Error.Detail.NetworkFailed",
            InvalidDataException or FormatException or JsonException => "Error.Detail.InvalidData",
            IOException => "Error.Detail.FileOperationFailed",
            InvalidOperationException or NotSupportedException => "Error.Detail.OperationFailed",
            _ => "Error.Detail.Unexpected"
        };

        return resolvedLocalizer.GetString(resourceKey);
    }
}
