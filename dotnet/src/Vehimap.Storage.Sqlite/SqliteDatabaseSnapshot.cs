// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Data.Sqlite;
using Vehimap.Application.Abstractions;

namespace Vehimap.Storage.Sqlite;

internal static class SqliteDatabaseSnapshot
{
    public static void ConsolidateStagedDatabase(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=DELETE;";
        if (!string.Equals(command.ExecuteScalar() as string, "delete", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Staged database still requires a write-ahead log.");
    }

    public static void Replace(string sourcePath, string destinationPath)
    {
        // Restore through SQLite, not a file swap: live WAL connections must not
        // become paired with the journal of a different database.
        using var source = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = sourcePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath, Pooling = false
        }.ToString());
        source.Open();
        destination.Open();
        using var command = destination.CreateCommand();
        command.CommandText = "PRAGMA synchronous=FULL;";
        command.ExecuteNonQuery();
        Backup(source, destination);
    }

    internal static void Backup(SqliteConnection source, SqliteConnection destination)
    {
        try { source.BackupDatabase(destination); }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 13) // SQLITE_FULL
        {
            throw new DataStoreFullException(ex);
        }
    }

    public static void Copy(string sourcePath, string destinationPath)
    {
        var temporaryPath = destinationPath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            // SQLite's backup API includes committed WAL pages, unlike File.Copy(db).
            using (var source = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = sourcePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
            }.ToString()))
            using (var destination = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = temporaryPath, Pooling = false
            }.ToString()))
            {
                source.Open();
                destination.Open();
                Backup(source, destination);
                using var command = destination.CreateCommand();
                command.CommandText = "PRAGMA journal_mode=DELETE;";
                command.ExecuteNonQuery();
            }
            using (var stream = new FileStream(temporaryPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                stream.Flush(flushToDisk: true);
            File.Move(temporaryPath, destinationPath, overwrite: false);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
