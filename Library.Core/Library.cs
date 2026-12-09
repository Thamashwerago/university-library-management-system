using System.Net.Mail;

namespace UniversityLibrary.Core;

public sealed class Library
{
    private readonly ILibraryStore store;
    private readonly Func<DateOnly> today;
    public LendingPolicy Policy => store.ReadPolicy() ?? throw new LibraryException("Missing lending policy.");
    public int PickupDays => Policy.PickupDays;
    public int LoanDays => Policy.LoanDays;
    public DateOnly Today => today();
    public DateOnly PreviewDueDate => Today.AddDays(LoanDays);

    // Constructor overloading keeps the normal default and allows a deterministic clock for tests.
    // The one-argument overload delegates to the configurable constructor so both
    // paths use the same validation. Tests can supply a clock to exercise due dates.
    public Library(ILibraryStore store) : this(store, 14) { }
    // Configure the loan period and clock used for checkouts and due-date previews.
    public Library(ILibraryStore store, int loanDays, Func<DateOnly>? clock = null, int pickupDays = 3)
    {
        this.store = store;
        var initial = new LendingPolicy(loanDays, pickupDays);
        store.Write(tx => { tx.SavePolicy(initial, initialize: true); return true; });
        today = clock ?? (() => DateOnly.FromDateTime(DateTime.Today));
    }

    // Existing due dates and assigned deadlines are stored on their records and remain valid.
    public void ChangePolicy(int loanDays, int pickupDays, int? maxActiveLoans = null)
    {
        Write(tx =>
        {
            var policy = new LendingPolicy(loanDays, pickupDays, maxActiveLoans ?? tx.ReadPolicy()!.MaxActiveLoans);
            tx.SavePolicy(policy, initialize: false);
            return true;
        });
    }

    // Preserve loan history by changing the copy state rather than removing its catalogue row.
    public void ChangeCondition(long itemId, CopyCondition condition, string? expectedVersion = null)
    {
        if (!Enum.IsDefined(condition)) throw new LibraryException("Choose a valid copy condition.");
        Write(tx => { tx.SetCondition(itemId, condition, expectedVersion); return true; });
    }

    // Give the calling interface a fresh view of the shared library.
    public LibraryView Read() => store.Read(Today);

    // Fetch the dashboard independently of the full catalogue and loan register.
    public DashboardSummary Dashboard() => store.ReadDashboard(Today);

    // Apply expiry inside the same transaction as the staff operation to avoid stale claims.
    private T Write<T>(Func<ILibraryTransaction,T> operation) => store.Write(tx =>
    {
        tx.PreparePickups(Today, tx.ReadPolicy()!.PickupDays);
        return operation(tx);
    });

    // Process any newly expired pickup before showing its audit history.
    public IReadOnlyList<ReservationActivity> ReservationHistory() => store.ReadActivity(Today);
    // Trim a required field and identify the missing value in a validation message.
    private static string Required(string value, string field) => string.IsNullOrWhiteSpace(value)
        ? throw new FieldValidationException(field, $"{field} is required.") : value.Trim();

