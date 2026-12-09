namespace UniversityLibrary.Desktop;

// The page stays fixed while the navigation row scrolls independently.
internal sealed class NavigationTabs : UserControl
{
    private readonly Panel viewport = new() { Dock = DockStyle.Top, AutoScroll = true, TabStop = false };
    private readonly FlowLayoutPanel strip = new() {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
        Margin = Padding.Empty, BackColor = ControlsPalette.Navigation
    };
    private readonly Panel pages = new() { Dock = DockStyle.Fill };
    internal Control? SelectedTab { get; private set; }
    internal int RequiredRowWidth { get; private set; }
    internal event EventHandler? SelectedIndexChanged;

    // Keep the native horizontal scrollbar available for dragging when the row overflows.
    public NavigationTabs()
    {
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        viewport.Controls.Add(strip);
        Controls.Add(pages);
        Controls.Add(viewport);
        SizeChanged += (_, _) => SizeNavigation();
        FontChanged += (_, _) => SizeNavigation();
        DpiChangedAfterParent += (_, _) => SizeNavigation();
    }

    // Use native radio buttons for mutually exclusive selection and arrow-key navigation.
    internal void AddPage(string title, Control page)
    {
        var tab = new RadioButton {
            Text = title, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat,
            TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White,
            BackColor = ControlsPalette.Navigation, Margin = Padding.Empty, UseVisualStyleBackColor = false
        };
        tab.FlatAppearance.BorderSize = 0;
        tab.FlatAppearance.CheckedBackColor = ControlsPalette.Accent;
        page.Visible = false;
        page.Dock = DockStyle.Fill;
        pages.Controls.Add(page);
        strip.Controls.Add(tab);
        tab.CheckedChanged += (_, _) =>
        {
            if (!tab.Checked) return;
            if (SelectedTab != null) SelectedTab.Visible = false;
            SelectedTab = page;
            page.Visible = true;
            viewport.ScrollControlIntoView(tab);
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        };
        SizeNavigation();
        if (strip.Controls.Count == 1) tab.Checked = true;
    }

    // Reserve space for each title first, then share every remaining pixel among the tabs.
    private void SizeNavigation()
    {
        int count = strip.Controls.Count;
        if (count == 0) return;
        var widths = strip.Controls.Cast<RadioButton>()
            .Select(tab => TextRenderer.MeasureText(tab.Text, Font).Width + LogicalToDeviceUnits(16)).ToArray();
        RequiredRowWidth = widths.Sum();
        int extra = Math.Max(0, ClientSize.Width - RequiredRowWidth);
        int height = Font.Height + LogicalToDeviceUnits(16);
        strip.SuspendLayout();
        for (int i = 0; i < count; i++)
            strip.Controls[i].Size = new Size(widths[i] + extra / count + (i < extra % count ? 1 : 0), height);
        strip.ResumeLayout(true);
        viewport.Height = height + (RequiredRowWidth > ClientSize.Width ? SystemInformation.HorizontalScrollBarHeight : 0);
        if (strip.Controls.OfType<RadioButton>().FirstOrDefault(tab => tab.Checked) is { } selected)
            viewport.ScrollControlIntoView(selected);
    }

    // Preserve the familiar shortcut even when focus is in the current page.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != (Keys.Control | Keys.Tab) && keyData != (Keys.Control | Keys.Shift | Keys.Tab))
            return base.ProcessCmdKey(ref msg, keyData);
        var tabs = strip.Controls.OfType<RadioButton>().ToArray();
        if (tabs.Length == 0) return false;
        int direction = keyData.HasFlag(Keys.Shift) ? -1 : 1;
        int next = (Array.FindIndex(tabs, tab => tab.Checked) + direction + tabs.Length) % tabs.Length;
        tabs[next].Checked = true;
        tabs[next].Focus();
        return true;
    }
}
