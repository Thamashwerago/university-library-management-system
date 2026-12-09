using System.Globalization;
using System.Text;

namespace UniversityLibrary.Core;

public static class LoanReport
{
    // Both clients export exactly the selected rows, using a temporary file so an interrupted
    // export cannot leave a partial report at the destination or overwrite an existing file.
    public static void Export(string destination, IEnumerable<Loan> loans, DateOnly today)
    {
        if (!string.Equals(Path.GetExtension(destination), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new LibraryException("Choose a new file with a .csv extension.");
        string? temporary = null;
        try
        {
            var target = Path.GetFullPath(destination);
            temporary = Path.Combine(Path.GetDirectoryName(target)!, $".{Guid.NewGuid():N}.tmp");
            using (var writer = new StreamWriter(temporary, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("Loan ID,Member ID,Member,Barcode,Item,Borrowed,Due,Returned,Status,Renewals,Last reminder");
                foreach (var l in loans)
                    writer.WriteLine(string.Join(",", l.LoanId, l.Member.MemberId, Cell(l.Member.FullName),
                        l.LibraryItem.Barcode, Cell(l.LibraryItem.Title), Date(l.BorrowDate), Date(l.DueDate),
                        Date(l.ReturnDate), l.StatusOn(today), l.Renewals, Date(l.LastReminder)));
            }
            File.Move(temporary, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new LibraryException($"Could not export CSV: {ex.Message}");
        }
        finally { if (temporary != null && File.Exists(temporary)) File.Delete(temporary); }
    }

    // Use an invariant date representation that sorts correctly in spreadsheets.
    private static string Date(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    // Quote text, preserve punctuation and line breaks, and neutralize spreadsheet formula prefixes.
    private static string Cell(string text)
    {
        var trimmed = text.TrimStart();
        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
