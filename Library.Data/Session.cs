using System.Globalization;
using Microsoft.Data.Sqlite;
using UniversityLibrary.Core;

namespace UniversityLibrary.Data;

internal sealed class Session(SqliteConnection db, SqliteTransaction transaction) : ILibraryTransaction
{
    // SQL is fixed by the application. Staff-entered values are always bound as parameters.
    private SqliteCommand Command(string sql, params object[] values)
    {
        var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        for (int i = 0; i < values.Length; i++)
            command.Parameters.AddWithValue($"@p{i}", values[i]);
        return command;
    }

    internal int Execute(string sql, params object[] values)
    {
        using var command = Command(sql, values);
        return command.ExecuteNonQuery();
    }

    private long Insert(string sql, params object[] values)
    {
        using var command = Command(sql + " RETURNING id", values);
        return (long)command.ExecuteScalar()!;
    }

    private List<T> Rows<T>(string sql, Func<SqliteDataReader, T> map)
    {
        using var command = Command(sql);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly Date(SqliteDataReader row, int i) =>
        DateOnly.ParseExact(row.GetString(i), "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public LibraryView Read()
    {
        var members = Rows("SELECT id,name,email,phone FROM members ORDER BY id",
            r => new Member(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3)));
        // Both subclasses share a List<LibraryItem>. Callers dispatch GetDetails() at runtime.
        var items = Rows<LibraryItem>("SELECT id,type,title,creator,available FROM items ORDER BY id",
            r => r.GetString(1) == "Book" ? new Book(r.GetInt64(0), r.GetString(2), r.GetString(3), r.GetBoolean(4))
                : new Journal(r.GetInt64(0), r.GetString(2), r.GetString(3), r.GetBoolean(4)));
        var memberById = members.ToDictionary(m => m.MemberId);
        var itemById = items.ToDictionary(i => i.Id);
        var loans = Rows("SELECT id,member_id,item_id,start,due,returned FROM loans ORDER BY id",
            r => new Loan(r.GetInt64(0), memberById[r.GetInt64(1)], itemById[r.GetInt64(2)],
                Date(r, 3), Date(r, 4), r.IsDBNull(5) ? null : Date(r, 5)));
        return new LibraryView(members, items, loans);
    }

    public long AddMember(string name, string email, string phone) =>
        Insert("INSERT INTO members(name,email,phone) VALUES(@p0,@p1,@p2)", name, email, phone);

    public void UpdateMember(long id, string name, string email, string phone)
    {
        if (Execute("UPDATE members SET name=@p1,email=@p2,phone=@p3 WHERE id=@p0", id, name, email, phone) == 0)
            throw new LibraryException("Member not found.");
    }

    public long AddItem(ItemType type, string title, string creator) =>
        Insert("INSERT INTO items(type,title,creator,available) VALUES(@p0,@p1,@p2,1)", type.ToString(), title, creator);

    public void UpdateItem(long id, string title, string creator)
    {
        if (Execute("UPDATE items SET title=@p1,creator=@p2 WHERE id=@p0", id, title, creator) == 0)
            throw new LibraryException("Item not found.");
    }

    public long OpenLoan(long memberId, long itemId, DateOnly start, DateOnly due)
    {
        Execute("UPDATE items SET available=0 WHERE id=@p0", itemId);
        return Insert("INSERT INTO loans(member_id,item_id,start,due) VALUES(@p0,@p1,@p2,@p3)",
            memberId, itemId, Iso(start), Iso(due));
    }

    public void CloseLoan(long loanId, long itemId, DateOnly returned)
    {
        Execute("UPDATE loans SET returned=@p1 WHERE id=@p0", loanId, Iso(returned));
        Execute("UPDATE items SET available=1 WHERE id=@p0", itemId);
    }
}
