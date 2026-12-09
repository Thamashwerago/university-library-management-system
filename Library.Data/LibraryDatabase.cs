using UniversityLibrary.Core;

namespace UniversityLibrary.Data;

public static class LibraryDatabase
{
    // Both entry points resolve the same per-user file. Requiring an absolute override
    // keeps a change of working directory from silently opening a different library.
    public static string PathName
    {
        get
        {
            var path = Environment.GetEnvironmentVariable("UNIVERSITY_LIBRARY_DB");
            if (string.IsNullOrWhiteSpace(path))
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "UniversityLibrary", "library.db");
            if (!Path.IsPathFullyQualified(path))
                throw new LibraryException("UNIVERSITY_LIBRARY_DB must contain an absolute file path.");
            return Path.GetFullPath(path);
        }
    }

    // Resolve the shared database and configured loan period for either application.
    public static Library Open()
    {
        var store = new SqliteLibraryStore(PathName);
        if (store.ReadPolicy() is LendingPolicy saved)
            return new Library(store, saved.LoanDays, pickupDays: saved.PickupDays);
        var days = 14;
        var setting = Environment.GetEnvironmentVariable("UNIVERSITY_LIBRARY_LOAN_DAYS");
        if (setting != null && !int.TryParse(setting, out days))
            throw new LibraryException("UNIVERSITY_LIBRARY_LOAN_DAYS must be a whole number.");
        var pickup = Environment.GetEnvironmentVariable("UNIVERSITY_LIBRARY_PICKUP_DAYS") ?? "3";
        if (!int.TryParse(pickup, out var pickupDays)) throw new LibraryException("Pickup days must be a whole number.");
        return new Library(store, days, pickupDays: pickupDays);
    }
}
