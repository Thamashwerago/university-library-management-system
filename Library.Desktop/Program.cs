using UniversityLibrary.Core;
using UniversityLibrary.Data;

namespace UniversityLibrary.Desktop;

internal static class Program
{
    // Start the Windows Forms message loop and report failures opening the shared library.
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        // Create the shared Library at startup and pass it into the form. The event
        // loop dispatches staff actions to handlers that use this same service.
        try { Application.Run(new LibraryForm(LibraryDatabase.Open())); }
        catch (Exception ex) when (ex is LibraryException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(ex.Message, "Could not open library", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
