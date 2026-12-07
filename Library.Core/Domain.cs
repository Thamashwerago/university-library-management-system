namespace UniversityLibrary.Core;

public sealed class LibraryException(string message) : Exception(message);

public enum ItemType { Book, Journal }
public enum LoanStatus { Active, Overdue, Returned }

// The base class encapsulates shared state. Each concrete type supplies its own description.
public abstract class LibraryItem(long id, string title, string authorOrPublisher, bool isAvailable)
{
    public long Id { get; } = id;
    public string Title { get; } = title;
    public string AuthorOrPublisher { get; } = authorOrPublisher;
    public bool IsAvailable { get; } = isAvailable;
    public abstract ItemType Type { get; }
    public abstract string GetDetails();
    public override string ToString() => $"#{Id} · {Title}";
}

public sealed class Book(long id, string title, string author, bool available = true)
    : LibraryItem(id, title, author, available)
{
    public override ItemType Type => ItemType.Book;
    public override string GetDetails() => $"Book · {Title} by {AuthorOrPublisher}";
}

public sealed class Journal(long id, string title, string publisher, bool available = true)
    : LibraryItem(id, title, publisher, available)
{
    public override ItemType Type => ItemType.Journal;
    public override string GetDetails() => $"Journal · {Title}, published by {AuthorOrPublisher}";
}

public sealed record Member(long MemberId, string FullName, string Email, string PhoneNumber)
{
    private readonly List<LibraryItem> borrowed = [];
    public IReadOnlyList<LibraryItem> BorrowedItems => borrowed.AsReadOnly();
    internal void AttachActiveItem(LibraryItem item) => borrowed.Add(item);
    public override string ToString() => $"#{MemberId} · {FullName}";
}

public sealed record Loan(long LoanId, Member Member, LibraryItem LibraryItem,
    DateOnly BorrowDate, DateOnly DueDate, DateOnly? ReturnDate)
{
    // An item can be returned throughout the due date without being overdue.
    public LoanStatus StatusOn(DateOnly today) => ReturnDate.HasValue ? LoanStatus.Returned :
        DueDate < today ? LoanStatus.Overdue : LoanStatus.Active;
    public override string ToString() => $"#{LoanId} · {LibraryItem.Title} · {Member.FullName}";
}

public interface INotifiable { void SendNotification(string message); }
public sealed class EmailNotifier(Action<string> display) : INotifiable
{
    public void SendNotification(string message) => display($"[Email] Library circulation — {message}");
}
public sealed class SmsNotifier(Action<string> display) : INotifiable
{
    public void SendNotification(string message) => display($"SMS | {message}");
}
