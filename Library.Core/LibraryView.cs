namespace UniversityLibrary.Core;

// A view represents one consistent read of the database, shared by all query screens.
public sealed class LibraryView
{
    public IReadOnlyList<Member> Members { get; }
    public IReadOnlyList<LibraryItem> Items { get; }
    public IReadOnlyList<Loan> Loans { get; }
    private readonly int maxActiveLoans;

    public IReadOnlyList<Reservation> Reservations { get; }
    private readonly Dictionary<long, Reservation> assignedPickups;
    public IReadOnlyDictionary<long, string> CopyCounts { get; }

    // Build one read-only view and reconstruct each member's outstanding items from its loans.
    public LibraryView(List<Member> members, List<LibraryItem> items, List<Loan> loans, List<Reservation>? reservations = null,
        int maxActiveLoans = LendingPolicy.DefaultMaxActiveLoans)
    {
        this.maxActiveLoans = maxActiveLoans;
        Reservations = (reservations ?? []).AsReadOnly();
        assignedPickups = Reservations.Where(r => r.Pickup != null).ToDictionary(r => r.Pickup!.Id);
        CopyCounts = items.GroupBy(i => i.TitleId).ToDictionary(g => g.Key,
            g => $"{g.Count(i => CanBorrow(i, null))} of {g.Count()} available");
        Members = members.AsReadOnly();
        Items = items.AsReadOnly();
        Loans = loans.AsReadOnly();
        // Keep every loan in history, but attach only outstanding items to each member.
        // A return therefore frees a borrowing slot on the next read.
        foreach (var loan in loans.Where(l => l.ReturnDate is null))
            loan.Member.AttachActiveItem(loan.LibraryItem);
    }

    // Build a checkout summary from a single snapshot shared by both staff interfaces.
    public string CheckoutSummary(long memberId, DateOnly today)
    {
        var member = Members.FirstOrDefault(m => m.MemberId == memberId) ?? throw new LibraryException("Member not found.");
        var overdue = History(memberId, LoanStatus.Overdue, today).Select(l => $"{l.LibraryItem.Title} (due {l.DueDate:yyyy-MM-dd})");
        var ready = Reservations.Where(r => r.Member.MemberId == memberId && r.Pickup != null)
            .Select(r => $"{r.TitleItem.Title} {r.Pickup!.Barcode} (by {r.Deadline:yyyy-MM-dd})");
        return $"{member.FullName}: {member.BorrowedItems.Count} of {maxActiveLoans} loans used" + Environment.NewLine +
            "Overdue: " + string.Join(", ", overdue.DefaultIfEmpty("None")) + Environment.NewLine +
            "Ready for pickup: " + string.Join(", ", ready.DefaultIfEmpty("None"));
    }

