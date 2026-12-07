using Microsoft.Data.Sqlite;
using UniversityLibrary.Core;

namespace UniversityLibrary.Data;

public static class LibraryDatabase
{
    public static string PathName
    {
        get
        {
            var path = Environment.GetEnvironmentVariable("UNIVERSITY_LIBRARY_DB");
            if (string.IsNullOrWhiteSpace(path))
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "UniversityLibrary", "library.db");
            if (!Path.IsPathFullyQualified(path))
                throw new LibraryException("UNIVERSITY_LIBRARY_DB must contain an absolute file path.");
            return Path.GetFullPath(path);
        }
    }

    public static Library Open()
    {
        var days = 14;
        var setting = Environment.GetEnvironmentVariable("UNIVERSITY_LIBRARY_LOAN_DAYS");
        if (setting != null && !int.TryParse(setting, out days))
            throw new LibraryException("UNIVERSITY_LIBRARY_LOAN_DAYS must be a whole number.");
        return new Library(new SqliteLibraryStore(PathName), days);
    }
}

// Storage has a single responsibility: persist and reconstruct the domain graph atomically.
public sealed class SqliteLibraryStore : ILibraryStore
{
    private readonly string connectionString;
    public SqliteLibraryStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        connectionString = new SqliteConnectionStringBuilder {
            DataSource = path, ForeignKeys = true, DefaultTimeout = 5
        }.ToString();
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
            """));
    }

    public LibraryView Read() => Run(true, tx => tx.Read());
    public T Write<T>(Func<ILibraryTransaction, T> operation) => Run(false, tx => operation(tx));

    private T Run<T>(bool readOnly, Func<Session, T> operation)
    {
        try
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            // Immediate writes serialize borrowers. Deferred reads see one consistent snapshot.
            using var transaction = connection.BeginTransaction(deferred: readOnly);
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
