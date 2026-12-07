namespace UniversityLibrary.Core;

// A view represents one consistent read of the database, shared by all query screens.
public sealed class LibraryView
{
    public IReadOnlyList<Member> Members { get; }
    public IReadOnlyList<LibraryItem> Items { get; }
    public IReadOnlyList<Loan> Loans { get; }

    public LibraryView(List<Member> members, List<LibraryItem> items, List<Loan> loans)
    {
        Members = members.AsReadOnly();
        Items = items.AsReadOnly();
        Loans = loans.AsReadOnly();
        foreach (var loan in loans.Where(l => l.ReturnDate is null))
            loan.Member.AttachActiveItem(loan.LibraryItem);
    }

    private static bool Matches(string value, string term) =>
        value.Contains(term.Trim(), StringComparison.OrdinalIgnoreCase);

    public IEnumerable<Member> FindMembers(string term) => Members.Where(m =>
        Matches(m.FullName, term) || Matches(m.Email, term) || Matches(m.PhoneNumber, term));

    public IEnumerable<LibraryItem> Catalogue(string term = "", ItemType? type = null, bool? available = null) =>
        Items.Where(i => (Matches(i.Title, term) || Matches(i.AuthorOrPublisher, term))
            && (type is null || i.Type == type) && (available is null || i.IsAvailable == available));

    public IEnumerable<Loan> History(long? memberId = null) =>
        Loans.Where(l => memberId is null || l.Member.MemberId == memberId).OrderByDescending(l => l.LoanId);

    // Overloading adds a status filter to the same member-history operation.
    // "Active" includes overdue loans because both are still checked out.
    public IEnumerable<Loan> History(long? memberId, LoanStatus status, DateOnly today) =>
        History(memberId).Where(l => status == LoanStatus.Active ? l.ReturnDate is null : l.StatusOn(today) == status);
}
