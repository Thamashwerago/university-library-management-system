using UniversityLibrary.Core;
using UniversityLibrary.Data;

try
{
    var library = LibraryDatabase.Open();
    Console.WriteLine($"University Library  |  {LibraryDatabase.PathName}");
    while (true)
    {
        Console.WriteLine("""

            1  Add member       2  Register book     3  Register journal
            4  Borrow item      5  Return by loan ID
            6  List members     7  List catalogue    8  List loans
            9  Available items  10 Overdue loans     11 Member history
            0  Exit
            """);
        Console.Write("Choose an operation: ");
        var choice = Console.ReadLine()?.Trim();
        if (choice is null or "0") break;
        try
        {
            var view = library.Read();
            switch (choice)
            {
                case "1":
                    var memberId = library.AddMember(Ask("Full name"), Ask("Email"), Ask("Phone number"));
                    Console.WriteLine($"Added member #{memberId}.");
                    break;
                case "2":
                case "3":
                    bool book = choice == "2";
                    var itemId = library.AddItem(book ? ItemType.Book : ItemType.Journal, Ask("Title"), Ask(book ? "Author" : "Publisher"));
                    Console.WriteLine($"Registered item #{itemId}.");
                    break;
                case "4":
                    ShowMembers(view.Members);
                    ShowItems(view.Catalogue(available: true));
                    library.Borrow(Id("Member ID"), Id("Item ID"), Channel());
                    break;
                case "5":
                    ShowLoans(view.History(null, LoanStatus.Active, library.Today), library.Today);
                    library.Return(Id("Loan ID"), Channel());
                    break;
                case "6": ShowMembers(view.Members); break;
                case "7": ShowItems(view.Items); break;
                case "8": ShowLoans(view.History(), library.Today); break;
                case "9": ShowItems(view.Catalogue(available: true)); break;
                case "10": ShowLoans(view.History(null, LoanStatus.Overdue, library.Today), library.Today); break;
                case "11":
                    ShowMembers(view.Members);
                    long id = Id("Member ID");
                    if (!view.Members.Any(m => m.MemberId == id)) throw new LibraryException("Member not found.");
                    ShowLoans(view.History(id), library.Today);
                    break;
                default: Console.WriteLine("Choose a menu number from 0 to 11."); break;
            }
        }
        catch (LibraryException ex) { Console.WriteLine($"Error: {ex.Message}"); }
        catch (EndOfStreamException) { break; }
    }
}
catch (Exception ex) when (ex is LibraryException or IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine($"Could not open library: {ex.Message}");
    Environment.ExitCode = 1;
}

static string Ask(string label)
{
    Console.Write($"{label}: ");
    return Console.ReadLine()?.Trim() ?? throw new EndOfStreamException();
}
static long Id(string label) => long.TryParse(Ask(label), out long id) && id > 0 ? id :
    throw new LibraryException($"Enter a positive whole number for {label}.");
static INotifiable Channel() => Ask("Notification (1 Email, 2 SMS)") switch
{
    "1" => new EmailNotifier(Console.WriteLine),
    "2" => new SmsNotifier(Console.WriteLine),
    _ => throw new LibraryException("Choose 1 for Email or 2 for SMS.")
};

static void Show(IEnumerable<string> rows)
{
    bool any = false;
    foreach (var row in rows) { Console.WriteLine(row); any = true; }
    if (!any) Console.WriteLine("No matching records.");
}
static void ShowMembers(IEnumerable<Member> members) =>
    Show(members.Select(m => $"{m} | {m.Email} | {m.PhoneNumber} | {m.BorrowedItems.Count} on loan"));
static void ShowItems(IEnumerable<LibraryItem> items) =>
    Show(items.Select(i => $"#{i.Id} | {i.GetDetails()} | {(i.IsAvailable ? "Available" : "On loan")}"));
static void ShowLoans(IEnumerable<Loan> loans, DateOnly today) =>
    Show(loans.Select(l => $"{l} | Borrowed {l.BorrowDate:yyyy-MM-dd} | Due {l.DueDate:yyyy-MM-dd} | " +
        $"{l.StatusOn(today)} {l.ReturnDate:yyyy-MM-dd}"));
