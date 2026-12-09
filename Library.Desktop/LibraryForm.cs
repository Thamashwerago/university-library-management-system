using UniversityLibrary.Core;
using UniversityLibrary.Data;
using static UniversityLibrary.Desktop.Controls;

namespace UniversityLibrary.Desktop;

public sealed class LibraryForm : Form
{
    private readonly Library library;
    private LibraryView view = new([], [], []);
    private bool binding;
    private readonly NavigationTabs tabs = new();
    private readonly Label feedback = Caption("Ready");
    private readonly Label[] counts = new Label[4];
    private readonly TextBox memberSearch = new() { Width = 230 };
    private readonly TextBox catalogueSearch = new() { Width = 170 };
    private readonly ComboBox type = Choice(95, "All types", "Book", "Journal");
    private readonly ComboBox availability = Choice(110, "Any", "Available", "On loan");
    private readonly ComboBox borrower = Choice(280), availableItem = Choice(280), activeLoan = Choice(390);
    private long? selectedMemberId, selectedCopyId, selectedLoanId;
    private readonly TextBox barcode = new() { Width = 200 };
    private readonly Button confirmLoan = new() { Text = "Confirm loan", AutoSize = true, Enabled = false };
    private readonly Button recordReturn = new() { Text = "Record return", AutoSize = true, Enabled = false };
    private readonly Button renewLoan = new() { Text = "Renew loan", AutoSize = true, Enabled = false };
    private readonly ComboBox channel = Choice(100, "Email", "SMS");
    private readonly ComboBox historyMember = Choice(220);
    private readonly ComboBox historyStatus = Choice(110, "All statuses", "Active", "Overdue", "Returned");
    private readonly ComboBox queueMember = Choice(210), queueCopy = Choice(240);
    private readonly ComboBox reminderChannel = Choice(100, "Email", "SMS");
    private readonly DataGridView queue = Grid("ID", "Barcode", "Item", "Member", "Requested", "Queue status", "Pickup by");
    private readonly ComboBox returnCondition = Choice(160, "Keep condition", "Good", "Damaged", "Missing", "UnderRepair", "Withdrawn");
    private readonly DateTimePicker reportFrom = new() { Format = DateTimePickerFormat.Short, Width = 125, Value = DateTime.Today.AddDays(-30) };
    private readonly DateTimePicker reportTo = new() { Format = DateTimePickerFormat.Short, Width = 125 };
    private readonly DataGridView borrowRanking = Grid("Title ID","Title","Checkouts");
    private readonly DataGridView queueRanking = Grid("Title ID","Title","Waiting members");
    private readonly NumericUpDown loanPeriod = new() { Minimum = 1, Maximum = 36500 };
    private readonly NumericUpDown pickupPeriod = new() { Minimum = 1, Maximum = 365 };
    private readonly NumericUpDown maxActiveLoans = new() { Minimum = 1, Maximum = int.MaxValue };
    private readonly DataGridView deadlines = Grid("Deadline", "Action", "Member", "Title", "Barcode");
    private readonly Label memberSummary = Caption("");
    private readonly DataGridView activity = Grid("Date", "Request ID", "Event", "Member", "Title", "Barcode", "Pickup by");
    private readonly Label preview = Caption("");
    private readonly DataGridView members = Grid("ID", "Full name", "Email", "Phone", "Active loans");
    private readonly DataGridView catalogue = Grid("ID", "Type", "Title", "Author / publisher", "Availability", "Barcode", "Title stock");
    private readonly DataGridView current = LoanGrid(), past = LoanGrid(), history = LoanGrid();

