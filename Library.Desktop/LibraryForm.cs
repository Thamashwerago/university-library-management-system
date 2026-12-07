using UniversityLibrary.Core;
using static UniversityLibrary.Desktop.Controls;

namespace UniversityLibrary.Desktop;

public sealed class LibraryForm : Form
{
    private readonly Library library;
    private LibraryView view;
    private bool binding;
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly Label feedback = Caption("Ready");
    private readonly Label[] counts = new Label[4];
    private readonly TextBox memberSearch = new() { Width = 230 };
    private readonly TextBox catalogueSearch = new() { Width = 170 };
    private readonly ComboBox type = Choice(95, "All types", "Book", "Journal");
    private readonly ComboBox availability = Choice(110, "Any", "Available", "On loan");
    private readonly ComboBox borrower = Choice(280), availableItem = Choice(280), activeLoan = Choice(390);
    private readonly ComboBox channel = Choice(100, "Email", "SMS");
    private readonly ComboBox historyMember = Choice(220);
    private readonly ComboBox historyStatus = Choice(110, "All statuses", "Active", "Overdue", "Returned");
    private readonly Label preview = Caption("");
    private readonly DataGridView members = Grid("ID", "Full name", "Email", "Phone", "Active loans");
    private readonly DataGridView catalogue = Grid("ID", "Type", "Title", "Author / publisher", "Availability");
    private readonly DataGridView current = LoanGrid(), past = LoanGrid(), history = LoanGrid();

    public LibraryForm(Library library)
    {
        this.library = library;
        view = library.Read();
        Text = "University Library";
        Font = new Font("Segoe UI", 10);
        Size = new Size(1120, 770);
        MinimumSize = new Size(850, 620);
        StartPosition = FormStartPosition.CenterScreen;
        var header = Bar(new Label {
            Text = "University Library", AutoSize = true, ForeColor = Color.White,
            Font = new Font(Font.FontFamily, 19, FontStyle.Bold), Padding = new Padding(12, 5, 0, 5)
        });
        header.BackColor = Color.FromArgb(22, 69, 68);
        AddPage("Dashboard", Dashboard());
        AddPage("Members", MembersPage());
        AddPage("Catalogue", CataloguePage());
        AddPage("Borrow and Return", CirculationPage());
        AddPage("Loan History", HistoryPage());
        Controls.Add(StackRows((header, 0), (tabs, 100), (Bar(Button("Refresh", RefreshSafely), feedback), 0)));
        tabs.SelectedIndexChanged += (_, _) => RefreshSafely();
        Activated += (_, _) => RefreshSafely();
        BindAll();
    }

    private static DataGridView LoanGrid() => Grid("ID", "Member", "Item", "Borrowed", "Due", "Returned", "Status");
    private void AddPage(string title, Control content)
    {
        var page = new TabPage(title) { Padding = new Padding(12), BackColor = Color.White };
        page.Controls.Add(content);
        tabs.TabPages.Add(page);
    }

    private Control Dashboard()
    {
        var cards = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
        string[] captions = ["Members", "Available items", "Active loans", "Overdue loans"];
        for (int i = 0; i < captions.Length; i++)
        {
            counts[i] = Caption("0");
            counts[i].Font = new Font(Font.FontFamily, 28, FontStyle.Bold);
            var card = new FlowLayoutPanel {
                Width = 182, Height = 118, Padding = new Padding(10), Margin = new Padding(5),
                BackColor = Color.FromArgb(230, 242, 238), FlowDirection = FlowDirection.TopDown
            };
            card.Controls.Add(Caption(captions[i]));
            card.Controls.Add(counts[i]);
            cards.Controls.Add(card);
        }
        return cards;
    }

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

    private Control CataloguePage()
    {
        var filters = Bar();
        Field(filters, "Title or creator", catalogueSearch);
        Field(filters, "Type", type);
        Field(filters, "Availability", availability);
        catalogueSearch.TextChanged += (_, _) => BindCatalogue();
        type.SelectedIndexChanged += (_, _) => BindCatalogue();
        availability.SelectedIndexChanged += (_, _) => BindCatalogue();
        return StackRows((filters, 0), (Bar(Button("Add item", () => EditItem(null)),
            Button("Edit selected", () => Guard(() => EditItem(Selected<LibraryItem>(catalogue))))), 0), (catalogue, 100));
    }

    private Control CirculationPage()
    {
        var notifications = Bar();
        Field(notifications, "Notification format", channel);
        var people = Bar();
        Field(people, "Member", borrower);
        var items = Bar();
        Field(items, "Available item", availableItem);
        var returns = Bar();
        Field(returns, "Active loan", activeLoan);
        var borrow = Button("Confirm loan", () => Guard(() =>
        {
            var member = borrower.SelectedItem as Member ?? throw new LibraryException("Select a member.");
            var item = availableItem.SelectedItem as LibraryItem ?? throw new LibraryException("Select an available item.");
            library.Borrow(member.MemberId, item.Id, Notifier());
            RefreshData();
        }));
        var giveBack = Button("Record return", () => Guard(() =>
        {
            var loan = activeLoan.SelectedItem as Loan ?? throw new LibraryException("Select an active loan.");
            library.Return(loan.LoanId, Notifier());
            RefreshData();
        }));
        return StackRows((notifications, 0), (people, 0), (items, 0), (Bar(preview, borrow), 0),
            (returns, 0), (Bar(giveBack), 0), (new Panel(), 100));
    }

