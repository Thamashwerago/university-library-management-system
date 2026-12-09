namespace UniversityLibrary.Core;

// Inheritance: Book passes its author to the shared AuthorOrPublisher property.
// Its GetDetails override supplies the wording used when the actual object is a book.
public sealed class Book(long id, string title, string author, bool available = true)
    : LibraryItem(id, title, author, available)
{
    public override ItemType Type => ItemType.Book;
    public override string GetDetails() => $"Book Â· {Title} by {AuthorOrPublisher}";
}