    // Create the application pages, connect refresh events, and populate them from the supplied library.
    public LibraryForm(Library library)
    {
        this.library = library;
        Text = "University Library Management System";
        Font = new Font("Segoe UI", 10);
        ForeColor = ControlsPalette.Ink;
        BackColor = ControlsPalette.Canvas;
        Size = new Size(1120, 770);
        MinimumSize = new Size(680, 620);
        StartPosition = FormStartPosition.CenterScreen;
        var header = Bar(new Label {
            Text = this.Text, AutoSize = true, ForeColor = Color.White,
            Font = new Font(Font.FontFamily, 19, FontStyle.Bold), Padding = new Padding(12, 5, 0, 5)
        });
        header.BackColor = ControlsPalette.Navigation;
        header.Margin = Padding.Empty;
        StyleButton(confirmLoan, primary: true);
        StyleButton(recordReturn, primary: true);
        StyleButton(renewLoan);
        AddPage("Dashboard", Dashboard(), BindDashboard);
        AddLibraryPage("Members", MembersPage(), BindMembers);
        AddLibraryPage("Catalogue", CataloguePage(), BindCatalogue);
        AddLibraryPage("Borrow and Return", CirculationPage(), BindCirculation);
        AddLibraryPage("Loan History", HistoryPage(), BindHistoryPage);
        AddLibraryPage("Reservations", ReservationsPage(), BindQueue);
        AddPage("Reservation History", activity, BindActivity);
        AddLibraryPage("Reports", ReportsPage(), BindReports);
        AddPage("Settings", SettingsPage(), BindSettings);
        AddPage("Database", DatabasePage(), () => { });
        var status = Bar(Button("Refresh", RefreshSafely), feedback);
        status.Padding = new Padding(12, 3, 12, 3);
        Controls.Add(StackRows((header, 0), (tabs, 100), (status, 0)));
        tabs.SelectedIndexChanged += (_, _) => RefreshSafely();
        // Returning from the console may mean another session has changed a loan.
        // Reload on activation so the dashboard and checkout choices reflect that change.
        Activated += (_, _) => RefreshSafely();
        RefreshData();
        var displayedDay = library.Today;
        var midnightCheck = new System.Windows.Forms.Timer { Interval = 60_000 };
        midnightCheck.Tick += (_, _) =>
        {
            if (displayedDay == library.Today) return;
            displayedDay = library.Today;
            RefreshSafely();
        };
        midnightCheck.Start();
        Disposed += (_, _) => midnightCheck.Dispose();
    }

    // Fit the measured menu on the launch monitor before the window becomes visible.
    protected override void OnLoad(EventArgs e)
    {
        var area = Screen.FromControl(this).WorkingArea;
        int extra = Math.Max(0, tabs.RequiredRowWidth - tabs.ClientSize.Width);
        Width = Math.Min(area.Width, Width + extra);
        Left = area.Left + (area.Width - Width) / 2;
        base.OnLoad(e);
    }

    // Use the same loan columns for current checkouts, member history, and the full register.
    private static DataGridView LoanGrid() => Grid("ID", "Member", "Item", "Borrowed", "Due", "Returned", "Status", "Renewals", "Last reminder");
    // Only pages that browse the library need the full domain graph for their interactive filters.
    private void AddLibraryPage(string title, Control content, Action bind) => AddPage(title, content, () =>
    {
        view = library.Read();
        bind();
    });

    // Place the supplied content in a labelled tab in the main window.
    private void AddPage(string title, Control content, Action bind)
    {
        var page = new Panel { AccessibleName = title, Padding = new Padding(12, 6, 12, 10), BackColor = ControlsPalette.Canvas, Tag = bind };
        var heading = Caption(title);
        heading.Font = new Font(Font.FontFamily, 16, FontStyle.Bold);
        page.Controls.Add(StackRows((heading, 0), (content, 100)));
        tabs.AddPage(title, page);
    }

