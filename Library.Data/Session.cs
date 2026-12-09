using System.Globalization;
using Microsoft.Data.Sqlite;
using UniversityLibrary.Core;

namespace UniversityLibrary.Data;

// Keep all commands for one library operation on the same connection and transaction.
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

    // Return the number of affected rows so an edit can detect an unknown ID.
    internal int Execute(string sql, params object[] values)
    {
        using var command = Command(sql, values);
        return command.ExecuteNonQuery();
    }

    // RETURNING id retrieves the key assigned to this specific row. The caller can
    // refer to it immediately, even when several sessions are adding records.
    private long Insert(string sql, params object[] values)
    {
        using var command = Command(sql + " RETURNING id", values);
        return (long)command.ExecuteScalar()!;
    }

    // Apply the supplied mapping function to each result row before closing the reader.
    private List<T> Rows<T>(string sql, Func<SqliteDataReader, T> map, params object[] values)
    {
        using var command = Command(sql, values);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    // Fixed-width year-month-day text sorts chronologically in SQLite, so the
    // schema can compare stored dates regardless of the Windows display culture.
    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    // Read a stored ISO calendar date using the same format used when saving it.
    private static DateOnly Date(SqliteDataReader row, int i) =>
        DateOnly.ParseExact(row.GetString(i), "yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Upgrade an existing database once. The transaction also covers the schema version,
    // so interruption never leaves a partially upgraded database marked complete.
    internal int UpgradeSchema()
    {
        using var version = Command("PRAGMA user_version");
        var current = (long)version.ExecuteScalar()!;
        if (current is < 0 or > 6) throw new LibraryException("This database requires a different application version.");
        if (current < 1) UpgradeReservations();
        if (current < 2) UpgradeTitleQueues();
        if (current < 3) UpgradePickupHistory();
        if (current < 4) UpgradeCollection();
        if (current < 5) UpgradeEditVersions();
        if (current < 6) Execute("""
            ALTER TABLE policy ADD COLUMN max_active_loans INTEGER NOT NULL DEFAULT 3 CHECK(max_active_loans BETWEEN 1 AND 2147483647);
            PRAGMA user_version=6;
            """);
        return 6;
    }

    // Add renewals, return reminders, copy groups and the original reservation table.
    private void UpgradeReservations() => Execute("""
            ALTER TABLE items ADD COLUMN title_item_id INTEGER REFERENCES items(id);
            CREATE INDEX copies_of_title ON items(title_item_id);
            ALTER TABLE loans ADD COLUMN renewals INTEGER NOT NULL DEFAULT 0 CHECK(renewals BETWEEN 0 AND 1);
            ALTER TABLE loans ADD COLUMN last_reminder TEXT;
            CREATE TABLE reservations (
                id INTEGER PRIMARY KEY, member_id INTEGER NOT NULL REFERENCES members(id),
                item_id INTEGER NOT NULL REFERENCES items(id), requested TEXT NOT NULL,
                UNIQUE(member_id,item_id));
            CREATE INDEX reservation_queue ON reservations(item_id,id);
            PRAGMA user_version=1;
            """);

    // Existing copies begin in good condition. Initialize policy from the existing app configuration on first open.
    private void UpgradeCollection() => Execute("""
        ALTER TABLE items ADD COLUMN condition TEXT NOT NULL DEFAULT 'Good'
            CHECK(condition IN ('Good','Damaged','Missing','UnderRepair','Withdrawn'));
        CREATE TABLE policy(id INTEGER PRIMARY KEY CHECK(id=1),
            loan_days INTEGER NOT NULL CHECK(loan_days BETWEEN 1 AND 36500),
            pickup_days INTEGER NOT NULL CHECK(pickup_days BETWEEN 1 AND 365));
        PRAGMA user_version=4;
        """);

    // Fresh tokens on insert also invalidate dialogs opened before a database restore.
    private void UpgradeEditVersions() => Execute("""
        ALTER TABLE members ADD COLUMN edit_version TEXT NOT NULL DEFAULT '';
        ALTER TABLE items ADD COLUMN edit_version TEXT NOT NULL DEFAULT '';
        UPDATE members SET edit_version=hex(randomblob(16));
        UPDATE items SET edit_version=hex(randomblob(16));
        CREATE TRIGGER member_edit_insert AFTER INSERT ON members BEGIN
            UPDATE members SET edit_version=hex(randomblob(16)) WHERE id=NEW.id; END;
        CREATE TRIGGER item_edit_insert AFTER INSERT ON items BEGIN
            UPDATE items SET edit_version=hex(randomblob(16)) WHERE id=NEW.id; END;
        PRAGMA user_version=5;
        """);

    // Read the policy in this transaction so a concurrent edit cannot change half a checkout.
    public LendingPolicy? ReadPolicy()
    {
        using var command = Command("SELECT loan_days,pickup_days,max_active_loans FROM policy WHERE id=1");
        using var row = command.ExecuteReader();
        return row.Read() ? new LendingPolicy(row.GetInt32(0),row.GetInt32(1),row.GetInt32(2)) : null;
    }

    // The first process to open a migrated database supplies the initial policy.
    public void SavePolicy(LendingPolicy policy, bool initialize) =>
        Execute(initialize ? "INSERT OR IGNORE INTO policy(id,loan_days,pickup_days,max_active_loans) VALUES(1,@p0,@p1,@p2)" :
            "UPDATE policy SET loan_days=@p0,pickup_days=@p1,max_active_loans=@p2 WHERE id=1",
            policy.LoanDays,policy.PickupDays,policy.MaxActiveLoans);

    // Keep the reader's original queue ID. If another healthy copy is free, assign it immediately.
    public void SetCondition(long itemId, CopyCondition condition, string? expectedVersion = null)
    {
        var item = FindCopy(itemId) ?? throw new LibraryException("Item not found.");
        if (Execute("""
            UPDATE items SET condition=@p1,edit_version=hex(randomblob(16))
            WHERE id=@p0 AND (@p2 IS NULL OR edit_version=@p2)
            """, itemId, condition.ToString(), (object?)expectedVersion ?? DBNull.Value) == 0)
            throw new EditConflictException();
        if (condition != CopyCondition.Good && PickupFor(itemId) is { } hold)
        {
            Record(hold.Id, "Pickup copy unavailable");
            Execute("UPDATE reservations SET pickup_id=NULL,deadline=NULL WHERE id=@p0",hold.Id);
        }
        var free = Rows("""
            SELECT id FROM items i WHERE coalesce(title_item_id,id)=@p0 AND available=1 AND condition='Good'
            AND NOT EXISTS(SELECT 1 FROM reservations r WHERE r.pickup_id=i.id) ORDER BY id
            LIMIT (SELECT count(*) FROM reservations WHERE title_id=@p0 AND pickup_id IS NULL)
            """, r => r.GetInt64(0), item.TitleId);
        foreach (var id in free) AllocateCopy(id);
    }

    // Keep event snapshots independent of live queue rows so cancellation cannot erase history.
    private void UpgradePickupHistory() => Execute("""
        ALTER TABLE reservations ADD COLUMN deadline TEXT;
        CREATE INDEX pickup_expiry ON reservations(deadline) WHERE pickup_id IS NOT NULL;
        CREATE TABLE reservation_activity(id INTEGER PRIMARY KEY,reservation_id INTEGER NOT NULL,
            day TEXT NOT NULL,action TEXT NOT NULL,member TEXT NOT NULL,title TEXT NOT NULL,barcode TEXT,deadline TEXT);
        CREATE INDEX reservation_events ON reservation_activity(reservation_id);
        INSERT INTO reservation_activity(reservation_id,day,action,member,title)
            SELECT r.id,r.requested,'Requested',m.name,i.title FROM reservations r
            JOIN members m ON m.id=r.member_id JOIN items i ON i.id=r.title_id ORDER BY r.id;
        PRAGMA user_version=3;
        """);

    private DateOnly operationDate;
    private int pickupDays;

    // The pickup_expiry index covers assigned copies, including legacy holds awaiting a deadline.
    public bool PickupsDue(DateOnly today)
    {
        using var command = Command("""
            SELECT EXISTS(SELECT 1 FROM reservations
                WHERE pickup_id IS NOT NULL AND (deadline IS NULL OR deadline < @p0))
            """, Iso(today));
        return (long)command.ExecuteScalar()! != 0;
    }

    // The deadline is inclusive. Migrated holds receive a full pickup window on first access.
    public void PreparePickups(DateOnly today, int days)
    {
        operationDate = today;
        pickupDays = days;
        var legacy = Rows("SELECT id FROM reservations WHERE pickup_id IS NOT NULL AND deadline IS NULL ORDER BY id", r => r.GetInt64(0));
        foreach (var id in legacy)
        {
            Execute("UPDATE reservations SET deadline=@p1 WHERE id=@p0", id, Iso(today.AddDays(days)));
            Record(id, "Pickup assigned");
        }
        var expired = Rows("SELECT id FROM reservations WHERE deadline < @p0 ORDER BY deadline,id",
            r => r.GetInt64(0), Iso(today));
        foreach (var id in expired) EndReservation(id, true, "Expired");
    }

    // Save the event before changing or deleting its source row.
    private void Record(long id, string action, long? collectedCopy = null) => Execute("""
        INSERT INTO reservation_activity(reservation_id,day,action,member,title,barcode,deadline)
        SELECT r.id,@p1,@p2,m.name,i.title,
            CASE WHEN coalesce(@p3,r.pickup_id) IS NOT NULL THEN printf('UL-%08d',coalesce(@p3,r.pickup_id)) END,r.deadline
        FROM reservations r JOIN members m ON m.id=r.member_id JOIN items i ON i.id=r.title_id WHERE r.id=@p0
        """, id,Iso(operationDate),action,(object?)collectedCopy ?? DBNull.Value);

    // Event order breaks ties when several transitions happen on one calendar day.
    public List<ReservationActivity> ReadActivity() => Rows("""
        SELECT reservation_id,day,action,member,title,barcode,deadline FROM reservation_activity ORDER BY id DESC
        """, r => new ReservationActivity(r.GetInt64(0),Date(r,1),r.GetString(2),r.GetString(3),r.GetString(4),
            r.IsDBNull(5) ? null : r.GetString(5), r.IsDBNull(6) ? null : Date(r,6)));

    // Merge old copy queues in original arrival order. Keep the earliest request when
    // one member queued for several copies of the same title, then allocate shelf stock FIFO.
    private void UpgradeTitleQueues() => Execute("""
        ALTER TABLE reservations RENAME TO old_reservations;
        CREATE TABLE reservations (
            id INTEGER PRIMARY KEY, member_id INTEGER NOT NULL REFERENCES members(id),
            title_id INTEGER NOT NULL REFERENCES items(id), requested TEXT NOT NULL,
            pickup_id INTEGER UNIQUE REFERENCES items(id), UNIQUE(member_id,title_id));
        INSERT INTO reservations(id,member_id,title_id,requested)
        SELECT id,member_id,title_id,requested FROM (
            SELECT r.*,coalesce(i.title_item_id,i.id) AS title_id,
              row_number() OVER(PARTITION BY member_id,coalesce(i.title_item_id,i.id) ORDER BY r.id) AS priority
            FROM old_reservations r JOIN items i ON i.id=r.item_id
        ) WHERE priority=1;
        DROP TABLE old_reservations;
        CREATE INDEX waiting_by_title ON reservations(title_id,id) WHERE pickup_id IS NULL;
        WITH waiting AS (
            SELECT id,title_id,row_number() OVER(PARTITION BY title_id ORDER BY id) AS position FROM reservations
        ), shelf AS (
            SELECT id,coalesce(title_item_id,id) AS title_id,
              row_number() OVER(PARTITION BY coalesce(title_item_id,id) ORDER BY id) AS position FROM items WHERE available=1
        )
        UPDATE reservations SET pickup_id=shelf.id FROM waiting JOIN shelf USING(title_id,position)
        WHERE reservations.id=waiting.id;
        PRAGMA user_version=2;
        """);

    // Link new copies to the original catalogue entry even when copying a later copy.
    public long AddCopy(long itemId) => Insert("""
        INSERT INTO items(type,title,creator,available,title_item_id)
        SELECT type,title,creator,1,coalesce(title_item_id,id) FROM items WHERE id=@p0
        """, itemId);

    // Pin this physical copy to the oldest unassigned request; existing pickups remain stable.
    public void AllocateCopy(long itemId)
    {
        var changed = Execute("""
        UPDATE reservations SET pickup_id=@p0,deadline=@p1
            WHERE EXISTS(SELECT 1 FROM items WHERE id=@p0 AND available=1 AND condition='Good') AND id=(
            SELECT id FROM reservations WHERE title_id=(SELECT coalesce(title_item_id,id) FROM items WHERE id=@p0)
            AND pickup_id IS NULL ORDER BY id LIMIT 1)
        """, itemId, Iso(operationDate.AddDays(pickupDays)));
        if (changed > 0) Record(PickupFor(itemId)!.Value.Id, "Pickup assigned");
    }

    // Check the whole title group before allowing another reservation or renewal.
    public bool HasFreeCopy(long titleId) => Exists("""
        SELECT 1 FROM items i WHERE coalesce(i.title_item_id,i.id)=@p0 AND available=1 AND condition='Good'
        AND NOT EXISTS(SELECT 1 FROM reservations r WHERE r.pickup_id=i.id)
        """, titleId);

    // Assigned pickups already have a copy; only unassigned readers block a renewal.
    public bool HasWaitingReader(long itemId) => Exists("""
        SELECT 1 FROM reservations WHERE title_id=(SELECT coalesce(title_item_id,id) FROM items WHERE id=@p0)
        AND pickup_id IS NULL
        """, itemId);

    // A matching row is sufficient for an eligibility check.
    private bool Exists(string sql, long id)
    {
        using var cmd = Command(sql,id);
        return cmd.ExecuteScalar() != null;
    }

    // Find the member whose pickup is assigned to this exact barcode.
    public (long Id, long MemberId, string Name)? PickupFor(long itemId)
    {
        using var cmd = Command("""
            SELECT r.id,m.id,m.name FROM reservations r JOIN members m ON m.id=r.member_id
            WHERE r.pickup_id=@p0
            """, itemId);
        using var row = cmd.ExecuteReader();
        return row.Read() ? (row.GetInt64(0),row.GetInt64(1),row.GetString(2)) : null;
    }

    // A member may have only one outstanding claim on a particular copy.
    public bool HasClaim(long memberId, long itemId)
    {
        using var cmd = Command("""
            SELECT EXISTS(SELECT 1 FROM reservations WHERE member_id=@p0 AND title_id=@p1)
                OR EXISTS(SELECT 1 FROM loans l JOIN items i ON l.item_id=i.id WHERE member_id=@p0 AND coalesce(i.title_item_id,i.id)=@p1 AND returned IS NULL)
            """, memberId, itemId);
        return (long)cmd.ExecuteScalar()! != 0;
    }

    // Insert the request under the same lock used to verify eligibility.
    public long Reserve(long memberId, long itemId, DateOnly requested)
    {
        // Activity survives queue removal; its index provides a durable, never-reused request ID.
        var id = Insert("""
            INSERT INTO reservations(id,member_id,title_id,requested)
            VALUES((SELECT coalesce(max(reservation_id),0)+1 FROM reservation_activity),@p0,@p1,@p2)
            """, memberId,itemId,Iso(requested));
        Record(id, "Requested");
        return id;
    }

    // Free the next place in the queue after pickup or cancellation.
    public void RemoveReservation(long id, bool reassign) => EndReservation(id, reassign, "Cancelled");

    // Release and optionally reassign the physical copy under the same write lock as its history.
    private void EndReservation(long id, bool reassign, string reason, long? collectedCopy = null)
    {
        Record(id, reason, collectedCopy);
        using var pickup = Command("SELECT pickup_id FROM reservations WHERE id=@p0", id);
        var copy = pickup.ExecuteScalar();
        if (Execute("DELETE FROM reservations WHERE id=@p0",id) == 0) throw new LibraryException("Reservation not found.");
        if (reassign && copy is long itemId) AllocateCopy(itemId);
    }

    // If a reader takes another free copy, release their original pickup to the next reader.
    public void CompletePickup(long memberId, long itemId)
    {
        using var cmd = Command("""
            SELECT id,pickup_id FROM reservations WHERE member_id=@p0 AND title_id=(
                SELECT coalesce(title_item_id,id) FROM items WHERE id=@p1)
            """, memberId, itemId);
        long reservationId;
        bool releaseOtherCopy;
        using (var row = cmd.ExecuteReader())
        {
            if (!row.Read()) return;
            reservationId = row.GetInt64(0);
            releaseOtherCopy = !row.IsDBNull(1) && row.GetInt64(1) != itemId;
        }
        EndReservation(reservationId, releaseOtherCopy, "Collected", itemId);
    }

    // Increment the persisted renewal count together with the new deadline.
    public void Renew(long loanId, DateOnly due) =>
        Execute("UPDATE loans SET due=@p1,renewals=renewals+1 WHERE id=@p0",loanId,Iso(due));

    // Keep the reminder date on the original loan for history and reports.
    public void MarkReminder(long loanId, DateOnly date) =>
        Execute("UPDATE loans SET last_reminder=@p1 WHERE id=@p0",loanId,Iso(date));

    // The partial member index keeps completed loans out of the checkout count.
    public (string Name, long ActiveCount)? FindBorrower(long memberId)
    {
        using var command = Command("""
            SELECT name, (SELECT count(*) FROM loans WHERE member_id=m.id AND returned IS NULL)
            FROM members AS m WHERE m.id=@p0
            """, memberId);
        using var row = command.ExecuteReader();
        return row.Read() ? (row.GetString(0), row.GetInt64(1)) : null;
    }

    // Read one catalogue row by primary key before reserving the copy.
    public (string Title, bool Available, long TitleId)? FindCopy(long itemId)
    {
        using var command = Command("SELECT title,(available AND condition='Good'),coalesce(title_item_id,id) FROM items WHERE id=@p0", itemId);
        using var row = command.ExecuteReader();
        return row.Read() ? (row.GetString(0), row.GetBoolean(1), row.GetInt64(2)) : null;
    }

    // Include closed loans in the lookup so Core can distinguish a duplicate return from a missing loan.
    public LoanDetails? FindLoan(long loanId)
    {
        using var command = Command("""
            SELECT l.item_id,i.title,m.name,l.start,l.returned,l.due,l.renewals,l.last_reminder
            FROM loans AS l JOIN items AS i ON i.id=l.item_id JOIN members AS m ON m.id=l.member_id
            WHERE l.id=@p0
            """, loanId);
        using var row = command.ExecuteReader();
        return row.Read() ? new LoanDetails(row.GetInt64(0), row.GetString(1), row.GetString(2),
            Date(row, 3), row.IsDBNull(4) ? null : Date(row, 4), Date(row,5), row.GetInt32(6),
            row.IsDBNull(7) ? null : Date(row,7)) : null;
    }

    // The four counts exclude completed loans, out-of-service copies and assigned pickups as appropriate.
    public DashboardSummary ReadDashboard(DateOnly today)
    {
        using var counts = Command("""
            SELECT (SELECT count(*) FROM members),
                   (SELECT count(*) FROM items i WHERE available=1 AND condition='Good'
                    AND NOT EXISTS(SELECT 1 FROM reservations r WHERE r.pickup_id=i.id)),
                   (SELECT count(*) FROM loans WHERE returned IS NULL),
                   (SELECT count(*) FROM loans WHERE returned IS NULL AND due < @p0)
            """, Iso(today));
        var deadlines = Rows("""
            SELECT l.due,'Loan due',m.id,m.name,i.id,i.title FROM loans l
            JOIN members m ON l.member_id=m.id JOIN items i ON l.item_id=i.id
            WHERE l.returned IS NULL AND l.due BETWEEN @p0 AND @p1
            UNION ALL
            SELECT r.deadline,'Pickup expires',m.id,m.name,i.id,i.title FROM reservations r
            JOIN members m ON r.member_id=m.id JOIN items i ON r.pickup_id=i.id WHERE r.deadline=@p0
            """, r => new DashboardDeadline(Date(r,0), r.GetString(1), r.GetInt64(2), r.GetString(3),
                r.GetInt64(4), r.GetString(5)), Iso(today), Iso(today.AddDays(6)));
        using var row = counts.ExecuteReader();
        row.Read();
        return new DashboardSummary(row.GetInt64(0), row.GetInt64(1), row.GetInt64(2), row.GetInt64(3),
            deadlines.OrderBy(d => d.Date).ThenBy(d => d.MemberName).ThenBy(d => d.CopyId).ToList());
    }

    // Reconstruct related domain objects from the three tables within this transaction.
    public LibraryView Read()
    {
        var members = Rows("SELECT id,name,email,phone,edit_version FROM members ORDER BY id",
            r => new Member(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3)) { EditVersion = r.GetString(4) });
        // Both subclasses share a List<LibraryItem>. Callers dispatch GetDetails() at runtime.
        var items = Rows<LibraryItem>("SELECT id,type,title,creator,available,coalesce(title_item_id,id),condition,edit_version FROM items ORDER BY id",
            r => r.GetString(1) == "Book" ? new Book(r.GetInt64(0), r.GetString(2), r.GetString(3), r.GetBoolean(4)) { EditVersion = r.GetString(7), TitleId = r.GetInt64(5), Condition = Enum.Parse<CopyCondition>(r.GetString(6)) }
                : new Journal(r.GetInt64(0), r.GetString(2), r.GetString(3), r.GetBoolean(4)) { EditVersion = r.GetString(7), TitleId = r.GetInt64(5), Condition = Enum.Parse<CopyCondition>(r.GetString(6)) });
        // Resolve foreign keys to the same objects held in this view's member and item
        // lists. Attaching an active loan then updates the member the screens will read.
        var memberById = members.ToDictionary(m => m.MemberId);
        var itemById = items.ToDictionary(i => i.Id);
        var loans = Rows("SELECT id,member_id,item_id,start,due,returned,renewals,last_reminder FROM loans ORDER BY id",
            r => new Loan(r.GetInt64(0), memberById[r.GetInt64(1)], itemById[r.GetInt64(2)],
                Date(r, 3), Date(r, 4), r.IsDBNull(5) ? null : Date(r, 5), r.GetInt32(6), r.IsDBNull(7) ? null : Date(r, 7)));
        var queue = Rows("SELECT id,member_id,title_id,requested,pickup_id,deadline FROM reservations ORDER BY id",
            r => new Reservation(r.GetInt64(0), memberById[r.GetInt64(1)], itemById[r.GetInt64(2)], Date(r,3), r.IsDBNull(4) ? null : itemById[r.GetInt64(4)], r.IsDBNull(5) ? null : Date(r,5)));
        return new LibraryView(members, items, loans, queue, ReadPolicy()?.MaxActiveLoans ?? LendingPolicy.DefaultMaxActiveLoans);
    }

    // Store the validated contact details and return the new member's key.
    public long AddMember(string name, string email, string phone) =>
        Insert("INSERT INTO members(name,email,phone) VALUES(@p0,@p1,@p2)", name, email, phone);

    // Update the member by primary key and report a missing record to the caller.
    public void UpdateMember(long id, string name, string email, string phone, string expectedVersion)
    {
        if (Execute("UPDATE members SET name=@p1,email=@p2,phone=@p3,edit_version=hex(randomblob(16)) WHERE id=@p0 AND edit_version=@p4",
            id, name, email, phone, expectedVersion) == 0) throw new EditConflictException();
    }

    // Store the concrete item type and register the new copy as available.
    public long AddItem(ItemType type, string title, string creator) =>
        Insert("INSERT INTO items(type,title,creator,available) VALUES(@p0,@p1,@p2,1)", type.ToString(), title, creator);

    // Change catalogue text by ID while preserving the copy's circulation state.
    public void UpdateItem(long id, string title, string creator, string expectedVersion)
    {
        if (Execute("""
            UPDATE items SET title=@p1,creator=@p2,edit_version=hex(randomblob(16)) WHERE coalesce(title_item_id,id)=
                (SELECT coalesce(title_item_id,id) FROM items WHERE id=@p0 AND edit_version=@p3)
            """, id, title, creator, expectedVersion) == 0)
            throw new EditConflictException();
    }

    // Write both the availability change and the loan using the caller's transaction.
    public long OpenLoan(long memberId, long itemId, DateOnly start, DateOnly due)
    {
        Execute("UPDATE items SET available=0 WHERE id=@p0", itemId);
        return Insert("INSERT INTO loans(member_id,item_id,start,due) VALUES(@p0,@p1,@p2,@p3)",
            memberId, itemId, Iso(start), Iso(due));
    }

    // Record the return on the original loan and release the copy in the same
    // transaction. Keeping the row preserves who borrowed it and when.
    public void CloseLoan(long loanId, long itemId, DateOnly returned)
    {
        Execute("UPDATE loans SET returned=@p1 WHERE id=@p0", loanId, Iso(returned));
        Execute("UPDATE items SET available=1 WHERE id=@p0", itemId);
    }
}
