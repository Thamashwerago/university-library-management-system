using UniversityLibrary.Core;
using UniversityLibrary.Data;

try
{
    var library = LibraryDatabase.Open();
    Console.WriteLine($"University Library Management System  |  {LibraryDatabase.PathName}");
    while (true)
    {
        //Menu
        Console.WriteLine("""

            1  Add member       2  Register book     3  Register journal
            4  Borrow item      5  Return by loan ID
            6  List members     7  List catalogue    8  List loans
            9  Available items  10 Overdue loans     11 Member history
            12 Renew loan       13 Register copy     14 Reserve title
            15 Reservation queue 16 Cancel reservation 17 Send overdue reminder
            18 Export loan report (CSV)   19 Look up barcode
            20 Reservation history   21 Back up database   22 Restore backup
            23 Set copy condition    24 Return with condition    25 Collection reports
            26 Lending policy        27 Edit member       28 Edit catalogue entry
            29 Upcoming deadlines
            0  Exit
            """);
        Console.Write("Choose an operation: ");
        var choice = Console.ReadLine()?.Trim();
        if (choice is null or "0") break;
        try
        {
            //using switch case to select menu choice
            switch (choice)
            {
                //Add member
                case "1":
                    MemberForm(library);
                    break;
                //Register book or journal
                case "2":
                case "3":
                    ItemForm(library, choice == "2" ? ItemType.Book : ItemType.Journal);
                    break;
                //Borrow item
                case "4":
                    var choices = library.Read();
                    ShowMembers(choices.Members);
                    var borrower = Id("Member ID");
                    Console.WriteLine(choices.CheckoutSummary(borrower, library.Today));
                    ShowItems(choices.Items.Where(i => choices.CanBorrow(i, borrower)), choices);
                    library.Borrow(borrower, Id("Item ID"), Channel());
                    break;
                // Return by loan ID
                case "5":
                    ShowLoans(library.Read().History(null, LoanStatus.Active, library.Today), library.Today);
                    library.Return(Id("Loan ID"), Channel());
                    break;
                // List members
                case "6": ShowMembers(library.Read().Members); 
                    break;
                // List catalogue
                case "7":
                    var catalogue = library.Read();
                    ShowItems(catalogue.Items, catalogue);
                    break;
                // List loans
                case "8": ShowLoans(library.Read().History(), library.Today);
                    break;
                // List available items
                case "9": ShowItems(library.Read().Catalogue(available: true));
                    break;
                // List overdue loans
                case "10": ShowLoans(library.Read().History(null, LoanStatus.Overdue, library.Today), library.Today);
                    break;
                // Show a member's history and their current loans
                case "11":
                    var view = library.Read();
                    ShowMembers(view.Members);
                    long id = Id("Member ID");
                    if (!view.Members.Any(m => m.MemberId == id)) throw new LibraryException("Member not found.");
                    ShowLoans(view.History(id), library.Today);
                    break;
                // Renew a loan and show the new due date
                case "12":
                    ShowLoans(library.Read().History(null, LoanStatus.Active, library.Today), library.Today);
                    library.Renew(Id("Loan ID"), Channel());
                    break;
                // Register a new copy of an existing title and show its barcode
                case "13":
                    ShowItems(library.Read().Items);
                    var copy = library.AddCopy(Id("Existing copy ID"));
                    Console.WriteLine($"Added copy #{copy}, barcode UL-{copy:D8}.");
                    break;
                // Reserve a title and show the member's position in the queue
                case "14":
                    var reservations = library.Read();
                    ShowMembers(reservations.Members);
                    ShowItems(reservations.ReservableTitles());
                    Console.WriteLine($"Reservation #{library.Reserve(Id("Member ID"), Id("Title ID"))} recorded.");
                    break;
                // Show the current queue of reservations, including any assigned pickups
                case "15": ShowQueue(library.Read());
                    break;
                // Cancel a reservation and show the updated queue
                case "16":
                    ShowQueue(library.Read());
                    library.CancelReservation(Id("Reservation ID"));
                    Console.WriteLine("Reservation cancelled.");
                    break;
                // Send an overdue reminder to the member and record the date sent
                case "17":
                    ShowLoans(library.Read().History(null, LoanStatus.Overdue, library.Today), library.Today);
                    library.Remind(Id("Loan ID"), Channel());
                    break;
                // Export a CSV file of loans filtered by member and status
                case "18": ExportReport(library);
                    break;
                // Scan a barcode and show the copy's details, its loan if any, and the member who borrowed it
                case "19": ScanCopy(library);
                    break;
                // Show the history of reservations and their pickup deadlines
                case "20":
                    Show(library.ReservationHistory().Select(a =>
                        $"{a.Date:yyyy-MM-dd} | Reservation #{a.ReservationId} | {a.Action} | {a.Member} | {a.Title} | {a.Barcode} | Pickup by {a.Deadline:yyyy-MM-dd}"));
                    break;
                // Create a backup of the database and validate it can be opened
                case "21":
                    LibraryBackup.Create(LibraryDatabase.PathName, Ask("New backup file (.db or .sqlite)"));
                    Console.WriteLine("Backup created and validated.");
                    break;
                // Restore a backup and confirm the staff member wants to replace all current records
                case "22":
                    var backup = Ask("Backup file to restore");
                    if (Ask("Replace all current library records? Type RESTORE to confirm") == "RESTORE")
                    {
                        LibraryBackup.Restore(LibraryDatabase.PathName, backup);
                        Console.WriteLine("Backup restored.");
                    }
                    break;
                // Set a copy's condition and show the updated details
                case "23":
                    var copyId = Id("Copy ID");
                    while (true)
                    {
                        var currentCopy = library.Read().Items.FirstOrDefault(i => i.Id == copyId) ?? throw new LibraryException("Copy not found.");
                        Console.WriteLine($"{currentCopy.Barcode} | {currentCopy.Title} | {currentCopy.Condition}");
                        try { library.ChangeCondition(copyId, ReadCondition(), currentCopy.EditVersion); }
                        catch (EditConflictException ex) { if (Reload(ex)) continue; break; }
                        Console.WriteLine("Copy condition saved.");
                        break;
                    }
                    break;
                // Return a copy and record its condition, even if it is damaged or missing
                case "24":
                    var loanId = Id("Loan ID");
                    var condition = ReadCondition();
                    library.Return(loanId, Channel(), condition);
                    break;
                // Count new checkouts within a date range and list the longest waiting lists today
                case "25": CollectionReports(library);
                    break;
                // Show the current shared lending policy and allow staff to change it
                case "26":
                    var policy = library.Policy;
                    Console.WriteLine($"Shared policy: {policy.LoanDays} loan days, {policy.PickupDays} pickup days. Maximum active loans per member: {policy.MaxActiveLoans}.");
                    if (Ask("Change policy? (y/N)").Equals("y", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!int.TryParse(Ask("Loan days"), out var days) || !int.TryParse(Ask("Pickup days"), out var pickup))
                            throw new LibraryException("Enter both periods in whole days.");
                        if (!int.TryParse(Ask("Maximum active loans per member"), out var maximum))
                            throw new LibraryException("Enter a positive whole number for the borrowing limit.");
                        library.ChangePolicy(days,pickup,maximum);
                        Console.WriteLine("Shared policy saved.");
                    }
                    break;
                // Edit a member's contact information and show the updated details
                case "27": MemberForm(library, Id("Member ID"));
                    break;
                // Edit a title's details and show the updated catalogue entry
                case "28": ItemForm(library, ItemType.Book, Id("Copy ID"));
                    break;
                // Show all upcoming deadlines for loans and pickups in the next week
                case "29":
                    Show(library.Dashboard().Deadlines.Select(r =>
                        $"{r.Date:yyyy-MM-dd} | {r.Kind} | {r.MemberLabel} | {r.Title} | {r.Barcode}"));
                    break;
                default: Console.WriteLine("Choose a menu number from 0 to 29."); break;
            }
        }
        // Catch inside the loop so a rejected checkout ends only the current operation.
        catch (LibraryException ex) { Console.WriteLine($"Error: {ex.Message}"); }
        catch (EndOfStreamException) { break; }
    }
}
catch (Exception ex) when (ex is LibraryException or IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine($"Could not open library: {ex.Message}");
    Environment.ExitCode = 1;
}