    // Create the four count displays that BindDashboard fills from the current snapshot.
    private Control Dashboard()
    {
        var cards = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Margin = Padding.Empty };
        string[] captions = ["Members", "Available items", "Active loans", "Overdue loans"];
        Color[] surfaces = [Color.FromArgb(230, 238, 247), Color.FromArgb(220, 241, 231),
            Color.FromArgb(235, 231, 248), Color.FromArgb(251, 235, 216)];
        for (int i = 0; i < captions.Length; i++)
        {
            counts[i] = Caption("0");
            counts[i].Font = new Font(Font.FontFamily, 28, FontStyle.Bold);
            // Keep the count below its caption and let the card grow with the font or number.
            var card = new FlowLayoutPanel {
                MinimumSize = new Size(158, 104), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false, Padding = new Padding(10), Margin = new Padding(0, 3, 10, 5),
                BackColor = surfaces[i], FlowDirection = FlowDirection.TopDown
            };
            card.Controls.Add(Caption(captions[i]));
            card.Controls.Add(counts[i]);
            cards.Controls.Add(card);
        }
        cards.AutoSize = true;
        cards.ClientSizeChanged += (_, _) => ResizeDashboardCards(cards);
        return StackRows((cards,0), (Caption("Loans due in the next 7 days · Pickups expiring today"),0), (deadlines,100));
    }

    // Share the available width across four cards, switching to pairs on compact windows.
    private void ResizeDashboardCards(FlowLayoutPanel cards)
    {
        int width = cards.ClientSize.Width;
        if (width <= 0) return;
        int gap = cards.Controls[0].Margin.Horizontal;
        int columns = width >= 4 * (LogicalToDeviceUnits(158) + gap) ? 4 : 2;
        foreach (Control card in cards.Controls)
        {
            card.MinimumSize = new Size(Math.Max(0, width / columns - gap), card.MinimumSize.Height);
        }
    }

    // Connect the member search and selection to the list, current loans, and borrowing history.
    private Control MembersPage()
    {
        var toolbar = Bar();
        Field(toolbar, "Search members", memberSearch);
        toolbar.Controls.Add(Button("Add member", () => EditMember(null)));
        toolbar.Controls.Add(Button("Edit selected", () => Guard(() => EditMember(Selected<Member>(members)))));
        memberSearch.TextChanged += (_, _) => BindMembers();
        members.SelectionChanged += (_, _) => { if (!binding) BindMemberLoans(); };
        return StackRows((toolbar, 0), (members, 36), (Caption("Current loans"), 0), (current, 32),
            (Caption("Borrowing history"), 0), (past, 32));
    }

    // Connect the search and filters to the catalogue and offer add and edit actions.
    private Control CataloguePage()
    {
        var filters = Bar();
        Field(filters, "Title, creator or barcode", catalogueSearch);
        Field(filters, "Type", type);
        Field(filters, "Availability", availability);
        catalogueSearch.TextChanged += (_, _) => BindCatalogue();
        type.SelectedIndexChanged += (_, _) => BindCatalogue();
        availability.SelectedIndexChanged += (_, _) => BindCatalogue();
        return StackRows((filters, 0), (Bar(Button("Add item", () => EditItem(null)),
            Button("Set condition", () => Guard(EditCondition)),
            Button("Register another copy", () => Guard(() =>
            {
                var id = library.AddCopy(Selected<LibraryItem>(catalogue).Id);
                Notify($"Added copy #{id}, barcode UL-{id:D8}.");
                RefreshData();
            })), Button("Edit selected", () => Guard(() => EditItem(Selected<LibraryItem>(catalogue))))), 0), (catalogue, 100));
    }

    // Connect the borrow and return buttons to the selected records and notification channel.
    private Control CirculationPage()
    {
        var scan = Bar();
        // Align the first input on each row to the widest caption in this form.
        int labelWidth = TextRenderer.MeasureText("Notification format", Font).Width;
        Field(scan, "Copy barcode", barcode, labelWidth);
        scan.Controls.Add(Button("Look up barcode", () => Guard(ScanCopy)));
        barcode.TextChanged += (_, _) => SelectCirculation(null, null);
        barcode.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            Guard(ScanCopy);
        };
        Field(scan, "Notification format", channel);
        var people = Bar();
        Field(people, "Member", borrower, labelWidth);
        borrower.SelectionChangeCommitted += (_, _) =>
        {
            selectedMemberId = (borrower.SelectedItem as Member)?.MemberId;
            BindBorrowableCopies();
            UpdateActions();
        };
        var items = Bar();
        Field(items, "Available item", availableItem, labelWidth);
        var returns = Bar();
        Field(returns, "Active loan", activeLoan, labelWidth);
        // The available-item list and due date help staff choose a loan. On confirmation,
        // pass stable IDs to Core, which checks the latest state inside the transaction.
        availableItem.SelectionChangeCommitted += (_, _) => SelectCirculation(availableItem.SelectedItem as LibraryItem, null);
        activeLoan.SelectionChangeCommitted += (_, _) => SelectCirculation(null, activeLoan.SelectedItem as Loan);
        confirmLoan.Click += (_, _) => Guard(() =>
        {
            var member = selectedMemberId ?? throw new LibraryException("Select a member.");
            var copy = selectedCopyId ?? throw new LibraryException("Select an available item.");
            library.Borrow(member, copy, Notifier());
            FinishCirculation();
        });
        recordReturn.Click += (_, _) => Guard(() =>
        {
            var loan = selectedLoanId ?? throw new LibraryException("Select an active loan.");
            var observed = returnCondition.SelectedIndex == 0 ? (CopyCondition?)null : Enum.Parse<CopyCondition>(returnCondition.Text);
            library.Return(loan, Notifier(), observed);
            FinishCirculation();
        });
        renewLoan.Click += (_, _) => Guard(() =>
        {
            var loan = selectedLoanId ?? throw new LibraryException("Select an active loan.");
            library.Renew(loan, Notifier());
            FinishCirculation();
        });
        Field(returns, "Return condition", returnCondition);
        var borrow = CirculationSection("Borrow an item", ControlsPalette.Accent,
            people, memberSummary, items, Bar(preview, confirmLoan));
        var manage = CirculationSection("Return or renew a loan", ControlsPalette.Navigation,
            returns, Bar(recordReturn, renewLoan));
        var content = StackRows((scan, 0), (borrow, 0), (manage, 0));
        content.AutoSize = true;
        content.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        content.Dock = DockStyle.Top;
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        viewport.Controls.Add(content);
        return viewport;
    }

    // Keep each circulation action with its inputs under a distinct, accessible heading.
    private TableLayoutPanel CirculationSection(string title, Color accent, params Control[] fields)
    {
        var heading = Caption(title);
        heading.Dock = DockStyle.Fill;
        heading.Margin = Padding.Empty;
        heading.BackColor = accent;
        heading.ForeColor = Color.White;
        heading.Padding = new Padding(10, 5, 10, 5);
        heading.Font = new Font(Font, FontStyle.Bold);
        var section = StackRows([(heading, 0), ..fields.Select(field => (field, 0f))]);
        section.AccessibleName = title;
        section.AutoSize = true;
        section.BackColor = Color.White;
        section.Margin = new Padding(0, 4, 0, 6);
        foreach (var field in fields)
            field.Margin = new Padding(10, field.Margin.Top, 10, field.Margin.Bottom);
        return section;
    }

    // Typing or scanning identifies the copy and borrower; a separate click records the change.
    private void ScanCopy()
    {
        SelectCirculation(null, null);
        RefreshData();
        var copy = view.ByBarcode(barcode.Text);
        var loan = view.Loans.SingleOrDefault(l => l.LibraryItem.Id == copy.Id && l.ReturnDate == null);
        SelectCirculation(loan == null && view.CanBorrow(copy, selectedMemberId) ? copy : null, loan);
        Notify(loan == null ? $"{copy.Barcode} · {copy.Title} · {view.AvailabilityOf(copy)}" :
            $"{copy.Barcode} · {copy.Title} · {loan.Member} · Due {loan.DueDate:yyyy-MM-dd}");
    }

    // Clearing the selection prevents a second click from processing the next record.
    private void FinishCirculation()
    {
        barcode.Clear();
        returnCondition.SelectedIndex = 0;
        selectedMemberId = null;
        borrower.SelectedIndex = -1;
        SelectCirculation(null, null);
        RefreshData();
        barcode.Focus();
    }

    // Track deliberate selections independently of focus or automatic changes in a dropdown.
    private void SelectCirculation(LibraryItem? copy, Loan? loan)
    {
        selectedCopyId = copy?.Id;
        selectedLoanId = loan?.LoanId;
        availableItem.SelectedIndex = copy == null ? -1 : availableItem.Items.IndexOf(copy);
        activeLoan.SelectedIndex = loan == null ? -1 : activeLoan.Items.IndexOf(loan);
        UpdateActions();
    }

    // Enable only actions supported by explicitly chosen records.
    private void UpdateActions()
    {
        confirmLoan.Enabled = borrower.SelectedItem is Member m && m.MemberId == selectedMemberId
            && availableItem.SelectedItem is LibraryItem i && i.Id == selectedCopyId;
        recordReturn.Enabled = renewLoan.Enabled = activeLoan.SelectedItem is Loan l && l.LoanId == selectedLoanId;
    }

    // Build the member and status selectors used to filter the loan register.
    private Control HistoryPage()
    {
        var bar = Bar();
        Field(bar, "Member", historyMember);
        Field(bar, "Loan status", historyStatus);
        historyMember.SelectedIndexChanged += (_, _) => { if (!binding) BindHistory(); };
        historyStatus.SelectedIndexChanged += (_, _) => BindHistory();
        var actions = Bar();
        Field(actions, "Reminder format", reminderChannel);
        actions.Controls.Add(Button("Remind selected overdue loan", () => Guard(() =>
        {
            INotifiable notifier = reminderChannel.SelectedIndex == 1 ? new SmsNotifier(Notify) : new EmailNotifier(Notify);
            library.Remind(Selected<Loan>(history).LoanId, notifier);
            RefreshData();
        })));
        actions.Controls.Add(Button("Export filtered CSV", () => Guard(ExportHistory)));
        return StackRows((bar, 0), (actions, 0), (history, 100));
    }

    // Staff reserve a title and can release a queue entry if pickup is declined.
    private Control ReservationsPage()
    {
        var bar = Bar();
        Field(bar, "Member", queueMember);
        Field(bar, "Title to reserve", queueCopy);
        var actions = Bar(Button("Reserve title", () => Guard(() =>
        {
            var member = queueMember.SelectedItem as Member ?? throw new LibraryException("Select a member.");
            var copy = queueCopy.SelectedItem as LibraryItem ?? throw new LibraryException("Select a title to reserve.");
            var id = library.Reserve(member.MemberId, copy.Id);
            Notify($"Reservation #{id} recorded.");
            RefreshData();
        })), Button("Cancel selected reservation", () => Guard(() =>
        {
            library.CancelReservation(Selected<Reservation>(queue).Id);
            Notify("Reservation cancelled.");
            RefreshData();
        })));
        return StackRows((bar, 0), (actions, 0), (queue, 100));
    }

    // Each assigned reader sees the physical barcode to collect; unassigned readers remain in FIFO order.
    private void BindQueue()
    {
        Choices(queueMember, view.Members, m => m.MemberId);
        Choices(queueCopy, view.ReservableTitles(), i => i.Id);
        queue.Rows.Clear();
        foreach (var r in view.Reservations)
        {
            var index = queue.Rows.Add(r.Id, r.Pickup?.Barcode ?? "—", r.TitleItem.Title, r.Member, r.Requested.ToString("yyyy-MM-dd"),
                r.Pickup != null ? "Ready for pickup" : "Waiting", r.Deadline?.ToString("yyyy-MM-dd") ?? "—");
            queue.Rows[index].Tag = r;
        }
    }

    // Show persisted reservation events, including requests that have left the active queue.
    private void BindActivity()
    {
        activity.Rows.Clear();
        foreach (var row in library.ReservationHistory())
            activity.Rows.Add(row.Date.ToString("yyyy-MM-dd"),row.ReservationId,row.Action,row.Member,row.Title,
                row.Barcode ?? "—",row.Deadline?.ToString("yyyy-MM-dd") ?? "—");
    }

    // Store the observed condition against the physical barcode, not every copy of the title.
    private void EditCondition()
    {
        var copy = Selected<LibraryItem>(catalogue);
        using var dialog = new Editor($"Condition: {copy.Barcode} · {copy.Title}");
        var options = Choice(180, Enum.GetNames<CopyCondition>());
        options.SelectedItem = copy.Condition.ToString();
        dialog.AddField("Copy condition", options);
        if (dialog.Save(this, () => library.ChangeCondition(copy.Id, Enum.Parse<CopyCondition>(options.Text),copy.EditVersion), () =>
        {
            copy = library.Read().Items.FirstOrDefault(i => i.Id == copy.Id) ?? throw new LibraryException("Copy no longer exists.");
            options.SelectedItem = copy.Condition.ToString();
        }))
        {
            Notify($"Condition saved for {copy.Barcode}.");
            RefreshData();
        }
    }

    // Rank titles by checkouts during the selected period and by current unassigned demand.
    private Control ReportsPage()
    {
        var bar = Bar();
        Field(bar, "From", reportFrom);
        Field(bar, "Through", reportTo);
        bar.Controls.Add(Button("Run report", RefreshSafely));
        return StackRows((bar,0),(Caption("Most borrowed in period"),0),(borrowRanking,50),
            (Caption("Longest waiting lists today"),0),(queueRanking,50));
    }

    // The date range applies only to checkouts, not to readers currently waiting for a copy.
    private void BindReports()
    {
        borrowRanking.Rows.Clear();
        queueRanking.Rows.Clear();
        foreach (var r in view.LongestQueues()) queueRanking.Rows.Add(r.Title.TitleId, r.Title.Title, r.Count);
        foreach (var r in view.MostBorrowed(DateOnly.FromDateTime(reportFrom.Value),DateOnly.FromDateTime(reportTo.Value)))
            borrowRanking.Rows.Add(r.Title.TitleId, r.Title.Title, r.Count);
    }

    // Save both periods in SQLite so all clients use the same policy for future transactions.
    private Control SettingsPage()
    {
        var fields = new TableLayoutPanel {
            ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = Padding.Empty
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        (string Label, NumericUpDown Input)[] settings = [
            ("Loan period (days)", loanPeriod), ("Pickup window (days)", pickupPeriod),
            ("Maximum active loans per member", maxActiveLoans)
        ];
        for (int row = 0; row < settings.Length; row++)
        {
            var (label, input) = settings[row];
            input.AccessibleName = label;
            input.Anchor = AnchorStyles.Left;
            input.Margin = new Padding(0, 5, 0, 5);
            fields.Controls.Add(Caption(label), 0, row);
            fields.Controls.Add(input, 1, row);
        }
        fields.Controls.Add(Button("Save policy", () => Guard(() =>
        {
            library.ChangePolicy((int)loanPeriod.Value,(int)pickupPeriod.Value,(int)maxActiveLoans.Value);
            Notify("Shared lending policy saved.");
        })), 1, settings.Length);
        return StackRows((fields,0),(new Panel(),100));
    }

    // Read again on activation so staff can see settings changed in the console.
    private void BindSettings()
    {
        var policy = library.Policy;
        loanPeriod.Value = policy.LoanDays;
        pickupPeriod.Value = policy.PickupDays;
        maxActiveLoans.Value = policy.MaxActiveLoans;
    }

    // Offer a consistent snapshot and an explicitly confirmed replacement of the live records.
    private Control DatabasePage() => StackRows((Caption(LibraryDatabase.PathName),0),
        (Bar(Button("Create backup", () => Guard(CreateBackup)), Button("Restore backup", () => Guard(RestoreBackup))),0),
        (new Panel(),100));

    // Choose a new file; the shared backup operation validates it before publishing it.
    private void CreateBackup()
    {
        using var dialog = new SaveFileDialog { Filter = "SQLite backup (*.db)|*.db", DefaultExt = "db",
            FileName = $"library-{library.Today:yyyy-MM-dd}.db", Title = "Create a new database backup" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LibraryBackup.Create(LibraryDatabase.PathName, dialog.FileName);
        Notify("Backup created and validated.");
    }

    // Identify the source before replacing records and clear selections that belong to the old data.
    private void RestoreBackup()
    {
        using var dialog = new OpenFileDialog { Filter = "SQLite backup|*.db;*.sqlite", Title = "Select library backup" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (MessageBox.Show(this, $"Replace all current library records with the contents of {dialog.FileName}?",
            "Restore database", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        LibraryBackup.Restore(LibraryDatabase.PathName, dialog.FileName);
        selectedMemberId = null;
        barcode.Clear();
        SelectCirculation(null, null);
        RefreshData();
        Notify("Backup restored.");
    }

    // Export the displayed rows in their current order, including an empty filtered result.
    private void ExportHistory()
    {
        var rows = history.Rows.Cast<DataGridViewRow>().Select(r => (Loan)r.Tag!).ToList();
        using var dialog = new SaveFileDialog { Filter = "CSV reports (*.csv)|*.csv", DefaultExt = "csv",
            FileName = "loan-report.csv", Title = "Export to a new CSV file" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LoanReport.Export(dialog.FileName, rows, library.Today);
        Notify($"Exported {rows.Count} loans.");
    }

    // Open a blank registration or populate the editor from the selected member.
    private void EditMember(Member? member)
    {
        using var dialog = new Editor(member == null ? "Add member" : "Edit member");
        var name = dialog.Input("Full name", member?.FullName ?? "");
        var email = dialog.Input("Email", member?.Email ?? "");
        var phone = dialog.Input("Phone", member?.PhoneNumber ?? "");
        if (dialog.Save(this, () =>
        {
            if (member == null) library.AddMember(name.Text, email.Text, phone.Text);
            else library.EditMember(member.MemberId, name.Text, email.Text, phone.Text, member.EditVersion);
        }, member == null ? null : () =>
        {
            member = library.Read().Members.FirstOrDefault(m => m.MemberId == member!.MemberId)
                ?? throw new LibraryException("Member no longer exists.");
            name.Text = member.FullName;
            email.Text = member.Email;
            phone.Text = member.PhoneNumber;
        })) { Notify("Member saved."); RefreshSafely(); }
    }

    // Open a catalogue editor and keep the item's type fixed when editing an existing copy.
    private void EditItem(LibraryItem? item)
    {
        using var dialog = new Editor(item == null ? "Add catalogue item" : "Edit catalogue item");
        var kind = Choice(150, "Book", "Journal");
        kind.SelectedIndex = item?.Type == ItemType.Journal ? 1 : 0;
        kind.Enabled = item == null;
        dialog.AddField("Type", kind);
        var title = dialog.Input("Title", item?.Title ?? "");
        var creator = dialog.Input("Author / publisher", item?.AuthorOrPublisher ?? "");
        if (dialog.Save(this, () =>
        {
            if (item == null) library.AddItem((ItemType)kind.SelectedIndex, title.Text, creator.Text);
            else library.EditItem(item.Id, title.Text, creator.Text, item.EditVersion);
        }, item == null ? null : () =>
        {
            item = library.Read().Items.FirstOrDefault(i => i.Id == item!.Id)
                ?? throw new LibraryException("Copy no longer exists.");
            title.Text = item.Title;
            creator.Text = item.AuthorOrPublisher;
        })) { Notify("Catalogue item saved."); RefreshSafely(); }
    }

    // Show the saved operation's confirmation in the form's status area.
    private void Notify(string message)
    {
        feedback.ForeColor = Color.FromArgb(23, 83, 67);
        feedback.Text = message;
    }
    // Choose the simulated delivery channel and direct its output to the form.
    private INotifiable Notifier() => channel.SelectedIndex == 1 ? new SmsNotifier(Notify) : new EmailNotifier(Notify);
    // Show a library error in the status area so staff can correct their selection and retry.
    private void Guard(Action action)
    {
        try { action(); }
        catch (LibraryException ex) { feedback.ForeColor = Color.Firebrick; feedback.Text = ex.Message; }
    }
    // Run a refresh through the same error handling used for staff actions.
    private void RefreshSafely() => Guard(RefreshData);
    // Hidden pages read the current snapshot when selected. Suppress selection callbacks
    // while rebuilding the visible page so partially populated controls do not trigger extra work.
    private void RefreshData()
    {
        if (binding) return;
        binding = true;
        try
        {
            // A native control can dispatch a tab change while it is being populated.
            // Finish the current pass before loading the newly visible page.
            while (tabs.SelectedTab is { Tag: Action bind } page)
            {
                bind();
                if (tabs.SelectedTab == page) break;
            }
        }
        finally { binding = false; }
    }

    // Count dashboard totals directly without ordering or displaying the historical loans.
    private void BindDashboard()
    {
        var summary = library.Dashboard();
        deadlines.Rows.Clear();
        foreach (var row in summary.Deadlines)
            deadlines.Rows.Add(row.Date.ToString("yyyy-MM-dd"), row.Kind, row.MemberLabel, row.Title, row.Barcode);
        counts[0].Text = summary.Members.ToString();
        counts[1].Text = summary.Available.ToString();
        counts[2].Text = summary.Active.ToString();
        counts[3].Text = summary.Overdue.ToString();
    }

    // Populate checkout and return choices only when the circulation tab is visible.
    private void BindCirculation()
    {
        Choices(borrower, view.Members, m => m.MemberId, autoSelect: false);
        if (selectedMemberId == null) borrower.SelectedIndex = -1;
        BindBorrowableCopies();
        Choices(activeLoan, view.History(null, LoanStatus.Active, library.Today), l => l.LoanId, autoSelect: false);
        if ((activeLoan.SelectedItem as Loan)?.LoanId != selectedLoanId) activeLoan.SelectedIndex = -1;
        UpdateActions();
        preview.Text = $"Due date: {library.PreviewDueDate:yyyy-MM-dd}";
    }

    // Include copies held for the selected member as well as unrestricted copies.
    private void BindBorrowableCopies()
    {
        memberSummary.Text = selectedMemberId is long id && view.Members.Any(m => m.MemberId == id)
            ? view.CheckoutSummary(id, library.Today) : "";
        Choices(availableItem, view.Items.Where(i => view.CanBorrow(i, selectedMemberId)), i => i.Id, autoSelect: false);
        if ((availableItem.SelectedItem as LibraryItem)?.Id != selectedCopyId) availableItem.SelectedIndex = -1;
    }

    // Restore the member filter before drawing the visible history table.
    private void BindHistoryPage()
    {
        Choices(historyMember, view.Members, m => m.MemberId, "All members");
        BindHistory();
    }

    // Repopulate a selector and restore its previous choice by ID when still available.
    private static void Choices<T>(ComboBox box, IEnumerable<T> values, Func<T, long> key, string? all = null, bool autoSelect = true) where T : class
    {
        // A fresh database read creates new objects. Preserve the staff selection using
        // its database key, which is stable even if the displayed name or title changed.
        long? previous = box.SelectedItem is T selected ? key(selected) : null;
        // Reset the list as a whole. Removing by index during activation can leave
        // the native dropdown and its accessibility entries temporarily out of sync.
        box.Items.Clear();
        if (all != null) box.Items.Add(all);
        int selectedIndex = autoSelect && all != null ? 0 : -1;
        foreach (var value in values)
        {
            int i = box.Items.Add(value);
            if (key(value) == previous) selectedIndex = i;
        }
        box.SelectedIndex = selectedIndex < 0 && autoSelect && box.Items.Count > 0 ? 0 : selectedIndex;
    }

    // Retrieve the domain object attached to the current row or prompt for a selection.
    private static T Selected<T>(DataGridView grid) where T : class =>
        grid.CurrentRow?.Tag as T ?? throw new LibraryException("Select a row first.");

    // Rebuild the filtered member list and restore the selected borrower when possible.
    private void BindMembers()
    {
        var previous = (members.CurrentRow?.Tag as Member)?.MemberId;
        members.Rows.Clear();
        foreach (var m in view.FindMembers(memberSearch.Text))
        {
            var row = members.Rows[members.Rows.Add(m.MemberId, m.FullName, m.Email, m.PhoneNumber, m.BorrowedItems.Count)];
            row.Tag = m;
            if (m.MemberId == previous) members.CurrentCell = row.Cells[0];
        }
        BindMemberLoans();
    }

    // Show the selected borrower's outstanding loans alongside their complete history.
    private void BindMemberLoans()
    {
        var id = (members.CurrentRow?.Tag as Member)?.MemberId;
        FillLoans(current, id == null ? [] : view.History(id, LoanStatus.Active, library.Today));
        FillLoans(past, id == null ? [] : view.History(id));
    }

    // Translate the filter selections into a catalogue query and display each matching copy.
    private void BindCatalogue()
    {
        var previous = (catalogue.CurrentRow?.Tag as LibraryItem)?.Id;
        catalogue.Rows.Clear();
        ItemType? kind = type.SelectedIndex switch { 1 => ItemType.Book, 2 => ItemType.Journal, _ => null };
        bool? available = availability.SelectedIndex switch { 1 => true, 2 => false, _ => null };
        foreach (var i in view.Catalogue(catalogueSearch.Text, kind, available))
        {
            var row = catalogue.Rows[catalogue.Rows.Add(i.Id, i.Type, i.Title, i.AuthorOrPublisher, view.AvailabilityOf(i), i.Barcode, view.CopyCounts[i.TitleId])];
            row.Tag = i;
            if (i.Id == previous) catalogue.CurrentCell = row.Cells[0];
        }
    }

    // Apply the selected member and optional status to the loan history table.
    private void BindHistory()
    {
        var member = (historyMember.SelectedItem as Member)?.MemberId;
        FillLoans(history, Enum.TryParse<LoanStatus>(historyStatus.Text, out var status)
            ? view.History(member, status, library.Today) : view.History(member));
    }

    // Render dates and status consistently in each loan table, including loans awaiting return.
    private void FillLoans(DataGridView grid, IEnumerable<Loan> loans)
    {
        grid.Rows.Clear();
        foreach (var loan in loans)
        {
            var index = grid.Rows.Add(loan.LoanId, loan.Member, loan.LibraryItem, loan.BorrowDate.ToString("yyyy-MM-dd"),
                loan.DueDate.ToString("yyyy-MM-dd"), loan.ReturnDate?.ToString("yyyy-MM-dd") ?? "—", loan.StatusOn(library.Today),
                loan.Renewals, loan.LastReminder?.ToString("yyyy-MM-dd") ?? "—");
            grid.Rows[index].Tag = loan;
        }
    }
}
