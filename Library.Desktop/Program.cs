using UniversityLibrary.Core;
using UniversityLibrary.Data;

namespace UniversityLibrary.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        try { Application.Run(new LibraryForm(LibraryDatabase.Open())); }
        catch (Exception ex) when (ex is LibraryException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(ex.Message, "Could not open library", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
