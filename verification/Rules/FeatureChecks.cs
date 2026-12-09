using Microsoft.Data.Sqlite;
using UniversityLibrary.Core;
using UniversityLibrary.Data;

internal static class FeatureChecks
{
    // Seed the original schema to exercise the real first-open migration path, including existing IDs.
    internal static void Run()
    {
        var dir = Directory.CreateTempSubdirectory("library-features-").FullName;
        CheckEditingAndDeadlines(dir);
        CheckCollectionManagement(dir);
        CheckPickupAndBackup(dir);
        CheckQueueMigration(Path.Combine(dir, "queue-v1.db"));
        var db = Path.Combine(dir, "legacy.db");
        using (var connection = new SqliteConnection($"Data Source={db}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE members(id INTEGER PRIMARY KEY,name TEXT,email TEXT,phone TEXT);
                CREATE TABLE items(id INTEGER PRIMARY KEY,type TEXT,title TEXT,creator TEXT,available INTEGER);
                CREATE TABLE loans(id INTEGER PRIMARY KEY,member_id INTEGER REFERENCES members(id),
                    item_id INTEGER REFERENCES items(id),start TEXT,due TEXT,returned TEXT);
                INSERT INTO members VALUES(7,'Original','member@example.edu','01234567');
                INSERT INTO items VALUES(21,'Journal','Campus Review','Campus Press',0);
                INSERT INTO loans VALUES(37,7,21,'2026-01-01','2026-01-15',NULL);
                """;
            command.ExecuteNonQuery();
        }

        var day = new DateOnly(2026,1,15);
        var library = new Library(new SqliteLibraryStore(db), 14, () => day);
        var messages = new List<string>();
        var email = new EmailNotifier(messages.Add);
        var sms = new SmsNotifier(messages.Add);
        var original = library.Read().Loans.Single();
        Check(original.LoanId == 37 && original.Member.MemberId == 7 && original.LibraryItem.Barcode == "UL-00000021"
            && original.Renewals == 0 && original.ReturnDate == null, "Legacy loan and copy IDs survive migration");
        Reject(() => library.Remind(37,sms), "overdue");
        library.Renew(37,email);
        var renewed = library.Read().Loans.Single();
        Check(renewed.DueDate == new DateOnly(2026,1,29) && renewed.Renewals == 1
            && messages.Last().Contains("2026-01-15 to 2026-01-29"), "Renew from the existing due date");
        Reject(() => library.Renew(37,email), "already been renewed");

        var second = library.AddMember("Second", "second@example.edu","01234567");
        var third = library.AddMember("Third", "third@example.edu","01234568");
        var another = library.AddCopy(21);
        library.EditItem(another, "Journal, revised", "Campus Press", library.Read().Items.Single(i => i.Id == another).EditVersion);
        var view = library.Read();
        Check(view.Items.All(i => i.TitleId == 21 && i.Title == "Journal, revised")
            && view.CopyCounts[21] == "1 of 2 available" && view.Items.Select(i => i.Barcode).Distinct().Count() == 2,
            "Copies share catalogue details and have distinct barcodes");
        Reject(() => library.Reserve(second,another), "available to borrow");
        Reject(() => library.Reserve(second,21), "available to borrow");
        library.Borrow(7,another,email);
        Check(view.ByBarcode($" ul-{another:D8} ").Id == another, "Barcode identifies the other copy of the same title");
        Reject(() => view.ByBarcode("UL-unknown"), "Barcode not found");
        Reject(() => library.Reserve(7,21), "already holds");
        library.Reserve(second,another);
        library.Reserve(third,21);
        Reject(() => library.Reserve(third,21), "already holds");

        day = renewed.DueDate.AddDays(1);
        Reject(() => library.Renew(37,email), "Overdue");
        library.Remind(37,sms);
        Reject(() => library.Remind(37,sms), "already been recorded");
        day = day.AddDays(1);
        library.Remind(37,email);
        Check(library.Read().Loans.Single(l => l.LoanId == 37).LastReminder == day, "Reminder date persists across channels and days");
        library.Return(37,sms);
        Check(messages.Last().Contains("Pickup notice for Second"), "Return announces the next waiting member");
        Reject(() => library.Renew(37,email), "Returned");
        Reject(() => library.Remind(37,sms), "overdue");
        Reject(() => library.Borrow(third,21,email), "reserved for Second");
        var checkout = library.Borrow(second,21,email);
        Reject(() => library.Renew(checkout,email), "waiting");
        var reopened = new Library(new SqliteLibraryStore(db),14,() => day);
        view = reopened.Read();
        Check(view.Reservations.Single().Member.MemberId == third && view.Loans.Count == 3,
            "Only the fulfilled reservation is removed on checkout");
        reopened.CancelReservation(view.Reservations.Single().Id);
        reopened.Renew(checkout,email);
        Check(reopened.Read().Reservations.Count == 0, "Cancellation releases the queue");

        var report = Path.Combine(dir,"history.csv");
        LoanReport.Export(report, view.History(7,LoanStatus.Returned,day),day);
        var lines = File.ReadAllLines(report);
        Check(lines.Length == 2 && lines[1].Contains("UL-00000021") && lines[1].Contains("\"Journal, revised\"")
            && lines[1].Contains("Returned,1,2026-01-31"), "CSV exports filtered history with quoted text and reminder date");
        Reject(() => LoanReport.Export(report,view.Loans,day), "Could not export");
        var empty = Path.Combine(dir,"empty.csv");
        LoanReport.Export(empty,[],day);
        Check(File.ReadAllLines(empty).Length == 1, "Empty CSV includes column headers");
    }

    // Two independent sessions retain the versions each editor actually observed.
    private static void CheckEditingAndDeadlines(string dir)
    {
        var path = Path.Combine(dir,"edits.db");
        var today = new DateOnly(2026,5,10);
        var first = new Library(new SqliteLibraryStore(path),7,() => today);
        var other = new Library(new SqliteLibraryStore(path),7,() => today);
        var member = first.AddMember("Reader","reader@example.edu","0123456");
        var copy = first.AddItem(ItemType.Book,"Atlas","A. Reed");
        var sibling = first.AddCopy(copy);
        var original = other.Read();
        var m = original.Members.Single();
        first.EditMember(member,m.FullName,m.Email,"0771112222",m.EditVersion);
        Reject(() => other.EditMember(member,m.FullName,"new@example.edu",m.PhoneNumber,m.EditVersion),"changed");
        var fresh = other.Read().Members.Single();
        other.EditMember(member,fresh.FullName,"new@example.edu",fresh.PhoneNumber,fresh.EditVersion);
        Check(first.Read().Members.Single().PhoneNumber == "0771112222", "Reloaded edit preserves the other staff member's phone correction");
        first.EditItem(copy,"World Atlas","A. Reed",original.Items.Single(i => i.Id == copy).EditVersion);
        Reject(() => other.EditItem(sibling,"Stale atlas","A. Reed",original.Items.Single(i => i.Id == sibling).EditVersion),"changed");
        Check(other.Read().Items.All(i => i.Title == "World Atlas"), "Conflicting edits across physical copies are rejected");
        var item = original.Items[0];
        var person = original.Members[0];
        var loans = new List<Loan>();
        foreach (int offset in new[]{-1,0,6,7})
            loans.Add(new Loan(offset+10,person,item,today.AddDays(-10),today.AddDays(offset),null));
        loans.Add(new Loan(30,person,item,today.AddDays(-10),today,today));
        var holds = new List<Reservation> { new(1,person,item,today,item,today),new(2,person,item,today,null,null) };
        var view = new LibraryView([person],[item],loans,holds);
        var deadlines = view.UpcomingDeadlines(today).ToList();
        Check(deadlines.Count == 3 && deadlines.Count(r => r.Kind == "Pickup expires") == 1 &&
            deadlines.Last().Date == today.AddDays(6), "Dashboard includes open loans due today through day six and pickups expiring today");
    }

    // Exercise two open clients against the same policy, title queue and physical copies.
    private static void CheckCollectionManagement(string dir)
    {
        var path = Path.Combine(dir,"collection.db");
        var today = new DateOnly(2026,5,10);
        var staff = new Library(new SqliteLibraryStore(path),14,() => today);
        var desk = new Library(new SqliteLibraryStore(path),7,() => today);
        var notify = new EmailNotifier(_ => { });
        var owner = staff.AddMember("Owner","owner@example.edu","01234567");
        var reader = staff.AddMember("Reader","reader@example.edu","01234568");
        var next = staff.AddMember("Next","next@example.edu","01234569");
        var a = staff.AddItem(ItemType.Book,"Water","Author");
        var b = staff.AddCopy(a);
        var loanA = staff.Borrow(owner,a,notify);
        var loanB = staff.Borrow(owner,b,notify);
        var first = staff.Reserve(reader,a);
        staff.Reserve(next,a);
        Check(desk.Read().LongestQueues().Single().Count == 2, "Waiting report counts unassigned readers by title");
        staff.Return(loanA,notify,CopyCondition.Damaged);
        var view = desk.Read();
        Check(view.Reservations.All(r => r.Pickup == null) && view.Loans.Single(l => l.LoanId == loanA).ReturnDate == today,
            "Damaged return closes checkout and preserves the waiting queue");
        Reject(() => desk.Borrow(owner,a,notify),"unavailable");
        desk.Return(loanB,notify);
        var hold = staff.Read().Reservations.Single(r => r.Id == first);
        Check(hold.Pickup?.Id == b, "First reader receives the healthy copy");
        staff.ChangePolicy(21,6);
        Check(desk.Policy == new LendingPolicy(21,6) && desk.Read().Reservations.Single(r => r.Id == first).Deadline == hold.Deadline
            && desk.Read().Loans.All(l => l.DueDate == today.AddDays(14)), "Shared settings preserve promised dates");
        desk.ChangeCondition(b,CopyCondition.Withdrawn);
        desk.ChangeCondition(a,CopyCondition.UnderRepair);
        Check(staff.Read().Reservations.All(r => r.Pickup == null), "Withdrawing a held copy releases the barcode");
        desk.ChangeCondition(a,CopyCondition.Good);
        var restoredHold = staff.Read().Reservations.Single(r => r.Id == first);
        Check(restoredHold.Pickup?.Id == a && restoredHold.Deadline == today.AddDays(6), "Repaired copy honours original queue priority and new pickup window");
        var current = staff.Borrow(reader,a,notify);
        Check(desk.Read().Loans.Single(l => l.LoanId == current).DueDate == today.AddDays(21), "Existing session applies new loan period");
        var backup = Path.Combine(dir,"collection-backup.db");
        LibraryBackup.Create(path,backup);
        staff.ChangePolicy(1,1);
        staff.ChangeCondition(b,CopyCondition.Missing);
        LibraryBackup.Restore(path,backup);
        view = desk.Read();
        Check(desk.Policy == new LendingPolicy(21,6) && view.Items.Single(i => i.Id == b).Condition == CopyCondition.Withdrawn,
            "Backup restores policy and individual copy conditions");
        Check(view.MostBorrowed(today,today).Single().Count == 3 && !view.MostBorrowed(today.AddDays(1),today.AddDays(2)).Any()
            && view.LongestQueues().Single().Count == 1, "Rankings group checkouts across copies and separate current demand");
        Reject(() => view.MostBorrowed(today,today.AddDays(-1)), "start date");
        Reject(() => staff.ChangePolicy(0,3),"Loan period");

        // Recreate the previous backup format on the test snapshot and check its documented defaults.
        using (var old = new SqliteConnection($"Data Source={backup}"))
        {
            old.Open();
            using var cmd = old.CreateCommand();
            cmd.CommandText = "ALTER TABLE items DROP COLUMN condition; DROP TABLE policy; PRAGMA user_version=3;";
            cmd.ExecuteNonQuery();
        }
        staff.ChangePolicy(8,2);
        LibraryBackup.Restore(path,backup);
        Check(desk.Policy == new LendingPolicy(8,2) && desk.Read().Items.All(i => i.Condition == CopyCondition.Good),
            "Previous-version backup restores copies and preserves the destination policy");
    }

    // Advance a controlled clock, restore an online backup, then reject a corrupt candidate.
    private static void CheckPickupAndBackup(string dir)
    {
        var path = Path.Combine(dir, "circulation.db");
        var backup = Path.Combine(dir, "snapshot.db");
        var date = new DateOnly(2026, 6, 1);
        var library = new Library(new SqliteLibraryStore(path), 1, () => date, pickupDays: 2);
        var notify = new EmailNotifier(_ => { });
        var owner = library.AddMember("Owner","owner@example.edu","0123456");
        var first = library.AddMember("First","first@example.edu","0123457");
        var next = library.AddMember("Next","next@example.edu","0123458");
        var copy = library.AddItem(ItemType.Book,"Ecology","B. Reed");
        var other = library.AddItem(ItemType.Book,"Atlas","B. Reed");
        library.Borrow(next,other,notify);
        var loan = library.Borrow(owner,copy,notify);
        var firstId = library.Reserve(first,copy);
        var nextId = library.Reserve(next,copy);
        library.Return(loan,notify);
        date = date.AddDays(2);
        Check(library.Read().Reservations.Single(r => r.Id == firstId).Deadline == date,
            "Pickup remains valid through the configured deadline");
        date = date.AddDays(1);
        var dashboard = library.Dashboard();
        var view = library.Read();
        var pickup = view.Reservations.Single();
        Check(dashboard.Members == view.Members.Count && dashboard.Available == view.Catalogue(available:true).Count()
            && dashboard.Active == view.Loans.Count(l => !l.ReturnDate.HasValue)
            && dashboard.Overdue == view.History(null,LoanStatus.Overdue,date).Count()
            && dashboard.Deadlines.Select(d => (d.Date,d.Kind,d.CopyId)).SequenceEqual(
                view.UpcomingDeadlines(date).Select(d => (d.Date,d.Kind,d.Copy.Id))),
            "Dashboard processes expired pickups and matches the full snapshot");
        Check(pickup.Id == nextId && pickup.Pickup?.Id == copy && pickup.Deadline == date.AddDays(2),
            "Expired hold transfers the same barcode with a fresh pickup window");
        var summary = view.CheckoutSummary(next,date);
        Check(summary.Contains("1 of 3") && summary.Contains("Atlas") && summary.Contains(pickup.Pickup!.Barcode),
            "Member summary includes borrowed count, overdue title and ready barcode");
        var history = library.ReservationHistory();
        Check(history.Where(a => a.ReservationId == firstId).Select(a => a.Action)
            .SequenceEqual(new[] {"Expired","Pickup assigned","Requested"}), "Expired reservation retains its full history");

        LibraryBackup.Create(path,backup);
        Reject(() => LibraryBackup.Create(path,backup),"new backup");
        library.Borrow(next,copy,notify);
        Check(library.ReservationHistory().First().Action == "Collected", "Collection remains in the ledger");
        LibraryBackup.Restore(path,backup);
        var restored = library.Read();
        Check(restored.Reservations.Single().Id == nextId && restored.Reservations.Single().Deadline == pickup.Deadline
            && restored.Reservations.Single().Pickup?.Id == copy && restored.Loans.Count == view.Loans.Count
            && library.ReservationHistory().SequenceEqual(history), "Restore recovers loans, pickup deadline and event history");
        library.CancelReservation(nextId);
        Check(library.ReservationHistory().First().Action == "Cancelled", "Cancellation remains in the ledger");
        using (var db = new SqliteConnection($"Data Source={backup}"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE items SET available=1 WHERE id=$other";
            cmd.Parameters.AddWithValue("$other",other);
            cmd.ExecuteNonQuery();
        }
        Reject(() => LibraryBackup.Restore(path,backup),"inconsistent");
        Check(library.Read().Reservations.Count == 0 && library.ReservationHistory().First().Action == "Cancelled",
            "Invalid backup rejection preserves live records");
        var newRequest = library.Reserve(owner,other);
        Check(newRequest > nextId, "Reservation IDs remain unique after queue removal");
    }

    // Reopen the previous schema with duplicate requests and two available copies of one title.
    private static void CheckQueueMigration(string path)
    {
        using (var db = new SqliteConnection($"Data Source={path}"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE members(id INTEGER PRIMARY KEY,name TEXT,email TEXT,phone TEXT);
                CREATE TABLE items(id INTEGER PRIMARY KEY,type TEXT,title TEXT,creator TEXT,available INTEGER,title_item_id INTEGER);
                CREATE TABLE loans(id INTEGER PRIMARY KEY,member_id INTEGER,item_id INTEGER,start TEXT,due TEXT,
                    returned TEXT,renewals INTEGER,last_reminder TEXT);
                CREATE TABLE reservations(id INTEGER PRIMARY KEY,member_id INTEGER,item_id INTEGER,requested TEXT);
                INSERT INTO members VALUES(1,'A','a@example.edu','12345'),(2,'B','b@example.edu','12345'),(3,'C','c@example.edu','12345');
                INSERT INTO items VALUES(8,'Book','Math','Author',1,NULL),(9,'Book','Math','Author',1,8);
                INSERT INTO reservations VALUES(10,1,9,'2026-01-01'),(11,2,8,'2026-01-01'),
                    (12,1,8,'2026-01-02'),(13,3,8,'2026-01-03');
                PRAGMA user_version=1;
                """;
            cmd.ExecuteNonQuery();
        }
        var lib = new Library(new SqliteLibraryStore(path));
        var queue = lib.Read().Reservations;
        Check(queue.Select(r => r.Id).SequenceEqual(new long[] {10,11,13}) &&
            queue.All(r => r.TitleItem.Id == 8) && queue[0].Pickup?.Id == 8 &&
            queue[1].Pickup?.Id == 9 && queue[2].Pickup == null, "Previous copy queues migrate in FIFO order");
        lib.CancelReservation(10);
        queue = new Library(new SqliteLibraryStore(path)).Read().Reservations;
        Check(queue[0].Pickup?.Id == 9 && queue[1].Pickup?.Id == 8, "Cancellation reassigns only the released barcode");
    }

    // Verify that an ineligible action reports the specific business rule to staff.
    private static void Reject(Action action, string fragment)
    {
        try { action(); }
        catch (LibraryException e) when (e.Message.Contains(fragment,StringComparison.OrdinalIgnoreCase)) { return; }
        throw new InvalidOperationException($"Expected rejection containing '{fragment}'.");
    }

    // Fail fast with the scenario name when a persisted result differs from expectations.
    private static void Check(bool result,string label)
    {
        if (!result) throw new InvalidOperationException(label);
        Console.WriteLine($"PASS: {label}");
    }
}
