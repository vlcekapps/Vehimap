// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Data.Sqlite;
using System.Text.Json;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;
using Vehimap.Domain.Enums;
using Vehimap.Domain.Models;

namespace Vehimap.Storage.Sqlite;

public sealed class SqliteVehimapDataStore : IVehimapDataStore, IExistingDataStore, ICheckedAttachmentCleanup
{
    private static readonly string[] ResetTableStatements =
    [
        "DELETE FROM settings;",
        "DELETE FROM vehicles;",
        "DELETE FROM vehicle_meta;",
        "DELETE FROM history_entries;",
        "DELETE FROM fuel_entries;",
        "DELETE FROM records;",
        "DELETE FROM reminders;",
        "DELETE FROM maintenance_plans;",
        "DELETE FROM vehicle_repairs;"
    ];

    public Task<VehimapDataSet> LoadAsync(VehimapDataRoot dataRoot, CancellationToken cancellationToken = default) =>
        LoadCoreAsync(dataRoot, allowCreate: true, cancellationToken);

    public Task<VehimapDataSet> LoadExistingAsync(VehimapDataRoot root, CancellationToken cancellationToken = default) =>
        LoadCoreAsync(root, allowCreate: false, cancellationToken);

    private static async Task<VehimapDataSet> LoadCoreAsync(VehimapDataRoot dataRoot, bool allowCreate, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var lease = SqliteStorageLease.Enter(dataRoot, createDirectory: allowCreate);
        await SqliteStorageLease.RecoverUnderLeaseAsync(dataRoot, cancellationToken).ConfigureAwait(false);
        if (!SqliteStoragePaths.HasDatabase(dataRoot))
        {
            if (!allowCreate) throw new ExistingDatabaseMissingException();
            await SaveUnderLeaseAsync(dataRoot, new VehimapDataSet(), cancellationToken).ConfigureAwait(false);
        }
        var data = await ReadUnderLeaseAsync(dataRoot, cancellationToken).ConfigureAwait(false);
        data.PersistedSnapshot = data.DetachedCopy();
        return data;
    }

    internal static async Task<VehimapDataSet> ReadUnderLeaseAsync(VehimapDataRoot dataRoot, CancellationToken cancellationToken)
    {
        var readConnection = new SqliteConnectionStringBuilder(BuildConnectionString(dataRoot)) { Mode = SqliteOpenMode.ReadOnly };
        await using var connection = new SqliteConnection(readConnection.ToString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var snapshot = connection.BeginTransaction(deferred: true);
        await ValidateSchemaAsync(connection, cancellationToken).ConfigureAwait(false);
        return await ReadRowsAsync(connection, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<VehimapDataSet> ReadRowsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var dataSet = new VehimapDataSet
        {
            Settings = await LoadSettingsAsync(connection, cancellationToken).ConfigureAwait(false),
            Vehicles = await LoadVehiclesAsync(connection, cancellationToken).ConfigureAwait(false),
            HistoryEntries = await LoadHistoryAsync(connection, cancellationToken).ConfigureAwait(false),
            FuelEntries = await LoadFuelAsync(connection, cancellationToken).ConfigureAwait(false),
            Records = await LoadRecordsAsync(connection, cancellationToken).ConfigureAwait(false),
            VehicleMetaEntries = await LoadVehicleMetaAsync(connection, cancellationToken).ConfigureAwait(false),
            Reminders = await LoadRemindersAsync(connection, cancellationToken).ConfigureAwait(false),
            MaintenancePlans = await LoadMaintenancePlansAsync(connection, cancellationToken).ConfigureAwait(false),
            Repairs = await LoadRepairsAsync(connection, cancellationToken).ConfigureAwait(false)
        };
        VehicleRepairService.ValidateReferences(dataSet);
        return dataSet;
    }

    public async Task SaveAsync(VehimapDataRoot dataRoot, VehimapDataSet dataSet, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var lease = SqliteStorageLease.Enter(dataRoot);
        if (PackageImportJournal.Exists(dataRoot))
            throw new IOException("Reload the dataset after an interrupted vehicle import before saving changes.");
        if (SqliteRestoreJournal.Exists(dataRoot))
        {
            SqliteRestoreJournal.RecoverUnderLease(dataRoot);
            throw new IOException("Backup recovery completed; reload the dataset before saving changes.");
        }
        await SaveUnderLeaseAsync(dataRoot, dataSet, cancellationToken).ConfigureAwait(false);
    }

    // The package importer has already acquired a stable lease and owns its pending journal.
    internal static async Task SaveUnderLeaseAsync(VehimapDataRoot dataRoot, VehimapDataSet dataSet,
        CancellationToken cancellationToken, Action<string>? checkpoint = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        VehicleRepairService.ValidateReferences(dataSet);
        Directory.CreateDirectory(dataRoot.DataPath);
        var isNewDatabase = !SqliteStoragePaths.HasDatabase(dataRoot, expectForSave: dataSet.PersistedSnapshot is not null);
        var writeConnection = new SqliteConnectionStringBuilder(BuildConnectionString(dataRoot))
        {
            Mode = isNewDatabase ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite
        };
        await using var connection = new SqliteConnection(writeConnection.ToString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        if (isNewDatabase)
        {
            await EnsureSchemaAsync(connection, cancellationToken).ConfigureAwait(false);
        }

        await ValidateSchemaAsync(connection, cancellationToken).ConfigureAwait(false);
        if (!isNewDatabase && !await HasRepairSchemaAsync(connection, cancellationToken).ConfigureAwait(false))
        {
            var directory = SqliteRestoreJournal.SafePath(dataRoot.DataPath, "schema-backups");
            Directory.CreateDirectory(directory);
            await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory, $"before-repairs-{Guid.NewGuid():N}.db"), Pooling = false
            }.ToString());
            await backup.OpenAsync(cancellationToken).ConfigureAwait(false);
            SqliteDatabaseSnapshot.Backup(connection, backup);
        }
        await WriteSnapshotAsync(connection, dataSet, cancellationToken, checkpoint).ConfigureAwait(false);
    }

