namespace UniversityLibrary.Core;

// A stale edit must be reviewed against the latest stored values before it can be resubmitted.
public sealed class EditConflictException() : LibraryException("This record changed since it was opened. Reload the latest values to continue.");
