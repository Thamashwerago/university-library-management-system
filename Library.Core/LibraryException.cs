namespace UniversityLibrary.Core;

// LibraryException gives both interfaces a common way to report a rejected operation.
// For example, a fourth checkout reaches the same catch block as a duplicate return.
public class LibraryException(string message) : Exception(message);