// Keep the entire draft while prompting again for an invalid field. A blank edit retains its shown value.
static void InputForm(Dictionary<string,string> draft, Action save)
{
    foreach (var label in draft.Keys.ToArray())
    {
        var previous = draft[label];
        var input = Ask(previous.Length == 0 ? label : $"{label} [{previous}]");
        draft[label] = input.Length == 0 ? previous : input;
    }
    while (true)
    {
        try { save(); return; }
        catch (FieldValidationException ex)
        {
            Console.WriteLine(ex.Message);
            draft[ex.Field] = Ask(ex.Field);
        }
    }
}

// A reload deliberately starts a fresh draft from the latest snapshot instead of resubmitting stale fields.
static void MemberForm(Library library, long? id = null)
{
    while (true)
    {
        var m = id == null ? null : library.Read().Members.FirstOrDefault(m => m.MemberId == id)
            ?? throw new LibraryException("Member not found.");
        var draft = new Dictionary<string,string> { ["Full name"] = m?.FullName ?? "", ["Email"] = m?.Email ?? "", ["Phone"] = m?.PhoneNumber ?? "" };
        try
        {
            InputForm(draft, () =>
            {
                if (m == null) Console.WriteLine($"Added member #{library.AddMember(draft["Full name"],draft["Email"],draft["Phone"])}.");
                else { library.EditMember(m.MemberId,draft["Full name"],draft["Email"],draft["Phone"],m.EditVersion); Console.WriteLine("Member saved."); }
            });
            return;
        }
        catch (EditConflictException ex) { if (!Reload(ex)) return; }
    }
}

