using Microsoft.Data.Sqlite;
using UniversityLibrary.Core;

namespace UniversityLibrary.Data;

// Storage has a single responsibility: persist and reconstruct the domain graph atomically.
public sealed class SqliteLibraryStore : ILibraryStore
{
    private readonly string connectionString;
    // Prepare the database directory, connection settings, tables, and indexes on first use.
    public SqliteLibraryStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        connectionString = new SqliteConnectionStringBuilder {
            DataSource = path, ForeignKeys = true, DefaultTimeout = 5
        }.ToString();
        // The foreign keys tie each checkout to existing records. The partial unique
        // index covers only open loans, allowing repeated loans of the same item over
        // time while preventing two outstanding loans for one copy.
        Run(false, session => session.Execute("""
            CREATE TABLE IF NOT EXISTS members (
                id INTEGER PRIMARY KEY, name TEXT NOT NULL, email TEXT NOT NULL, phone TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS items (
                id INTEGER PRIMARY KEY, type TEXT NOT NULL CHECK(type IN ('Book','Journal')),
                title TEXT NOT NULL, creator TEXT NOT NULL, available INTEGER NOT NULL CHECK(available IN (0,1)));
            CREATE TABLE IF NOT EXISTS loans (
                id INTEGER PRIMARY KEY, member_id INTEGER NOT NULL REFERENCES members(id),
                item_id INTEGER NOT NULL REFERENCES items(id), start TEXT NOT NULL, due TEXT NOT NULL CHECK(due >= start),
                returned TEXT CHECK(returned IS NULL OR returned >= start));
            CREATE UNIQUE INDEX IF NOT EXISTS active_item ON loans(item_id) WHERE returned IS NULL;
            CREATE INDEX IF NOT EXISTS member_loans ON loans(member_id);
            CREATE INDEX IF NOT EXISTS active_member_loans ON loans(member_id) WHERE returned IS NULL;
            """));
        Run(false, session => session.UpgradeSchema());
    }

    // Each client reads the policy saved by the most recent staff update.
    public LendingPolicy? ReadPolicy() => Run(true, tx => tx.ReadPolicy());

    // Use a read transaction so all three tables reflect the same point in time.
    public LibraryView Read(DateOnly? today = null) => ReadCurrent(today, tx => tx.Read());

    // Aggregate public-facing counts and fetch just the deadline rows visible this week.
    public DashboardSummary ReadDashboard(DateOnly today) => ReadCurrent(today, tx => tx.ReadDashboard(today));
    // Keep audit queries off the normal checkout and dashboard read paths.
    public IReadOnlyList<ReservationActivity> ReadActivity(DateOnly? today = null) => ReadCurrent(today, tx => tx.ReadActivity());

    // The expiry check and normal read share a snapshot. If work is due, recheck under a write
    // lock before reading the result, so two staff sessions cannot advance the same queue twice.
    private T ReadCurrent<T>(DateOnly? today, Func<Session, T> read) where T : class
    {
        if (today is not DateOnly date) return Run(true, read);
        var result = Run(true, tx => tx.PickupsDue(date) ? null : read(tx));
        if (result != null) return result;
        return Run(false, tx =>
        {
            tx.PreparePickups(date, tx.ReadPolicy()!.PickupDays);
            return read(tx);
        });
    }

    // Give the operation a write transaction and return its committed result.
    public T Write<T>(Func<ILibraryTransaction, T> operation) => Run(false, tx => operation(tx));

    // Manage the connection and transaction lifetime and translate SQLite failures for the UI.
    private T Run<T>(bool readOnly, Func<Session, T> operation)
    {
        try
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            // Immediate writes serialize borrowers. Deferred reads see one consistent snapshot.
            using var transaction = connection.BeginTransaction(deferred: readOnly);
            // Commit only after the entire callback succeeds. If a rule or SQL command
            // throws, disposing the transaction rolls back any changes made by the callback.
            var result = operation(new Session(connection, transaction));
            transaction.Commit();
            return result;
        }
        catch (SqliteException ex)
        {
            throw new LibraryException($"SQLite could not complete the operation: {ex.Message}");
        }
    }
}
