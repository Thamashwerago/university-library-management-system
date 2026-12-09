namespace UniversityLibrary.Core;

// Counts and their deadline details are read in the same SQLite transaction.
public sealed record DashboardSummary(long Members, long Available, long Active, long Overdue,
    IReadOnlyList<DashboardDeadline> Deadlines);
