namespace UniversityLibrary.Desktop;

internal static class Controls
{
    internal static Label Caption(string text) => new() {
        Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(4, 7, 8, 7)
    };

    internal static ComboBox Choice(int width, params string[] options)
    {
        var box = new ComboBox { Width = width, DropDownStyle = ComboBoxStyle.DropDownList };
        box.Items.AddRange(options);
        if (options.Length > 0) box.SelectedIndex = 0;
        return box;
    }

    internal static Button Button(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
        button.Click += (_, _) => action();
        return button;
    }

    internal static FlowLayoutPanel Bar(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 3, 0, 3) };
        row.Controls.AddRange(controls);
        return row;
    }

    internal static DataGridView Grid(params string[] columns)
    {
        var grid = new DataGridView {
            Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = false, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(242, 246, 246) }
        };
        foreach (var name in columns)
        {
            var col = grid.Columns[grid.Columns.Add(name, name)];
            col.MinimumWidth = name == "ID" ? 45 : 72;
            col.FillWeight = name == "ID" ? 32 : 100;
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
        }
        return grid;
    }

    internal static TableLayoutPanel StackRows(params (Control Control, float Share)[] rows)
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rows.Length; i++)
        {
            var (control, share) = rows[i];
            panel.RowStyles.Add(share == 0 ? new RowStyle(SizeType.AutoSize) : new RowStyle(SizeType.Percent, share));
            panel.Controls.Add(control, 0, i);
        }
        return panel;
    }

    internal static void Field(FlowLayoutPanel row, string label, Control input)
    {
        input.AccessibleName = label;
        row.Controls.Add(Caption(label));
        row.Controls.Add(input);
    }
}
