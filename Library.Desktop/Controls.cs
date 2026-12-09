namespace UniversityLibrary.Desktop;

internal static class Controls
{
    // Create a label that sizes itself to its text and aligns beside an input.
    internal static Label Caption(string text) => new() {
        Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 8, 6)
    };

    // Build a selection-only list and select its first option when options are supplied.
    internal static ComboBox Choice(int width, params string[] options)
    {
        var box = new ComboBox { Width = width, DropDownStyle = ComboBoxStyle.DropDownList };
        box.Items.AddRange(options);
        if (options.Length > 0) box.SelectedIndex = 0;
        return box;
    }

    // Connect the labelled button's click event to the caller's action.
    internal static Button Button(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
        StyleButton(button);
        button.Click += (_, _) => action();
        return button;
    }

    // Give commands a consistent surface while retaining native keyboard and disabled states.
    internal static void StyleButton(Button button, bool primary = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = primary ? ControlsPalette.Accent : Color.White;
        button.ForeColor = primary ? Color.White : ControlsPalette.Ink;
        button.FlatAppearance.BorderColor = primary ? ControlsPalette.Accent : ControlsPalette.Line;
        button.Padding = new Padding(8, 3, 8, 3);
        button.Anchor = AnchorStyles.Left;
        button.Margin = new Padding(0, 3, 8, 3);
    }

    // Arrange related controls together in a wrapping row.
    internal static FlowLayoutPanel Bar(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty,
            Padding = new Padding(0, 3, 0, 3) };
        row.Controls.AddRange(controls);
        return row;
    }

    // All listing grids are read-only. Changes go through the labelled editors or
    // circulation buttons, where the shared service validates them before saving.
    internal static DataGridView Grid(params string[] columns)
    {
        var grid = new DataGridView {
            Dock = DockStyle.Fill, Margin = Padding.Empty, ReadOnly = true, MultiSelect = false, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
            EnableHeadersVisualStyles = false, GridColor = ControlsPalette.Line,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle {
                BackColor = ControlsPalette.Navigation, ForeColor = Color.White,
                SelectionBackColor = ControlsPalette.Navigation, SelectionForeColor = Color.White,
                Padding = new Padding(5, 7, 3, 7), WrapMode = DataGridViewTriState.True
            },
            DefaultCellStyle = new DataGridViewCellStyle {
                SelectionBackColor = ControlsPalette.Accent, SelectionForeColor = Color.White,
                Padding = new Padding(4, 2, 2, 2)
            },
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders,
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

    // Size zero-share rows to their contents and divide remaining height by the supplied weights.
    internal static TableLayoutPanel StackRows(params (Control Control, float Share)[] rows)
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = rows.Length };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rows.Length; i++)
        {
            var (control, share) = rows[i];
            panel.RowStyles.Add(share == 0 ? new RowStyle(SizeType.AutoSize) : new RowStyle(SizeType.Percent, share));
            panel.Controls.Add(control, 0, i);
        }
        return panel;
    }

    // Pair a visible label with its input and use the label as the accessible name.
    internal static void Field(FlowLayoutPanel row, string label, Control input, int labelWidth = 0)
    {
        input.AccessibleName = label;
        // Wrap the caption and its control together when the toolbar runs out of width.
        var pair = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0) };
        var caption = Caption(label);
        caption.MinimumSize = new Size(labelWidth, 0);
        input.Anchor = AnchorStyles.Left;
        input.Margin = new Padding(0, 3, 0, 3);
        pair.Controls.Add(caption);
        pair.Controls.Add(input);
        row.Controls.Add(pair);
    }
}
