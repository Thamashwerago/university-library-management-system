namespace UniversityLibrary.Core;

// Construct a journal using the publisher as the catalogue entry's creator.
public sealed class Journal(long id, string title, string publisher, bool available = true)
    : LibraryItem(id, title, publisher, available)
{
    public override ItemType Type => ItemType.Journal;
    // Identify the journal and credit its publisher in the catalogue listing.
    public override string GetDetails() => $"Journal Â· {Title}, published by {AuthorOrPublisher}";
}
