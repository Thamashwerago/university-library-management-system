namespace UniversityLibrary.Core;

// Represent a registered borrower using a stable ID and their contact details.
public sealed record Member(long MemberId, string FullName, string Email, string PhoneNumber)
{
    // Encapsulation: only Member can modify the backing list. LibraryView uses the
    // internal method below to reconstruct current checkouts. Other assemblies can
    // inspect BorrowedItems, while changes to loans go through Library.
    public string EditVersion { get; init; } = "";
    private readonly List<LibraryItem> borrowed = [];
    public IReadOnlyList<LibraryItem> BorrowedItems => borrowed.AsReadOnly();
    // Rebuild this member's current borrowing list from an outstanding loan.
    internal void AttachActiveItem(LibraryItem item) => borrowed.Add(item);
    // Include the member ID so staff can distinguish borrowers who share a name.
    public override string ToString() => $"#{MemberId} Â· {FullName}";
}
