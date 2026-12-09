namespace UniversityLibrary.Core;

// Both interfaces use the field label to take staff directly to the rejected input.
public sealed class FieldValidationException(string field, string message) : LibraryException(message)
{
    public string Field { get; } = field;
}
