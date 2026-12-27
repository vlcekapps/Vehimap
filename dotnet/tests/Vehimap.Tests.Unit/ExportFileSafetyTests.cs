// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using System.Text;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Desktop.Services;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed class ExportFileSafetyTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("vehimap-export-");

    [Theory]
    [InlineData("html", "report.html.cmd")]
    [InlineData("html", "report.htm ")]
    [InlineData("html", "report:other.html")]
    [InlineData("html", "NUL.html")]
    [InlineData("tsv", "report.html")]
    [InlineData("ics", "calendar.tsv")]
    public async Task Invalid_destinations_are_rejected_before_writing(string extension, string name)
    {
        var target = Path.Combine(_folder.FullName, name);
        var error = await Assert.ThrowsAsync<ExportDestinationException>(() =>
            AvaloniaTextFileSaveService.WriteExportAsync(target, extension, "test", default));
        foreach (var culture in new[] { "cs-CZ", "en-US" })
        {
            var message = UserFacingExceptionMessageService.Describe(error,
                new ResourceAppLocalizer(CultureInfo.GetCultureInfo(culture)));
            Assert.Contains("." + extension, message);
            Assert.Contains(culture == "cs-CZ" ? "příponou" : "extensions", message);
            Assert.DoesNotContain(_folder.FullName, message);
        }
        Assert.Empty(_folder.GetFileSystemInfos());
    }

    [Theory]
    [InlineData("html", "report.HTM")]
    [InlineData("html", "report.html")]
    [InlineData("tsv", "data.tsv")]
    [InlineData("ics", "calendar.ics")]
    public async Task Replacing_text_is_all_or_nothing_including_encoder_failure(string extension, string name)
    {
        var target = Path.Combine(_folder.FullName, name);
        const string previous = "A much longer private report that must not leave a tail.";
        await File.WriteAllTextAsync(target, previous);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AvaloniaTextFileSaveService.WriteExportAsync(target, extension, "cancel", new CancellationToken(true)));
        Assert.Equal(previous, await File.ReadAllTextAsync(target));
        await Assert.ThrowsAsync<EncoderFallbackException>(() =>
            AvaloniaTextFileSaveService.WriteExportAsync(target, extension, new string('x', 8192) + "\ud800", default));
        Assert.Equal(previous, await File.ReadAllTextAsync(target));
        Assert.Single(_folder.GetFileSystemInfos());
        await AvaloniaTextFileSaveService.WriteExportAsync(target, extension, "Přehled", default);
        Assert.Equal(Encoding.UTF8.GetBytes("Přehled"), await File.ReadAllBytesAsync(target));
        Assert.Single(_folder.GetFileSystemInfos());
    }

    [Fact]
    public async Task Read_only_destination_is_preserved()
    {
        var target = Path.Combine(_folder.FullName, "original.html");
        await File.WriteAllTextAsync(target, "previous report");
        var attributes = File.GetAttributes(target);
        File.SetAttributes(target, attributes | FileAttributes.ReadOnly);
        try
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                AvaloniaTextFileSaveService.WriteExportAsync(target, "html", "replacement", default));
            Assert.Equal("previous report", await File.ReadAllTextAsync(target));
            Assert.Single(_folder.GetFileSystemInfos());
        }
        finally
        {
            File.SetAttributes(target, attributes);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Destination_created_or_changed_during_preparation_wins(bool existed)
    {
        var target = Path.Combine(_folder.FullName, "copy.vehimapbak");
        if (existed) File.WriteAllText(target, "old");
        var source = _folder.CreateSubdirectory("payload");
        File.WriteAllText(Path.Combine(source.FullName, "manifest.json"), "{}");
        using (var output = new StagedExportFile(target))
        {
            File.WriteAllText(target, "other export");
            var error = Assert.Throws<ExportConflictException>(() =>
                AtomicArchiveWriter.CreateFromDirectory(source.FullName, output, default));
            Assert.Contains("different name", UserFacingExceptionMessageService.Describe(error,
                new ResourceAppLocalizer(CultureInfo.GetCultureInfo("en-US"))));
        }
        Assert.Equal("other export", File.ReadAllText(target));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task Archive_export_must_not_replace_the_live_database()
    {
        var root = new VehimapDataRoot(_folder.FullName, _folder.FullName, true);
        var data = new VehimapDataSet { Vehicles = [new Vehicle("v", "test", "", "", "", "", "", "", "", "", "", "")] };
        var store = new SqliteVehimapDataStore();
        await store.SaveAsync(root, data);
        var database = Path.Combine(root.DataPath, "vehimap.db");
        var before = await File.ReadAllBytesAsync(database);
        await Assert.ThrowsAsync<ExportDestinationException>(() => new SqliteBackupService().ExportAsync(database, root, data));
        await Assert.ThrowsAsync<ExportDestinationException>(() => new VehiclePackageService().ExportVehicleAsync(database, root, data, "v"));
        Assert.Equal(before, await File.ReadAllBytesAsync(database));
        Assert.Equal("v", Assert.Single((await store.LoadAsync(root)).Vehicles).Id);
    }

    public void Dispose() => _folder.Delete(true);
}