    // Registration and contact edits apply the same validation in both interfaces.
    // Keep phone numbers as text to preserve leading zeros and international prefixes.
    private static (string Name, string Email, string Phone) Contact(string name, string email, string phone)
    {
        name = Required(name, "Full name");
        email = Required(email, "Email");
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email || !address.Host.Contains('.'))
            throw new FieldValidationException("Email", "Enter a valid email address.");
        phone = Required(phone, "Phone");
        if (phone.Count(char.IsDigit) is < 5 or > 15 || phone.Any(c => !char.IsDigit(c) && !"+- ().".Contains(c)))
            throw new FieldValidationException("Phone", "Enter a phone number with 5 to 15 digits.");
        return (name, email, phone);
    }

    // Validate a new borrower's contact details and return the ID used for checkout.
    public long AddMember(string name, string email, string phone)
    {
        var c = Contact(name, email, phone);
        return Write(tx => tx.AddMember(c.Name, c.Email, c.Phone));
    }

    // Validate contact changes and retain the ID referenced by the member's loans.
    public void EditMember(long id, string name, string email, string phone, string expectedVersion)
    {
        var c = Contact(name, email, phone);
        Write(tx => { tx.UpdateMember(id, c.Name, c.Email, c.Phone, expectedVersion); return id; });
    }

    // Check the item type, title, and creator before registering the copy.
    public long AddItem(ItemType type, string title, string creator)
    {
        if (!Enum.IsDefined(type)) throw new LibraryException("Choose Book or Journal.");
        return Write(tx => tx.AddItem(type, Required(title, "Title"), Required(creator, "Author / publisher")));
    }

    // Correct catalogue details while preserving the item's identity and loan history.
    public void EditItem(long id, string title, string creator, string expectedVersion) =>
        Write(tx => { tx.UpdateItem(id, Required(title, "Title"), Required(creator, "Author / publisher"), expectedVersion); return id; });

    // Each physical copy gets its own stable ID and derived barcode.
    public long AddCopy(long itemId) => Write(tx =>
    {
        if (tx.FindCopy(itemId) is null) throw new LibraryException("Item not found.");
        var id = tx.AddCopy(itemId);
        tx.AllocateCopy(id);
        return id;
    });

    // A waiting member can join once per title. Staff can cancel an uncollected hold.
    public long Reserve(long memberId, long itemId) => Write(tx =>
    {
        if (tx.FindBorrower(memberId) is null) throw new LibraryException("Member not found.");
        var copy = tx.FindCopy(itemId) ?? throw new LibraryException("Item not found.");
        if (tx.HasFreeCopy(copy.TitleId))
            throw new LibraryException("A copy of this title is available to borrow now.");
        if (tx.HasClaim(memberId,copy.TitleId)) throw new LibraryException("Member already holds or has reserved this title.");
        return tx.Reserve(memberId,copy.TitleId,Today);
    });

    // Cancel by queue entry ID so staff cannot accidentally remove every hold on a copy.
    public void CancelReservation(long id) => Write(tx => { tx.RemoveReservation(id, reassign: true); return id; });

    // Extend from the existing due date once; a waiting member has priority over renewal.
    public void Renew(long loanId, INotifiable notifier)
    {
        var message = Write(tx =>
        {
            var loan = tx.FindLoan(loanId) ?? throw new LibraryException("Loan not found.");
            if (loan.Returned.HasValue) throw new LibraryException("Returned loans cannot be renewed.");
            if (loan.Due < Today) throw new LibraryException("Overdue loans cannot be renewed.");
            if (loan.Renewals > 0) throw new LibraryException("This loan has already been renewed.");
            if (tx.HasWaitingReader(loan.ItemId)) throw new LibraryException("Another member is waiting for this copy.");
            var due = loan.Due.AddDays(tx.ReadPolicy()!.LoanDays);
            tx.Renew(loanId,due);
            return $"Loan #{loanId} renewed for {loan.MemberName}: {loan.Due:yyyy-MM-dd} to {due:yyyy-MM-dd}.";
        });
        notifier.SendNotification(message);
    }

    // Only outstanding overdue loans are eligible, with one simulated reminder per calendar day.
    public void Remind(long loanId, INotifiable notifier)
    {
        var message = Write(tx =>
        {
            var loan = tx.FindLoan(loanId) ?? throw new LibraryException("Loan not found.");
            var date = Today;
            if (loan.Returned.HasValue || loan.Due >= date) throw new LibraryException("Choose an active overdue loan.");
            if (loan.LastReminder >= date) throw new LibraryException("A reminder has already been recorded for this date.");
            tx.MarkReminder(loanId,date);
            return $"Reminder for {loan.MemberName}: {loan.Title} (loan #{loanId}) was due {loan.Due:yyyy-MM-dd}.";
        });
        notifier.SendNotification(message);
    }

    // Check both the member's allowance and the copy's availability before opening a loan.
    public long Borrow(long memberId, long itemId, INotifiable notifier)
    {
        // The write lock covers the checks and both row changes, including across applications.
        var result = Write(tx =>
        {
            var member = tx.FindBorrower(memberId) ?? throw new LibraryException("Member not found.");
            var item = tx.FindCopy(itemId) ?? throw new LibraryException("Item not found.");
            if (!item.Available) throw new LibraryException("This item is unavailable.");
            // A reduced limit applies to new checkouts. Existing loans remain open until returned.
            var policy = tx.ReadPolicy()!;
            if (member.ActiveCount >= policy.MaxActiveLoans)
                throw new LibraryException($"Borrowing limit reached. Maximum active loans per member: {policy.MaxActiveLoans}.");
            var next = tx.PickupFor(itemId);
            if (next.HasValue && next.Value.MemberId != memberId)
                throw new LibraryException($"This copy is reserved for {next.Value.Name}.");
            tx.CompletePickup(memberId, itemId);
            var start = Today;
            var due = start.AddDays(policy.LoanDays);
            var id = tx.OpenLoan(memberId, itemId, start, due);
            return (id, Message: $"Loan #{id}: {member.Name} borrowed {item.Title}. Due {due:yyyy-MM-dd}.");
        });
        // Notify after Write returns. If the transaction fails, staff never see a
        // success message for a checkout that was rolled back.
        notifier.SendNotification(result.Message);
        return result.id;
    }

    // Close the specified checkout and notify staff once the return has been recorded.
    public void Return(long loanId, INotifiable notifier, CopyCondition? condition = null)
    {
        var message = Write(tx =>
        {
            var loan = tx.FindLoan(loanId) ?? throw new LibraryException("Loan not found.");
            // Reject a second return before making the item available. The item may
            // already have been lent to another member under a different loan ID.
            if (loan.Returned.HasValue) throw new LibraryException("This loan has already been returned.");
            var date = Today;
            if (date < loan.Start) throw new LibraryException("Return date precedes borrowing. Check the system date.");
            tx.CloseLoan(loanId, loan.ItemId, date);
            if (condition is CopyCondition observed)
            {
                if (!Enum.IsDefined(observed)) throw new LibraryException("Choose a valid copy condition.");
                tx.SetCondition(loan.ItemId, observed);
            }
            else tx.AllocateCopy(loan.ItemId);
            var message = $"Loan #{loanId}: {loan.MemberName} returned {loan.Title} on {date:yyyy-MM-dd}.";
            if (condition.HasValue) message += $" Condition: {condition.Value}.";
            var next = tx.PickupFor(loan.ItemId);
            return next.HasValue ? $"{message} Pickup notice for {next.Value.Name} (member #{next.Value.MemberId}): set aside {loan.Title}, barcode UL-{loan.ItemId:D8}, collect by {date.AddDays(tx.ReadPolicy()!.PickupDays):yyyy-MM-dd}." : message;
        });
        notifier.SendNotification(message);
    }
}
