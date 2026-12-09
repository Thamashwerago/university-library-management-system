# University Library Management System

A C# coursework project for managing members, books, journals, loans, and reservations. Staff can use either the interactive console or the Windows Forms desktop app. Both use the same borrowing rules and SQLite database, so a checkout recorded in one appears in the other.

## Run the apps

**With the local build and database package**, extract `bin/UniversityLibrary-Windows-x64.zip` into a writable folder. Launch `Open-Desktop.cmd` or `Open-Console.cmd` to use the included `library.db`. Both launchers open the same extracted snapshot and save changes there. The archive includes member and circulation records.

**With the standalone Windows x64 build**, open `Library.Desktop.exe` for the graphical interface or `Library.Console.exe` for the numbered menu. Each executable includes its runtime and SQLite dependencies. The publish command below creates these files under `bin/standalone`.

**From source**, use Windows with the .NET 10 SDK or a compatible newer SDK. Run these PowerShell commands from the folder containing `UniversityLibrary.slnx`:

```powershell
dotnet build UniversityLibrary.slnx
dotnet run --project Library.Desktop
```

To open the console alongside the desktop app, run `dotnet run --project Library.Console` in a second terminal in the same folder.

## Try a checkout

1. In the console, choose **1** to add a member and **2** to register a book.
2. In the desktop app, open **Borrow and Return**. Under **Borrow an item**, select the member and book, review the due date, and click **Confirm loan**.
3. In the console, choose **8** to find the loan ID, then **5** to return it.
4. Open **Loan History** in the desktop app and filter by **Returned**. Use **Refresh** if the page was already open.

Staff can also register individual copies with barcodes, renew loans, record copy conditions, manage reservation queues and pickups, send simulated email or SMS notices, export loan history as CSV, and back up or restore the database. The dashboard deadline list shows open loans due today through the next six days and pickups expiring today.

## Database and lending policy

The apps create the database on first launch at `%LOCALAPPDATA%\UniversityLibrary\library.db`. To use a different file, set `UNIVERSITY_LIBRARY_DB` to an absolute path before launching each app. For example, run the following in both PowerShell sessions to share a separate demo database:

```powershell
$env:UNIVERSITY_LIBRARY_DB = Join-Path $env:LOCALAPPDATA 'UniversityLibrary\demo.db'
```

The defaults are **3 active loans per member**, a **14-day loan period**, and a **3-day pickup window**. Change them in desktop **Settings** or console option **26**. Lowering the borrowing limit preserves existing checkouts. A member can borrow again once their active count falls below the limit. Returning an item keeps the completed loan in history.

## Solution structure

| Project | Responsibility |
| --- | --- |
| [Library.Core](Library.Core/) | Domain model, lending policies, circulation operations, notifications, and queries |
| [Library.Data](Library.Data/) | SQLite initialization, migrations, transactions, backup, and restore |
| [Library.Console](Library.Console/) | Interactive staff menu, input validation, and console feedback |
| [Library.Desktop](Library.Desktop/) | Windows Forms pages for circulation, catalogue management, reporting, and settings |

## Publish standalone executables

Run from the repository root. Each output folder contains a self-contained executable that can be copied to a Windows x64 machine. Library records stay in the configured database file.

```powershell
foreach ($app in 'Library.Console', 'Library.Desktop') {
    dotnet publish "$app/$app.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o "bin/standalone/$app"
}
```

## Verification

The [rules checks](verification/Rules/) exercise borrowing limits, concurrent checkout, overdue dates, reservations, and backup recovery. The [Windows workflow check](verification/Check-Workflow.ps1) drives both interfaces against a temporary database. Run it in an interactive Windows session so it can focus the desktop controls.

```powershell
dotnet run --project verification/Rules/Rules.csproj -c Release
dotnet build UniversityLibrary.slnx -c Debug
.\verification\Check-Workflow.ps1
```