    internal static async Task WriteSnapshotAsync(SqliteConnection connection, VehimapDataSet dataSet,
        CancellationToken cancellationToken, Action<string>? checkpoint = null)
    {
        var nextSnapshot = dataSet.DetachedCopy();
        // Take SQLite's writer lock before checking the rows. The file lease alone
        // cannot detect edits made between our last load and this transaction.
        try
        {
            // Dispose rolls back uncommitted changes. SQLITE_FULL can already
            // have rolled back the transaction when the failing statement returns.
            await using var transaction = connection.BeginTransaction(deferred: false);
            await ValidateSchemaAsync(connection, cancellationToken).ConfigureAwait(false);
            var current = await ReadRowsAsync(connection, cancellationToken).ConfigureAwait(false);
            if (!SqliteDataMigrationService.SameData(dataSet.PersistedSnapshot ?? new VehimapDataSet(), current))
                throw new DataStoreConflictException();
            await ExecuteAsync(connection, transaction, RepairSchema, cancellationToken).ConfigureAwait(false);
            foreach (var statement in ResetTableStatements)
            {
                await ExecuteAsync(connection, transaction, statement, cancellationToken).ConfigureAwait(false);
            }

            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            foreach (var (section, values) in nextSnapshot.Settings.Sections)
            {
                foreach (var (key, value) in values)
                {
                    await InsertAsync(
                            insert,
                            "INSERT INTO settings(section_name, setting_key, setting_value) VALUES ($section, $key, $value);",
                            cancellationToken,
                            ("$section", section),
                            ("$key", key),
                            ("$value", value))
                        .ConfigureAwait(false);
                }
            }

            foreach (var vehicle in nextSnapshot.Vehicles)
            {
                await InsertAsync(
                        insert,
                        """
                        INSERT INTO vehicles(id, name, category, vehicle_note, make_model, plate, year, power, last_tk, next_tk, green_card_from, green_card_to)
                        VALUES ($id, $name, $category, $vehicle_note, $make_model, $plate, $year, $power, $last_tk, $next_tk, $green_card_from, $green_card_to);
                        """,
                        cancellationToken,
                        ("$id", vehicle.Id),
                        ("$name", vehicle.Name),
                        ("$category", vehicle.Category),
                        ("$vehicle_note", vehicle.VehicleNote),
                        ("$make_model", vehicle.MakeModel),
                        ("$plate", vehicle.Plate),
                        ("$year", vehicle.Year),
                        ("$power", vehicle.Power),
                        ("$last_tk", vehicle.LastTk),
                        ("$next_tk", vehicle.NextTk),
                        ("$green_card_from", vehicle.GreenCardFrom),
                        ("$green_card_to", vehicle.GreenCardTo))
                    .ConfigureAwait(false);
            }

            foreach (var meta in nextSnapshot.VehicleMetaEntries)
            {
                await InsertAsync(
                        insert,
                        """
                        INSERT INTO vehicle_meta(vehicle_id, state, tags, powertrain, climate_profile, timing_drive, transmission)
                        VALUES ($vehicle_id, $state, $tags, $powertrain, $climate_profile, $timing_drive, $transmission);
                        """,
                        cancellationToken,
                        ("$vehicle_id", meta.VehicleId),
                        ("$state", meta.State),
                        ("$tags", meta.Tags),
                        ("$powertrain", meta.Powertrain),
                        ("$climate_profile", meta.ClimateProfile),
                        ("$timing_drive", meta.TimingDrive),
                        ("$transmission", meta.Transmission))
                    .ConfigureAwait(false);
            }

            foreach (var item in nextSnapshot.HistoryEntries)
            {
                await InsertAsync(
                        insert,
                        """
                        INSERT INTO history_entries(id, vehicle_id, event_date, event_type, odometer, cost, note)
                        VALUES ($id, $vehicle_id, $event_date, $event_type, $odometer, $cost, $note);
                        """,
                        cancellationToken,
                        ("$id", item.Id),
                        ("$vehicle_id", item.VehicleId),
                        ("$event_date", item.EventDate),
                        ("$event_type", item.EventType),
                        ("$odometer", item.Odometer),
                        ("$cost", item.Cost),
                        ("$note", item.Note))
                    .ConfigureAwait(false);
            }

            foreach (var item in nextSnapshot.FuelEntries)
            {
                await InsertAsync(
                        insert,
                        """
                        INSERT INTO fuel_entries(id, vehicle_id, entry_date, odometer, liters, total_cost, full_tank, fuel_type, fuel_detail, station, note)
                        VALUES ($id, $vehicle_id, $entry_date, $odometer, $liters, $total_cost, $full_tank, $fuel_type, $fuel_detail, $station, $note);
                        """,
                        cancellationToken,
                        ("$id", item.Id),
                        ("$vehicle_id", item.VehicleId),
                        ("$entry_date", item.EntryDate),
                        ("$odometer", item.Odometer),
                        ("$liters", item.Liters),
                        ("$total_cost", item.TotalCost),
                        ("$full_tank", item.FullTank ? 1 : 0),
                        ("$fuel_type", item.FuelType),
                        ("$fuel_detail", item.FuelDetail),
                        ("$station", item.Station),
                        ("$note", item.Note))
                    .ConfigureAwait(false);
            }

            foreach (var item in nextSnapshot.Records)
            {
                await InsertAsync(
                        insert,
                        """
                        INSERT INTO records(id, vehicle_id, record_type, title, provider, valid_from, valid_to, price, attachment_mode, file_path, note)
                        VALUES ($id, $vehicle_id, $record_type, $title, $provider, $valid_from, $valid_to, $price, $attachment_mode, $file_path, $note);
                        """,
                        cancellationToken,
                        ("$id", item.Id),
                        ("$vehicle_id", item.VehicleId),
                        ("$record_type", item.RecordType),
                        ("$title", item.Title),
                        ("$provider", item.Provider),
                        ("$valid_from", item.ValidFrom),
                        ("$valid_to", item.ValidTo),
                        ("$price", item.Price),
                        ("$attachment_mode", item.AttachmentMode == VehicleRecordAttachmentMode.Managed ? "managed" : "external"),
                        ("$file_path", item.FilePath),
                        ("$note", item.Note))
                    .ConfigureAwait(false);
            }

            foreach (var item in nextSnapshot.Reminders)
            {
                await InsertAsync(
                        insert,
                        """
                        INSERT INTO reminders(id, vehicle_id, title, due_date, reminder_days, repeat_mode, note)
                        VALUES ($id, $vehicle_id, $title, $due_date, $reminder_days, $repeat_mode, $note);
                        """,
                        cancellationToken,
                        ("$id", item.Id),
                        ("$vehicle_id", item.VehicleId),
                        ("$title", item.Title),
                        ("$due_date", item.DueDate),
                        ("$reminder_days", item.ReminderDays),
                        ("$repeat_mode", item.RepeatMode),
                        ("$note", item.Note))
                    .ConfigureAwait(false);
            }

            foreach (var item in nextSnapshot.MaintenancePlans)
            {
                await InsertAsync(
                        insert,
                        """
                        INSERT INTO maintenance_plans(id, vehicle_id, title, interval_km, interval_months, last_service_date, last_service_odometer, is_active, note)
                        VALUES ($id, $vehicle_id, $title, $interval_km, $interval_months, $last_service_date, $last_service_odometer, $is_active, $note);
                        """,
                        cancellationToken,
                        ("$id", item.Id),
                        ("$vehicle_id", item.VehicleId),
                        ("$title", item.Title),
                        ("$interval_km", item.IntervalKm),
                        ("$interval_months", item.IntervalMonths),
                        ("$last_service_date", item.LastServiceDate),
                        ("$last_service_odometer", item.LastServiceOdometer),
                        ("$is_active", item.IsActive ? 1 : 0),
                        ("$note", item.Note))
                    .ConfigureAwait(false);
            }

            foreach (var repair in nextSnapshot.Repairs)
            {
                await InsertAsync(insert, """
                    INSERT INTO vehicle_repairs(id, vehicle_id, title, description, reported_date, planned_date,
                        reminder_days, state, resolution, history_entry_id, schedule_changes)
                    VALUES ($id, $vehicle, $title, $description, $reported, $planned, $days, $state, $resolution, $history, $changes);
                    """, cancellationToken, ("$id", repair.Id), ("$vehicle", repair.VehicleId), ("$title", repair.Title),
                    ("$description", repair.Description), ("$reported", repair.ReportedDate), ("$planned", repair.PlannedDate),
                    ("$days", repair.ReminderDays), ("$state", repair.State), ("$resolution", repair.Resolution),
                    ("$history", repair.HistoryEntryId), ("$changes", JsonSerializer.Serialize(repair.ScheduleChanges))).ConfigureAwait(false);
            }
            checkpoint?.Invoke("transaction-open");
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            dataSet.PersistedSnapshot = nextSnapshot;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 13) // SQLITE_FULL
        {
            throw new DataStoreFullException(ex);
        }
    }

