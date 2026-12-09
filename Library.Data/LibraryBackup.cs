using Microsoft.Data.Sqlite;
using UniversityLibrary.Core;

namespace UniversityLibrary.Data;

public static class LibraryBackup
{
    // Restore only application data into the installed schema, in foreign-key order.
    private static readonly (string Table, string Columns)[] Tables =
    [
        ("members", "id,name,email,phone"),
        ("items", "id,type,title,creator,available,title_item_id,condition"),
        ("loans", "id,member_id,item_id,start,due,returned,renewals,last_reminder"),
        ("reservations", "id,member_id,title_id,requested,pickup_id,deadline"),
        ("policy", "id,loan_days,pickup_days,max_active_loans"),
        ("reservation_activity", "id,reservation_id,day,action,member,title,barcode,deadline")
    ];

    // Open a short-lived connection so neither a backup file nor an attached database stays pooled.
    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = path, Mode = mode, Pooling = false, ForeignKeys = true, DefaultTimeout = 5
        }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA trusted_schema=OFF";
        command.ExecuteNonQuery();
        return db;
    }

    // Use SQLite's online backup API to include committed changes even when another client is open.
    public static void Create(string livePath, string destination) => FileOperation(() =>
    {
        var target = SeparatePath(livePath, destination);
        if (File.Exists(target)) throw new LibraryException("Choose a new backup filename.");
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var source = Open(livePath, SqliteOpenMode.ReadOnly))
            using (var backup = Open(temporary, SqliteOpenMode.ReadWriteCreate))
            {
                source.BackupDatabase(backup);
                using var tx = backup.BeginTransaction(deferred: true);
                Validate(backup, tx, "main");
                tx.Commit();
            }
            File.Move(temporary, target);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    });

    // Validate and copy the same read-only snapshot. Other clients see either the old data or
    // the fully restored data; any validation, lock, or insert failure rolls back all changes.
    public static void Restore(string livePath, string sourcePath) => FileOperation(() =>
    {
        var source = SeparatePath(livePath, sourcePath);
        if (!File.Exists(source)) throw new LibraryException("Backup file not found.");
        using var live = Open(livePath, SqliteOpenMode.ReadWrite);
        using var command = live.CreateCommand();
        // SQLite manages the temporary attached file and removes it when this connection closes.
        // Copy through a read-only source handle so validation and restore see identical bytes.
        command.CommandText = "ATTACH DATABASE '' AS saved";
        command.ExecuteNonQuery();
        using (var snapshot = Open(source, SqliteOpenMode.ReadOnly))
            snapshot.BackupDatabase(live, "saved", "main");
        using var tx = live.BeginTransaction();
        command.Transaction = tx;
        var version = Validate(live, tx, "saved");
        var tables = ForVersion(version).ToArray();
        foreach (var (table, _) in tables.Reverse())
        {
            command.CommandText = $"DELETE FROM main.{table}";
            command.ExecuteNonQuery();
        }
        foreach (var (table, columns) in tables)
        {
            command.CommandText = $"INSERT INTO main.{table}({columns}) SELECT {columns} FROM saved.{table} ORDER BY id";
            command.ExecuteNonQuery();
        }
        Validate(live, tx, "main");
        var session = new Session(live, tx);
        session.Read();
        session.ReadActivity();
        tx.Commit();
    });

    // Version-three backups predate conditions and policy. Restored copies receive the Good default;
    // the destination keeps its policy because those backups contain no saved settings.
    private static IEnumerable<(string Table,string Columns)> ForVersion(long version) =>
        version >= 6 ? Tables : version >= 4 ? Tables.Select(t =>
            (t.Table, t.Table == "policy" ? "id,loan_days,pickup_days" : t.Columns)) : Tables.Where(t => t.Table != "policy").Select(t =>
            (t.Table, t.Table == "items" ? "id,type,title,creator,available,title_item_id" : t.Columns));

    // Reject unrelated or damaged files and inconsistent availability before committing a restore.
    private static long Validate(SqliteConnection db, SqliteTransaction tx, string schema)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"PRAGMA {schema}.user_version";
        long version = (long)cmd.ExecuteScalar()!;
        if (version != 6 && !(version is 3 or 4 or 5 && schema == "saved")) throw new LibraryException("Select a backup created by this library version.");
        cmd.CommandText = $"PRAGMA {schema}.integrity_check";
        if (!Equals(cmd.ExecuteScalar(), "ok")) throw new LibraryException("Backup failed SQLite integrity validation.");
        cmd.CommandText = $"PRAGMA {schema}.foreign_key_check";
        if (cmd.ExecuteScalar() != null) throw new LibraryException("Backup contains broken record relationships.");
        foreach (var (table, columns) in ForVersion(version))
        {
            cmd.CommandText = $"SELECT type FROM pragma_table_list WHERE schema='{schema}' AND name='{table}'";
            if (!Equals(cmd.ExecuteScalar(), "table")) throw new LibraryException($"Missing library table: {table}.");
            cmd.CommandText = $"SELECT {columns} FROM {schema}.{table} LIMIT 0";
            using var reader = cmd.ExecuteReader();
        }
        if (version >= 4)
        {
            cmd.CommandText = $"SELECT count(*) FROM {schema}.policy WHERE id=1 AND loan_days BETWEEN 1 AND 36500 AND pickup_days BETWEEN 1 AND 365";
            if (version >= 6) cmd.CommandText += " AND max_active_loans BETWEEN 1 AND 2147483647";
            if ((long)cmd.ExecuteScalar()! != 1) throw new LibraryException("Backup has no valid lending policy.");
        }
        var ineligible = version >= 4 ? "OR i.condition!='Good'" : "";
        cmd.CommandText = $"""
            SELECT EXISTS(SELECT 1 FROM {schema}.items i WHERE available !=
                (NOT EXISTS(SELECT 1 FROM {schema}.loans l WHERE l.item_id=i.id AND returned IS NULL)))
            OR ({version} < 6 AND EXISTS(SELECT 1 FROM {schema}.loans WHERE returned IS NULL GROUP BY member_id HAVING count(*)>3))
            OR EXISTS(SELECT 1 FROM {schema}.reservations r JOIN {schema}.items i ON i.id=r.pickup_id
                WHERE i.available=0 {ineligible} OR coalesce(i.title_item_id,i.id) != r.title_id)
            """;
        if ((long)cmd.ExecuteScalar()! != 0) throw new LibraryException("Backup contains inconsistent loans or pickups.");
        return version;
    }

    // A backup needs its own path; reserve database filenames for snapshots and exclude sidecar names.
    private static string SeparatePath(string live, string file)
    {
        var path = Path.GetFullPath(file);
        if (path.Equals(Path.GetFullPath(live), StringComparison.OrdinalIgnoreCase) ||
            !(path.EndsWith(".db", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase)))
            throw new LibraryException("Choose a separate .db or .sqlite backup file.");
        return path;
    }

    // Surface file, validation and SQLite errors through the same UI error handling as circulation.
    private static void FileOperation(Action operation)
    {
        try { operation(); }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or
            ArgumentException or FormatException or InvalidCastException or KeyNotFoundException or OverflowException)
        { throw new LibraryException($"Database operation failed: {ex.Message}"); }
    }
}