// Edits to a title apply across copies; use the version that staff saw before entering changes.
static void ItemForm(Library library, ItemType type, long? id = null)
{
    while (true)
    {
        var item = id == null ? null : library.Read().Items.FirstOrDefault(i => i.Id == id)
            ?? throw new LibraryException("Copy not found.");
        var draft = new Dictionary<string,string> { ["Title"] = item?.Title ?? "", ["Author / publisher"] = item?.AuthorOrPublisher ?? "" };
        try
        {
            InputForm(draft, () =>
            {
                if (item == null) Console.WriteLine($"Registered item #{library.AddItem(type,draft["Title"],draft["Author / publisher"])}.");
                else { library.EditItem(item.Id,draft["Title"],draft["Author / publisher"],item.EditVersion); Console.WriteLine("Catalogue entry saved."); }
            });
            return;
        }
        catch (EditConflictException ex) { if (!Reload(ex)) return; }
    }
}

// Staff decide whether to discard their stale draft and inspect the current values.
static bool Reload(EditConflictException error)
{
    Console.WriteLine(error.Message);
    return Ask("Reload latest values? (y/N)").Equals("y",StringComparison.OrdinalIgnoreCase);
}

// Read a single prompt and signal end-of-input if the staff session has closed.
static string Ask(string label)
{
    Console.Write($"{label}: ");
    return Console.ReadLine()?.Trim() ?? throw new EndOfStreamException();
}
// Accept a positive whole-number ID before looking up a member, item, or loan.
static long Id(string label) => long.TryParse(Ask(label), out long id) && id > 0 ? id :
    throw new LibraryException($"Enter a positive whole number for {label}.");
// Choose the delivery format at the UI boundary. Both implementations receive
// Console.WriteLine as their display function and satisfy the same interface.
static INotifiable Channel() => Ask("Notification (1 Email, 2 SMS)") switch
{
    "1" => new EmailNotifier(Console.WriteLine),
    "2" => new SmsNotifier(Console.WriteLine),
    _ => throw new LibraryException("Choose 1 for Email or 2 for SMS.")
};

// Print a result sequence once and give staff explicit feedback when it is empty.
static void Show(IEnumerable<string> rows)
{
    bool any = false;
    foreach (var row in rows) { Console.WriteLine(row); any = true; }
    if (!any) Console.WriteLine("No matching records.");
}
// List each member's contact information and number of outstanding loans.
static void ShowMembers(IEnumerable<Member> members) =>
    Show(members.Select(m => $"{m} | {m.Email} | {m.PhoneNumber} | {m.BorrowedItems.Count} on loan"));
