namespace UniversityLibrary.Core;

// Accept the display function that will receive simulated text messages.
public sealed class SmsNotifier(Action<string> display) : INotifiable
{
    // Present the same circulation event in the shorter SMS format.
    public void SendNotification(string message) => display($"SMS | {message}");
}