    // Scanner keyboards and manual entry share an exact, case-insensitive barcode lookup.
    public LibraryItem ByBarcode(string barcode) => Items.FirstOrDefault(i =>
        i.Barcode.Equals(barcode.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new LibraryException("Barcode not found.");

    // Only offer titles whose copies are all checked out or assigned to pickups.
    public IEnumerable<LibraryItem> ReservableTitles() => Items.GroupBy(i => i.TitleId)
        .Where(g => !g.Any(i => CanBorrow(i, null))).Select(g => g.First(i => i.Id == g.Key));

    // Ignore case and surrounding search whitespace when comparing a field to the search term.
    private static bool Matches(string value, string term) =>
        value.Contains(term.Trim(), StringComparison.OrdinalIgnoreCase);

    // Match the search against any of the member's name, email, or phone fields.
    public IEnumerable<Member> FindMembers(string term) => Members.Where(m =>
        Matches(m.FullName, term) || Matches(m.Email, term) || Matches(m.PhoneNumber, term));

    // A returned copy with a waiting list can only be collected by its first member.
    public bool CanBorrow(LibraryItem item, long? memberId) => item.IsAvailable &&
        (!assignedPickups.TryGetValue(item.Id, out var next) || next.Member.MemberId == memberId);

    // Staff distinguish a physical return awaiting pickup from an unrestricted copy.
    public string AvailabilityOf(LibraryItem item) => item.Condition != CopyCondition.Good ?
        $"{item.Condition}{(item.IsOnLoan ? " (on loan)" : "")}" : item.IsOnLoan ? "On loan" :
        assignedPickups.ContainsKey(item.Id) ? "Held for pickup" : "Available";

    // LINQ combines the text search with both optional filters. Passing true for
    // available lists items that can be borrowed. A null filter accepts either value.
    public IEnumerable<LibraryItem> Catalogue(string term = "", ItemType? type = null, bool? available = null) =>
        Items.Where(i => (Matches(i.Title, term) || Matches(i.AuthorOrPublisher, term) || Matches(i.Barcode, term))
            && (type is null || i.Type == type) && (available is null || (available.Value ? CanBorrow(i, null) : i.IsOnLoan)));

    // Show active loans due today or in the next six days and assigned pickups expiring today.
    public IEnumerable<(DateOnly Date, string Kind, Member Member, LibraryItem Copy)> UpcomingDeadlines(DateOnly today)
    {
        var loans = Loans.Where(l => l.ReturnDate == null && l.DueDate >= today && l.DueDate <= today.AddDays(6))
            .Select(l => (Date: l.DueDate, Kind: "Loan due", l.Member, Copy: l.LibraryItem));
        var pickups = Reservations.Where(r => r.Pickup != null && r.Deadline == today)
            .Select(r => (Date: today, Kind: "Pickup expires", r.Member, Copy: r.Pickup!));
        return loans.Concat(pickups).OrderBy(r => r.Date).ThenBy(r => r.Member.FullName).ThenBy(r => r.Copy.Id);
    }

    // Rank actual checkouts across all physical copies using inclusive calendar dates.
    public IEnumerable<(LibraryItem Title, int Count)> MostBorrowed(DateOnly from, DateOnly through)
    {
        if (from > through) throw new LibraryException("The start date must be on or before the end date.");
        return RankTitles(Loans.Where(l => l.BorrowDate >= from && l.BorrowDate <= through)
            .Select(l => l.LibraryItem));
    }

    // Current demand excludes readers who already have a barcode ready to collect.
    public IEnumerable<(LibraryItem Title, int Count)> LongestQueues() =>
        RankTitles(Reservations.Where(r => r.Pickup == null).Select(r => r.TitleItem));

    // A title ID keeps editions distinct even if their display names match.
    private static IEnumerable<(LibraryItem Title, int Count)> RankTitles(IEnumerable<LibraryItem> copies) =>
        copies.GroupBy(i => i.TitleId).Select(g => (Title: g.First(), Count: g.Count()))
            .OrderByDescending(r => r.Count).ThenBy(r => r.Title.Title).ThenBy(r => r.Title.TitleId);

    // A null member ID requests the whole register. A selected member's ID limits
    // the results even when two members have the same name.
    public IEnumerable<Loan> History(long? memberId = null) =>
        ForMember(memberId).OrderByDescending(l => l.LoanId);

    // Overloading adds a status filter to the same member-history operation.
    // "Active" includes overdue loans because both are still checked out.
    // The compiler selects this overload when the caller supplies three arguments.
    // It reuses the member filter above before applying the requested status.
    public IEnumerable<Loan> History(long? memberId, LoanStatus status, DateOnly today) =>
        ForMember(memberId).Where(l => status == LoanStatus.Active ? l.ReturnDate is null : l.StatusOn(today) == status)
            .OrderByDescending(l => l.LoanId);

    // Both history overloads narrow the result before sorting it for display.
    private IEnumerable<Loan> ForMember(long? memberId) =>
        memberId.HasValue ? Loans.Where(l => l.Member.MemberId == memberId) : Loans;
}
