namespace UniversityLibrary.Core;

// A targeted circulation lookup supplies the facts needed under the SQLite write lock.
public sealed record LoanDetails(long ItemId, string Title, string MemberName, DateOnly Start,
    DateOnly? Returned, DateOnly Due, int Renewals, DateOnly? LastReminder);
