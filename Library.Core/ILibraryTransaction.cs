namespace UniversityLibrary.Core;

public interface ILibraryTransaction
{
    // Read or initialize the two periods within the same write transaction as circulation.
    LendingPolicy? ReadPolicy();
    // Save both settings together; initialization keeps an existing staff choice.
    void SavePolicy(LendingPolicy policy, bool initialize);
    // Apply a condition and reassign any affected pickup without changing its request ID.
    void SetCondition(long itemId, CopyCondition condition, string? expectedVersion = null);
    // Set the calendar policy and release holds past their inclusive pickup deadline.
    void PreparePickups(DateOnly today, int pickupDays);
    // Look up the borrower and count only outstanding loans while holding the write lock.
    (string Name, long ActiveCount)? FindBorrower(long memberId);
    // Look up the selected copy, including availability as of this transaction.
    (string Title, bool Available, long TitleId)? FindCopy(long itemId);
    // Read the checkout and display names needed to validate and acknowledge a return.
    LoanDetails? FindLoan(long loanId);
    // Copy the catalogue description and assign a new physical ID.
    long AddCopy(long itemId);
    // Assign a newly available copy to the oldest waiting reader.
    void AllocateCopy(long itemId);
    // Check for a shelf copy that has no pickup assignment.
    bool HasFreeCopy(long titleId);
    // Check for readers still awaiting any copy of this title.
    bool HasWaitingReader(long itemId);
    // Find the pickup assignment for this physical copy.
    (long Id, long MemberId, string Name)? PickupFor(long itemId);
    // Check whether the borrower already holds or has queued for this copy.
    bool HasClaim(long memberId, long itemId);
    // Append a request to the copy's FIFO queue.
    long Reserve(long memberId, long itemId, DateOnly requested);
    // Remove a fulfilled or cancelled queue entry by ID.
    void RemoveReservation(long id, bool reassign);
    // Save the new due date and increase the renewal count.
    void Renew(long loanId, DateOnly due);
    // Record the latest simulated reminder date for this checkout.
    void MarkReminder(long loanId, DateOnly date);
    // Fulfil this member's title request even if they collect a different unrestricted copy.
    void CompletePickup(long memberId, long itemId);
    // Insert a registration and return the assigned member ID.
    long AddMember(string name, string email, string phone);
    // Apply corrected contact details to the member identified by ID.
    void UpdateMember(long id, string name, string email, string phone, string expectedVersion);
    // Register one lendable copy and return its catalogue ID.
    long AddItem(ItemType type, string title, string creator);
    // Revise the selected copy's title and author or publisher.
    void UpdateItem(long id, string title, string creator, string expectedVersion);
    // Create an outstanding loan and mark the copy unavailable in this transaction.
    long OpenLoan(long memberId, long itemId, DateOnly start, DateOnly due);
    // Record the return date and make the borrowed copy available again.
    void CloseLoan(long loanId, long itemId, DateOnly returned);
}