    private Control HistoryPage()
    {
        var bar = Bar();
        Field(bar, "Member", historyMember);
        Field(bar, "Loan status", historyStatus);
        historyMember.SelectedIndexChanged += (_, _) => { if (!binding) BindHistory(); };
        historyStatus.SelectedIndexChanged += (_, _) => BindHistory();
        return StackRows((bar, 0), (history, 100));
    }

    private void EditMember(Member? member)
    {
        using var dialog = new Editor(member == null ? "Add member" : "Edit member");
        var name = dialog.Input("Full name", member?.FullName ?? "");
        var email = dialog.Input("Email", member?.Email ?? "");
        var phone = dialog.Input("Phone", member?.PhoneNumber ?? "");
        if (dialog.Save(this, () =>
        {
            if (member == null) library.AddMember(name.Text, email.Text, phone.Text);
            else library.EditMember(member.MemberId, name.Text, email.Text, phone.Text);
        })) { Notify("Member saved."); RefreshSafely(); }
    }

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
            else library.EditItem(item.Id, title.Text, creator.Text);
        })) { Notify("Catalogue item saved."); RefreshSafely(); }
    }

    private void Notify(string message)
    {
        feedback.ForeColor = Color.FromArgb(23, 83, 67);
        feedback.Text = message;
    }
    private INotifiable Notifier() => channel.SelectedIndex == 1 ? new SmsNotifier(Notify) : new EmailNotifier(Notify);
    private void Guard(Action action)
    {
        try { action(); }
        catch (LibraryException ex) { feedback.ForeColor = Color.Firebrick; feedback.Text = ex.Message; }
    }
    private void RefreshSafely() => Guard(RefreshData);
    private void RefreshData() { view = library.Read(); BindAll(); }
    private void BindAll()
    {
        binding = true;
        try
        {
            var active = view.History(null, LoanStatus.Active, library.Today).ToList();
            counts[0].Text = view.Members.Count.ToString();
            counts[1].Text = view.Catalogue(available: true).Count().ToString();
            counts[2].Text = active.Count.ToString();
            counts[3].Text = view.History(null, LoanStatus.Overdue, library.Today).Count().ToString();
            BindMembers();
            BindCatalogue();
            Choices(borrower, view.Members, m => m.MemberId);
            Choices(availableItem, view.Catalogue(available: true), i => i.Id);
            Choices(activeLoan, active, l => l.LoanId);
            Choices(historyMember, view.Members, m => m.MemberId, "All members");
            preview.Text = $"Due date: {library.PreviewDueDate:yyyy-MM-dd}";
            BindHistory();
        }
        finally { binding = false; }
    }

    private static void Choices<T>(ComboBox box, IEnumerable<T> values, Func<T, long> key, string? all = null) where T : class
    {
        long? previous = box.SelectedItem is T selected ? key(selected) : null;
        // Remove individual entries so assistive technologies receive per-item updates.
        for (int i = box.Items.Count - 1; i >= 0; i--)
            box.Items.RemoveAt(i);
        if (all != null) box.Items.Add(all);
        foreach (var value in values)
        {
            int i = box.Items.Add(value);
            if (key(value) == previous) box.SelectedIndex = i;
        }
        if (box.SelectedIndex < 0 && box.Items.Count > 0) box.SelectedIndex = 0;
    }

    private static T Selected<T>(DataGridView grid) where T : class =>
        grid.CurrentRow?.Tag as T ?? throw new LibraryException("Select a row first.");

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

    private void BindMemberLoans()
    {
        var id = (members.CurrentRow?.Tag as Member)?.MemberId;
        FillLoans(current, id == null ? [] : view.History(id, LoanStatus.Active, library.Today));
        FillLoans(past, id == null ? [] : view.History(id));
    }

    private void BindCatalogue()
    {
        var previous = (catalogue.CurrentRow?.Tag as LibraryItem)?.Id;
        catalogue.Rows.Clear();
        ItemType? kind = type.SelectedIndex switch { 1 => ItemType.Book, 2 => ItemType.Journal, _ => null };
        bool? available = availability.SelectedIndex switch { 1 => true, 2 => false, _ => null };
        foreach (var i in view.Catalogue(catalogueSearch.Text, kind, available))
        {
            var row = catalogue.Rows[catalogue.Rows.Add(i.Id, i.Type, i.Title, i.AuthorOrPublisher, i.IsAvailable ? "Available" : "On loan")];
            row.Tag = i;
            if (i.Id == previous) catalogue.CurrentCell = row.Cells[0];
        }
    }

    private void BindHistory()
    {
        var member = (historyMember.SelectedItem as Member)?.MemberId;
        FillLoans(history, Enum.TryParse<LoanStatus>(historyStatus.Text, out var status)
            ? view.History(member, status, library.Today) : view.History(member));
    }

    private void FillLoans(DataGridView grid, IEnumerable<Loan> loans)
    {
        grid.Rows.Clear();
        foreach (var loan in loans)
            grid.Rows.Add(loan.LoanId, loan.Member, loan.LibraryItem, loan.BorrowDate.ToString("yyyy-MM-dd"),
                loan.DueDate.ToString("yyyy-MM-dd"), loan.ReturnDate?.ToString("yyyy-MM-dd") ?? "—", loan.StatusOn(library.Today));
    }
}
