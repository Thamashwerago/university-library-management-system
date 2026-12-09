namespace UniversityLibrary.Core;

// Reservation IDs determine FIFO order, including requests recorded on the same day.
public sealed record Reservation(long Id, Member Member, LibraryItem TitleItem, DateOnly Requested, LibraryItem? Pickup, DateOnly? Deadline = null);
