namespace UniversityLibrary.Core;

// The base class encapsulates shared state. Each concrete type supplies its own description.
// Abstraction: a catalogue entry always has an ID and title, but its description
// needs a concrete item type. GetDetails() requires each subclass to provide one.
public abstract class LibraryItem(long id, string title, string authorOrPublisher, bool isAvailable)
{
    public long Id { get; } = id;
    public string EditVersion { get; init; } = "";
    public string Title { get; } = title;
    public string AuthorOrPublisher { get; } = authorOrPublisher;
    public bool IsOnLoan { get; } = !isAvailable;
    public CopyCondition Condition { get; init; } = CopyCondition.Good;
    public bool IsAvailable => !IsOnLoan && Condition == CopyCondition.Good;
    public long TitleId { get; init; } = id;
    public string Barcode => FormatBarcode(Id);

    // Keep barcode labels identical on a physical copy and a deadline report row.
    public static string FormatBarcode(long copyId) => $"UL-{copyId:D8}";
    public abstract ItemType Type { get; }
    // Require a catalogue description appropriate to each concrete item type.
    public abstract string GetDetails();
    // Show the item ID alongside its title so identical titles can be distinguished.
    public override string ToString() => $"#{Id} Â· {Title}";
}
