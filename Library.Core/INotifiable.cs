namespace UniversityLibrary.Core;

// Interface polymorphism: Library calls SendNotification through this contract.
// The chosen implementation formats the message, and the display delegate sends
// it to the console or the form. Both channels simulate delivery.
public interface INotifiable
{
    // Deliver a circulation message through the channel selected by staff.
    void SendNotification(string message);
}