    public void RunAttachmentCleanup(VehimapDataRoot root, VehimapDataSet expected, Action cleanup)
    {
        var records = expected.PersistedSnapshot?.Records ?? throw new DataStoreConflictException();
        using var lease = SqliteStorageLease.EnterStable(root, createDirectory: false);
        var options = new SqliteConnectionStringBuilder(BuildConnectionString(root))
        {
            Mode = SqliteOpenMode.ReadWrite,
            DefaultTimeout = 1
        };
        using var connection = new SqliteConnection(options.ToString());
        connection.Open();
        // Reserve the writer slot through the last unlink, including when a
        // non-Vehimap SQLite client does not participate in our file lease.
        using var transaction = connection.BeginTransaction(deferred: false);
        if (!records.SequenceEqual(expected.Records)
            || !records.SequenceEqual(LoadRecordsAsync(connection, CancellationToken.None).GetAwaiter().GetResult()))
            throw new DataStoreConflictException();
        cleanup();
    }

    public static string GetDatabasePath(VehimapDataRoot dataRoot) =>
        SqliteStoragePaths.GetDatabasePath(dataRoot);

    private static string BuildConnectionString(VehimapDataRoot dataRoot)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = SqliteStoragePaths.GetDatabasePath(dataRoot),
            ForeignKeys = false,
            Pooling = false
        };

        return builder.ToString();
    }

    private static async Task ValidateSchemaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        string[] requiredTables = ["schema_migrations", "settings", "vehicles", "vehicle_meta", "history_entries", "fuel_entries", "records", "reminders", "maintenance_plans"];
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table';";
        var tables = new HashSet<string>(StringComparer.Ordinal);
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                tables.Add(reader.GetString(0));
        }
        if (!requiredTables.All(tables.Contains))
            throw new InvalidDataException("SQLite database is missing required tables; automatic repair is not supported.");

        command.CommandText = "SELECT id FROM schema_migrations;";
        var versions = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                versions.Add(reader.GetString(0));
        }
        if (!versions.Contains("2.0-initial") || versions.Any(v => v is not ("2.0-initial" or "2.0-repairs"))
            || versions.Count is < 1 or > 2 || versions.Contains("2.0-repairs") && !tables.Contains("vehicle_repairs")
            || !versions.Contains("2.0-repairs") && tables.Contains("vehicle_repairs"))
            throw new InvalidDataException("SQLite schema version is missing or unsupported by this application.");
    }

    private const string RepairSchema = """
        CREATE TABLE IF NOT EXISTS vehicle_repairs(
            id TEXT PRIMARY KEY, vehicle_id TEXT NOT NULL, title TEXT NOT NULL, description TEXT NOT NULL,
            reported_date TEXT NOT NULL, planned_date TEXT NOT NULL, reminder_days INTEGER NOT NULL,
            state TEXT NOT NULL, resolution TEXT NOT NULL, history_entry_id TEXT NOT NULL, schedule_changes TEXT NOT NULL
        );
        INSERT OR IGNORE INTO schema_migrations(id, applied_utc)
        VALUES ('2.0-repairs', strftime('%Y-%m-%dT%H:%M:%fZ', 'now'));
        """;

    private static async Task<bool> HasRepairSchemaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM schema_migrations WHERE id = '2.0-repairs';";
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) == 1;
    }

    private static async Task<List<VehicleRepair>> LoadRepairsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        if (!await HasRepairSchemaAsync(connection, cancellationToken).ConfigureAwait(false)) return [];
        var repairs = new List<VehicleRepair>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vehicle_id, title, description, reported_date, planned_date, reminder_days, state, resolution, history_entry_id, schedule_changes FROM vehicle_repairs ORDER BY rowid;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            repairs.Add(new VehicleRepair(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), reader.GetString(5), reader.GetInt32(6), reader.GetString(7), reader.GetString(8), reader.GetString(9),
                JsonSerializer.Deserialize<RepairScheduleChange[]>(reader.GetString(10)) ?? throw new InvalidDataException("Missing repair schedule history.")));
        return repairs;
    }

    private static async Task EnsureSchemaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var schema = """
        PRAGMA journal_mode=WAL;

        CREATE TABLE IF NOT EXISTS schema_migrations(
            id TEXT PRIMARY KEY,
            applied_utc TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS settings(
            section_name TEXT NOT NULL,
            setting_key TEXT NOT NULL,
            setting_value TEXT NOT NULL,
            PRIMARY KEY(section_name, setting_key)
        );

        CREATE TABLE IF NOT EXISTS vehicles(
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            category TEXT NOT NULL,
            vehicle_note TEXT NOT NULL,
            make_model TEXT NOT NULL,
            plate TEXT NOT NULL,
            year TEXT NOT NULL,
            power TEXT NOT NULL,
            last_tk TEXT NOT NULL,
            next_tk TEXT NOT NULL,
            green_card_from TEXT NOT NULL,
            green_card_to TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS vehicle_meta(
            vehicle_id TEXT PRIMARY KEY,
            state TEXT NOT NULL,
            tags TEXT NOT NULL,
            powertrain TEXT NOT NULL,
            climate_profile TEXT NOT NULL,
            timing_drive TEXT NOT NULL,
            transmission TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS history_entries(
            id TEXT PRIMARY KEY,
            vehicle_id TEXT NOT NULL,
            event_date TEXT NOT NULL,
            event_type TEXT NOT NULL,
            odometer TEXT NOT NULL,
            cost TEXT NOT NULL,
            note TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS fuel_entries(
            id TEXT PRIMARY KEY,
            vehicle_id TEXT NOT NULL,
            entry_date TEXT NOT NULL,
            odometer TEXT NOT NULL,
            liters TEXT NOT NULL,
            total_cost TEXT NOT NULL,
            full_tank INTEGER NOT NULL,
            fuel_type TEXT NOT NULL,
            fuel_detail TEXT NOT NULL,
            station TEXT NOT NULL,
            note TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS records(
            id TEXT PRIMARY KEY,
            vehicle_id TEXT NOT NULL,
            record_type TEXT NOT NULL,
            title TEXT NOT NULL,
            provider TEXT NOT NULL,
            valid_from TEXT NOT NULL,
            valid_to TEXT NOT NULL,
            price TEXT NOT NULL,
            attachment_mode TEXT NOT NULL,
            file_path TEXT NOT NULL,
            note TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS reminders(
            id TEXT PRIMARY KEY,
            vehicle_id TEXT NOT NULL,
            title TEXT NOT NULL,
            due_date TEXT NOT NULL,
            reminder_days TEXT NOT NULL,
            repeat_mode TEXT NOT NULL,
            note TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS maintenance_plans(
            id TEXT PRIMARY KEY,
            vehicle_id TEXT NOT NULL,
            title TEXT NOT NULL,
            interval_km TEXT NOT NULL,
            interval_months TEXT NOT NULL,
            last_service_date TEXT NOT NULL,
            last_service_odometer TEXT NOT NULL,
            is_active INTEGER NOT NULL,
            note TEXT NOT NULL
        );

        INSERT OR IGNORE INTO schema_migrations(id, applied_utc)
        VALUES ('2.0-initial', strftime('%Y-%m-%dT%H:%M:%fZ', 'now'));
        """;

        await ExecuteAsync(connection, null, schema, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<VehimapSettings> LoadSettingsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var settings = new VehimapSettings();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT section_name, setting_key, setting_value FROM settings ORDER BY section_name, setting_key;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            settings.SetValue(reader.GetString(0), reader.GetString(1), reader.GetString(2));
        }

        return settings;
    }

    private static async Task<List<Vehicle>> LoadVehiclesAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var items = new List<Vehicle>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, category, vehicle_note, make_model, plate, year, power, last_tk, next_tk, green_card_from, green_card_to FROM vehicles ORDER BY rowid;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(new Vehicle(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetString(7),
                reader.GetString(8),
                reader.GetString(9),
                reader.GetString(10),
                reader.GetString(11)));
        }

        return items;
    }

    private static async Task<List<VehicleMeta>> LoadVehicleMetaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var items = new List<VehicleMeta>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT vehicle_id, state, tags, powertrain, climate_profile, timing_drive, transmission FROM vehicle_meta ORDER BY rowid;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(new VehicleMeta(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6)));
        }

        return items;
    }

    private static async Task<List<VehicleHistoryEntry>> LoadHistoryAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var items = new List<VehicleHistoryEntry>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vehicle_id, event_date, event_type, odometer, cost, note FROM history_entries ORDER BY rowid;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(new VehicleHistoryEntry(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6)));
        }

        return items;
    }

    private static async Task<List<FuelEntry>> LoadFuelAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var items = new List<FuelEntry>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vehicle_id, entry_date, odometer, liters, total_cost, full_tank, fuel_type, note, fuel_detail, station FROM fuel_entries ORDER BY rowid;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(new FuelEntry(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetInt32(6) != 0,
                reader.GetString(7),
                reader.GetString(8),
                reader.GetString(9),
                reader.GetString(10)));
        }

        return items;
    }

    private static async Task<List<VehicleRecord>> LoadRecordsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var items = new List<VehicleRecord>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vehicle_id, record_type, title, provider, valid_from, valid_to, price, attachment_mode, file_path, note FROM records ORDER BY rowid;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(new VehicleRecord(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetString(7),
                string.Equals(reader.GetString(8), "managed", StringComparison.OrdinalIgnoreCase)
                    ? VehicleRecordAttachmentMode.Managed
                    : VehicleRecordAttachmentMode.External,
                reader.GetString(9),
                reader.GetString(10)));
        }

        return items;
    }

    private static async Task<List<VehicleReminder>> LoadRemindersAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var items = new List<VehicleReminder>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vehicle_id, title, due_date, reminder_days, repeat_mode, note FROM reminders ORDER BY rowid;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(new VehicleReminder(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6)));
        }

        return items;
    }

    private static async Task<List<MaintenancePlan>> LoadMaintenancePlansAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var items = new List<MaintenancePlan>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vehicle_id, title, interval_km, interval_months, last_service_date, last_service_odometer, is_active, note FROM maintenance_plans ORDER BY rowid;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(new MaintenancePlan(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetInt32(7) != 0,
                reader.GetString(8)));
        }

        return items;
    }

    private static async Task ExecuteAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string commandText,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = commandText;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task<int> InsertAsync(SqliteCommand command, string sql, CancellationToken cancellationToken,
        params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Rows are written table by table, so only one prepared statement is needed per transaction.
        if (command.CommandText != sql)
        {
            command.CommandText = sql;
            command.Parameters.Clear();
            foreach (var (name, value) in parameters)
                command.Parameters.AddWithValue(name, value);
            command.Prepare();
        }
        else
        {
            if (command.Parameters.Count != parameters.Length)
                throw new InvalidOperationException("Inconsistent SQLite insert parameters.");
            for (var i = 0; i < parameters.Length; i++)
            {
                var parameter = command.Parameters[i];
                if (parameter.ParameterName != parameters[i].Name)
                    throw new InvalidOperationException("Inconsistent SQLite insert parameter order.");
                parameter.Value = parameters[i].Value;
            }
        }
        return command.ExecuteNonQueryAsync(cancellationToken);
    }
}
