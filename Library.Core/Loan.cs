namespace UniversityLibrary.Core;

// Each loan links one member to one catalogue item. A second checkout of the
// same item creates a separate LoanId, so each borrowing period has its own dates.
public sealed record Loan(long LoanId, Member Member, LibraryItem LibraryItem,
    DateOnly BorrowDate, DateOnly DueDate, DateOnly? ReturnDate, int Renewals = 0, DateOnly? LastReminder = null)
{
    // An item can be returned throughout the due date without being overdue.
    public LoanStatus StatusOn(DateOnly today) => ReturnDate.HasValue ? LoanStatus.Returned :
        DueDate < today ? LoanStatus.Overdue : LoanStatus.Active;
    // Identify a checkout by its loan ID, item title, and borrower in selection lists.
    public override string ToString() => $"#{LoanId} Â· {LibraryItem.Title} Â· {Member.FullName}";
}
