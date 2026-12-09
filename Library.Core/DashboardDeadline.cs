namespace UniversityLibrary.Core;

// The dashboard needs the member label and copy barcode, without the full loan history.
public sealed record DashboardDeadline(DateOnly Date, string Kind, long MemberId, string MemberName, long CopyId, string Title)
{
    public string MemberLabel => $"#{MemberId} · {MemberName}";
    public string Barcode => LibraryItem.FormatBarcode(CopyId);
}
