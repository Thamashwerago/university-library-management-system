namespace UniversityLibrary.Core;

// Each row captures the names and barcode at the time of a reservation event.
public sealed record ReservationActivity(long ReservationId, DateOnly Date, string Action,
    string Member, string Title, string? Barcode, DateOnly? Deadline);
