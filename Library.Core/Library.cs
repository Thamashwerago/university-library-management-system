using System.Net.Mail;

namespace UniversityLibrary.Core;

// Dependency inversion: Core owns these contracts. Data supplies the SQLite implementation.
public interface ILibraryStore
{
    LibraryView Read();
    T Write<T>(Func<ILibraryTransaction, T> operation);
}

public interface ILibraryTransaction
{
    LibraryView Read();
    long AddMember(string name, string email, string phone);
    void UpdateMember(long id, string name, string email, string phone);
    long AddItem(ItemType type, string title, string creator);
    void UpdateItem(long id, string title, string creator);
    long OpenLoan(long memberId, long itemId, DateOnly start, DateOnly due);
    void CloseLoan(long loanId, long itemId, DateOnly returned);
}

public sealed class Library
{
    private readonly ILibraryStore store;
    private readonly Func<DateOnly> today;
    public int LoanDays { get; }
    public DateOnly Today => today();
    public DateOnly PreviewDueDate => Today.AddDays(LoanDays);

    // Constructor overloading keeps the normal default and allows a deterministic clock for tests.
    public Library(ILibraryStore store) : this(store, 14) { }
    public Library(ILibraryStore store, int loanDays, Func<DateOnly>? clock = null)
    {
        if (loanDays is < 1 or > 36500) throw new LibraryException("Loan period must be 1 to 36500 days.");
        this.store = store;
        LoanDays = loanDays;
        today = clock ?? (() => DateOnly.FromDateTime(DateTime.Today));
    }

    public LibraryView Read() => store.Read();
    private static string Required(string value, string field) => string.IsNullOrWhiteSpace(value)
        ? throw new LibraryException($"Enter {field}.") : value.Trim();

    private static (string Name, string Email, string Phone) Contact(string name, string email, string phone)
    {
        name = Required(name, "a full name");
        email = Required(email, "an email address");
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email || !address.Host.Contains('.'))
            throw new LibraryException("Enter a valid email address.");
        phone = Required(phone, "a phone number");
        if (phone.Count(char.IsDigit) is < 5 or > 15 || phone.Any(c => !char.IsDigit(c) && !"+- ().".Contains(c)))
            throw new LibraryException("Enter a phone number with 5 to 15 digits.");
        return (name, email, phone);
    }

    public long AddMember(string name, string email, string phone)
    {
        var c = Contact(name, email, phone);
        return store.Write(tx => tx.AddMember(c.Name, c.Email, c.Phone));
    }

    public void EditMember(long id, string name, string email, string phone)
    {
        var c = Contact(name, email, phone);
        store.Write(tx => { tx.UpdateMember(id, c.Name, c.Email, c.Phone); return id; });
    }

    public long AddItem(ItemType type, string title, string creator)
    {
        if (!Enum.IsDefined(type)) throw new LibraryException("Choose Book or Journal.");
        return store.Write(tx => tx.AddItem(type, Required(title, "a title"), Required(creator, "an author or publisher")));
    }

    public void EditItem(long id, string title, string creator) =>
        store.Write(tx => { tx.UpdateItem(id, Required(title, "a title"), Required(creator, "an author or publisher")); return id; });

    public long Borrow(long memberId, long itemId, INotifiable notifier)
    {
        // The write lock covers the checks and both row changes, including across applications.
        var result = store.Write(tx =>
        {
            var view = tx.Read();
            var member = view.Members.FirstOrDefault(m => m.MemberId == memberId) ?? throw new LibraryException("Member not found.");
            var item = view.Items.FirstOrDefault(i => i.Id == itemId) ?? throw new LibraryException("Item not found.");
            if (!item.IsAvailable) throw new LibraryException("This item is unavailable.");
            if (member.BorrowedItems.Count >= 3) throw new LibraryException("A member may have only three active loans.");
            var start = Today;
            var due = start.AddDays(LoanDays);
            var id = tx.OpenLoan(memberId, itemId, start, due);
            return (id, Message: $"Loan #{id}: {member.FullName} borrowed {item.Title}. Due {due:yyyy-MM-dd}.");
        });
        notifier.SendNotification(result.Message);
        return result.id;
    }

    public void Return(long loanId, INotifiable notifier)
    {
        var message = store.Write(tx =>
        {
            var loan = tx.Read().Loans.FirstOrDefault(l => l.LoanId == loanId) ?? throw new LibraryException("Loan not found.");
            if (loan.ReturnDate.HasValue) throw new LibraryException("This loan has already been returned.");
            var date = Today;
            if (date < loan.BorrowDate) throw new LibraryException("Return date precedes borrowing. Check the system date.");
            tx.CloseLoan(loanId, loan.LibraryItem.Id, date);
            return $"Loan #{loanId}: {loan.Member.FullName} returned {loan.LibraryItem.Title} on {date:yyyy-MM-dd}.";
        });
        notifier.SendNotification(message);
    }
}
