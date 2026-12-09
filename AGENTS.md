# University Library Management System

## Project context

This C# coursework project has a menu-driven console app and a Windows Forms desktop app. Both use the same borrowing rules and SQLite database. Lab Exercise I is the reference for the domain model and OOP concepts.

- Keep domain types and borrowing rules in Library.Core, and SQLite storage and transactions in Library.Data.
- Keep the interactive menu in Library.Console/Program.cs. Both interfaces call the shared library operations.
- Both apps use UNIVERSITY_LIBRARY_DB to override the database path. Use a temporary database for workflow checks.
- The shared policy defaults to three active loans per member and a 14-day loan period. Staff can change the borrowing limit in desktop Settings or console option 26. A lower limit applies to new checkouts and preserves existing loans. Returning a copy closes the loan and preserves its history. Its condition and any assigned reservation determine who can borrow it next.
- Keep classes in separate files. Comment every method and explain business rules and OOP concepts where they occur.

## Desktop decisions

The desktop window and header use the title “University Library Management System”. Keep navigation at the top in one horizontal row. At narrow widths the row scrolls independently. At wide widths the tabs fill the available space. Dashboard cards reflow from four across to pairs, and form labels stay with their inputs when toolbars wrap.

## Verification

Build the Windows Forms app on Windows with the .NET 10 SDK or a compatible newer SDK. The Windows UI and cross-application checks are in verification/Check-Workflow.ps1. The script expects Debug builds of both Library.Console and Library.Desktop. Consult the current code and Git diff for work in progress.

## Report handoff (9 December 2026)

### What staff can do

- The console has 29 numbered operations plus Exit. Use the menu in `Library.Console/Program.cs` for their exact names. The desktop has ten pages: Dashboard, Members, Catalogue, Borrow and Return, Loan History, Reservations, Reservation History, Reports, Settings, and Database.
- Staff can manage contact details, catalogue books and journals, register multiple physical copies of a title, and look up a specific copy by barcode. Edit-version checks detect conflicting member and catalogue updates across sessions.
- Staff can borrow, return, renew, manage copy condition, and review available copies, overdue loans, and a member's history. An outstanding loan becomes overdue the day after its due date. A loan can be renewed once from its existing due date if it is still current and no reader is waiting. Overdue reminders are limited to one per loan per calendar day.
- Reservations queue readers by title and assign an eligible physical copy for pickup. Cancellation or pickup expiry can release a copy for the next waiting reader. Reservation history preserves events after a request leaves the queue.
- The dashboard shows counts, loans due in the next seven days, and pickups expiring today. Collection reports rank titles by checkouts and waiting readers. Loan history can be exported as filtered CSV. Staff can change lending and pickup periods and create or restore database backups.

### Evidence for design and implementation

| Report topic | Source and example |
| --- | --- |
| Inheritance, abstraction and polymorphism | `Library.Core/LibraryItem.cs`, `Book.cs`, and `Journal.cs` define an abstract item and two overrides of `GetDetails()`. Follow `ShowItems` in the console to see the call on different item types. |
| Encapsulation and overloading | `Member.cs` exposes borrowed items through a read-only list. `Library.cs` overloads its constructor. `LibraryView.cs` overloads `History` and uses LINQ for filtering and aggregation. |
| Interfaces and SOLID | `Library` depends on `ILibraryStore` for persistence. `ILibraryTransaction` exposes operations within a write transaction. `INotifiable` allows the same circulation method to use simulated email or SMS, delivered through the calling UI. |
| SQLite and consistency | Read `Library.Data/SqliteLibraryStore.cs` and `Session.cs` for schema creation, migrations, foreign keys, parameterized commands and transactions. The core tables are `members`, `items` (physical copies), and `loans`. Additional tables hold reservations, reservation activity and policy. A partial unique index permits at most one unreturned loan per copy. |
| First run and configuration | `Library.Data/LibraryDatabase.cs` resolves the default Windows file at `%LOCALAPPDATA%\UniversityLibrary\library.db`. The path override must be absolute. A new policy defaults to 14 loan days and 3 pickup days. Existing databases use their saved policy. |

### Test evidence and scope

The rules executable passed on 9 December 2026 against temporary databases. Reproduce with `dotnet run --project verification/Rules/Rules.csproj -c Release`. Its two source files cover date boundaries, notifications, concurrent checkout, conflicting edits, queues, migrations, backup recovery, and CSV output.

The Windows workflow passed after the navigation redesign. It exercised console creation, desktop borrowing, console return, desktop history, and reservation and reporting workflows. A later title-only edit received a successful Release build. To reproduce the current end-to-end workflow from the project root on Windows, run:

```powershell
dotnet build UniversityLibrary.slnx -c Debug
.\verification\Check-Workflow.ps1
```

For the written submission, use the coursework brief for the required sections and the original Lab Exercise I document for assignment wording. Capture screenshots and example record counts from a clearly identified demonstration database. Test fixtures and earlier screenshots describe particular runs.
