using UniversityLibrary.Core;
using UniversityLibrary.Data;

var db = Path.Combine(Path.GetTempPath(), $"library-rules-{Guid.NewGuid():N}.db");
var store = new SqliteLibraryStore(db);
var date = new DateOnly(2026, 1, 1);
var library = new Library(store, 7, () => date);
var notices = new List<string>();
var email = new EmailNotifier(notices.Add);
var sms = new SmsNotifier(notices.Add);
var ann = library.AddMember("Ann", "ann@example.edu", "0123456789");
var ben = library.AddMember("Ben", "ben@example.edu", "0223456789");
var book = library.AddItem(ItemType.Book, "O'Brien's Atlas", "Silva");
var journal = library.AddItem(ItemType.Journal, "Science", "Campus Press");
library.EditItem(journal, "Science Review", "University Press");
library.EditMember(ben, "Benjamin", "benjamin@example.edu", "0334456789");
var id = library.Borrow(ann, book, email);
var view = library.Read();
Check(view.FindMembers("BENJ").Single().MemberId == ben, "Edited member search");
Check(view.Catalogue("PRESS", ItemType.Journal, true).Single().Id == journal, "Publisher, type and availability filters");
Check(view.Catalogue("atlas", ItemType.Book, false).Single().Id == book, "Title and checked-out filter");
Check(!view.Catalogue("press", ItemType.Book).Any(), "Nonmatching type");
Check(view.Items.Select(i => i.GetDetails()).Any(d => d.Contains("published by")), "Journal override");
Check(view.History(ann).Single().LoanId == id && !view.History(ben).Any(), "Member isolation");
date = date.AddDays(7);
Check(!view.History(null, LoanStatus.Overdue, date).Any(), "Due today is on time");
date = date.AddDays(1);
Check(view.History(ann, LoanStatus.Overdue, date).Single().LoanId == id, "Overdue after due date");
Check(view.History(ann, LoanStatus.Active, date).Count() == 1, "Active includes overdue");
library.Return(id, sms);
view = library.Read();
Check(!view.History(null, LoanStatus.Overdue, date).Any(), "Returned item excluded from overdue");
Check(view.History(ann, LoanStatus.Returned, date).Single().ReturnDate == date, "Return date preserved");
Check(view.Members.Single(m => m.MemberId == ann).BorrowedItems.Count == 0, "Current items cleared");
Check(notices.Count == 2 && notices[0].StartsWith("[Email]") && notices[1].StartsWith("SMS |"), "Notification channels");

// Separate connections contend for the same item as two staff applications would.
using var start = new Barrier(2);
var attempts = new[] { ann, ben }.Select(member => Task.Run(() =>
{
    var other = new Library(new SqliteLibraryStore(db));
    start.SignalAndWait();
    try { other.Borrow(member, book, new SmsNotifier(_ => { })); return true; }
    catch (LibraryException ex) when (ex.Message.Contains("unavailable")) { return false; }
})).ToArray();
Check((await Task.WhenAll(attempts)).Count(success => success) == 1, "Concurrent checkout has exactly one winner");
view = library.Read();
Check(view.Loans.Count(l => l.ReturnDate is null) == 1 && !view.Items.Single(i => i.Id == book).IsAvailable,
    "Failed checkout preserves consistency");

static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS: {label}");
}