// Runtime polymorphism: i has the declared type LibraryItem. Calling GetDetails()
// runs the override for the particular Book or Journal that SQLite reconstructed.
static void ShowItems(IEnumerable<LibraryItem> items, LibraryView? view = null) =>
    Show(items.Select(i => $"#{i.Id} | {i.GetDetails()} | {(view?.AvailabilityOf(i) ?? (i.Condition != CopyCondition.Good ? i.Condition.ToString() : i.IsOnLoan ? "On loan" : "Available"))} | {i.Barcode}" +
        (view == null ? "" : $" | {view.CopyCounts[i.TitleId]}")));
// Display the borrowing dates and calculate each loan's status for the supplied day.
static void ShowLoans(IEnumerable<Loan> loans, DateOnly today) =>
    Show(loans.Select(l => $"{l} | Borrowed {l.BorrowDate:yyyy-MM-dd} | Due {l.DueDate:yyyy-MM-dd} | " +
        $"{l.StatusOn(today)} {l.ReturnDate:yyyy-MM-dd} | Renewals: {l.Renewals} | Last reminder: {l.LastReminder:yyyy-MM-dd}"));

// List queue entries in arrival order with the member and physical copy they belong to.
static void ShowQueue(LibraryView view) =>
    Show(view.Reservations.Select(r => $"#{r.Id} | {r.Member} | {r.TitleItem.Title} | {r.Pickup?.Barcode ?? "Waiting"} | {r.Requested:yyyy-MM-dd} | Pickup by {r.Deadline:yyyy-MM-dd}"));

// Read a scanner as keyboard input. Staff see the exact copy before explicitly confirming a return.
static void ScanCopy(Library library)
{
    var view = library.Read();
    var copy = view.ByBarcode(Ask("Copy barcode"));
    Console.WriteLine($"{copy.Barcode} | {copy.Title} | {view.AvailabilityOf(copy)}");
    var loan = view.Loans.SingleOrDefault(l => l.LibraryItem.Id == copy.Id && l.ReturnDate == null);
    if (loan == null) return;
    ShowLoans([loan], library.Today);
    if (Ask("Record return? (y/N)").Equals("y", StringComparison.OrdinalIgnoreCase))
        library.Return(loan.LoanId, Channel());
}

// Use the same condition names as the desktop catalogue and the shared domain.
static CopyCondition ReadCondition() =>
    Enum.TryParse<CopyCondition>(Ask("Condition (Good, Damaged, Missing, UnderRepair, Withdrawn)"), true, out var value)
    && Enum.IsDefined(value) ? value : throw new LibraryException("Choose a listed copy condition.");

// Count new checkouts within the date range; the queue ranking describes current unmet demand.
static void CollectionReports(Library library)
{
    var view = library.Read();
    if (!DateOnly.TryParseExact(Ask("Start date (yyyy-MM-dd)"), "yyyy-MM-dd", out var start) ||
        !DateOnly.TryParseExact(Ask("End date (yyyy-MM-dd)"), "yyyy-MM-dd", out var end))
        throw new LibraryException("Enter dates in yyyy-MM-dd format.");
    var borrowed = view.MostBorrowed(start,end);
    Console.WriteLine("Most borrowed in period");
    Show(borrowed.Select(r => $"Title #{r.Title.TitleId} | {r.Title.Title} | {r.Count} checkouts"));
    Console.WriteLine("Longest waiting lists today");
    Show(view.LongestQueues().Select(r => $"Title #{r.Title.TitleId} | {r.Title.Title} | {r.Count} waiting"));
}

// Apply the same member and status filters as the desktop history page before exporting.
static void ExportReport(Library library)
{
    var view = library.Read();
    var text = Ask("Member ID (blank for all)");
    long? member = null;
    if (text.Length > 0)
    {
        if (!long.TryParse(text, out var id) || !view.Members.Any(m => m.MemberId == id))
            throw new LibraryException("Member not found.");
        member = id;
    }
    var today = library.Today;
    var filter = Ask("Status (all, active, overdue, returned)").ToLowerInvariant();
    var loans = filter switch
    {
        "all" or "" => view.History(member),
        "active" => view.History(member, LoanStatus.Active, today),
        "overdue" => view.History(member, LoanStatus.Overdue, today),
        "returned" => view.History(member, LoanStatus.Returned, today),
        _ => throw new LibraryException("Choose all, active, overdue, or returned.")
    };
    LoanReport.Export(Ask("New CSV file path"), loans, today);
    Console.WriteLine("Loan report exported.");
}
