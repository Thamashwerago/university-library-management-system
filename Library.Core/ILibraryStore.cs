namespace UniversityLibrary.Core;

// Dependency inversion: Core owns these contracts. Data supplies the SQLite implementation.
public interface ILibraryStore
{
    // Read the current shared policy, or null before the first library open.
    LendingPolicy? ReadPolicy();
    // Load members, items, and loans as one consistent view.
    LibraryView Read(DateOnly? today = null);
    // Load only the counts and upcoming deadlines needed on the dashboard.
    DashboardSummary ReadDashboard(DateOnly today);
    // Read the permanent reservation ledger, newest events first.
    IReadOnlyList<ReservationActivity> ReadActivity(DateOnly? today = null);
    // The callback keeps the rule checks and their writes inside one transaction.
    // T lets the operation return its result after the store has committed it.
    T Write<T>(Func<ILibraryTransaction, T> operation);
}
