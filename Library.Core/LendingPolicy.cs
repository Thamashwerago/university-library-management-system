namespace UniversityLibrary.Core;

// Validate the complete shared policy before it is saved.
public sealed record LendingPolicy
{
    public int LoanDays { get; }
    public int PickupDays { get; }
    public const int DefaultMaxActiveLoans = 3;
    public int MaxActiveLoans { get; }

    // These limits also keep date arithmetic within a practical circulation window.
    public LendingPolicy(int loanDays, int pickupDays, int maxActiveLoans = DefaultMaxActiveLoans)
    {
        if (loanDays is < 1 or > 36500) throw new LibraryException("Loan period must be 1 to 36500 days.");
        if (pickupDays is < 1 or > 365) throw new LibraryException("Pickup period must be 1 to 365 days.");
        LoanDays = loanDays;
        PickupDays = pickupDays;
        if (maxActiveLoans < 1) throw new LibraryException("Maximum active loans must be a positive whole number.");
        MaxActiveLoans = maxActiveLoans;
    }
}
