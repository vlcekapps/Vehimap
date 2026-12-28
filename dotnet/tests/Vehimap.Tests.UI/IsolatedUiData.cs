// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Domain.Models;
using Vehimap.Storage.Sqlite;
using Xunit;

namespace Vehimap.Tests.UI;

internal static class IsolatedUiData
{
    private static readonly string[] LegacyFileNames =
    [
        "vehicles.tsv",
        "history.tsv",
        "fuel.tsv",
        "records.tsv",
        "vehicle_meta.tsv",
        "reminders.tsv",
        "maintenance.tsv",
        "settings.ini"
    ];

    internal static void AssertSqliteRuntimeDataOnly(string dataPath)
    {
        Assert.True(File.Exists(Path.Combine(dataPath, "vehimap.db")));
        foreach (var fileName in LegacyFileNames)
        {
            Assert.False(File.Exists(Path.Combine(dataPath, fileName)));
        }
    }

    internal static VehimapDataSet ReadPersistedData(DesktopAppiumTestSession session)
    {
        Assert.NotNull(session.TemporaryDataPath);
        var dataPath = session.TemporaryDataPath!;
        AssertSqliteRuntimeDataOnly(dataPath);
        var root = new VehimapDataRoot(Path.GetDirectoryName(dataPath)!, dataPath, true);
        return new SqliteVehimapDataStore().LoadAsync(root).GetAwaiter().GetResult();
    }
}
