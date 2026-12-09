namespace UniversityLibrary.Core;

// Accept the display function that will receive simulated email messages.
public sealed class EmailNotifier(Action<string> display) : INotifiable
{
    // Present the circulation notice with the library's email heading.
    public void SendNotification(string message) => display($"[Email] Library circulation â€” {message}");
}
