using UniversityLibrary.Core;
using static UniversityLibrary.Desktop.Controls;

namespace UniversityLibrary.Desktop;

// Validate before closing, so a correction never requires retyping the rest of the form.
internal sealed class Editor : Form
{
    private readonly TableLayoutPanel fields = new() { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
    private readonly Label error = Caption("");
    public Editor(string title)
    {
        Text = title;
        Font = SystemFonts.MessageBoxFont;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(14);
        error.ForeColor = Color.Firebrick;
        Controls.Add(fields);
    }
    public TextBox Input(string label, string value)
    {
        var input = new TextBox { Text = value, Width = 300, AccessibleName = label };
        AddField(label, input);
        return input;
    }
    public void AddField(string label, Control control)
    {
        int row = fields.RowCount++;
        fields.Controls.Add(Caption(label), 0, row);
        fields.Controls.Add(control, 1, row);
    }
    public bool Save(IWin32Window owner, Action persist)
    {
        var save = Button("Save", () =>
        {
            try { persist(); DialogResult = DialogResult.OK; }
            catch (LibraryException ex) { error.Text = ex.Message; }
        });
        var cancel = Button("Cancel", () => DialogResult = DialogResult.Cancel);
        AcceptButton = save;
        CancelButton = cancel;
        AddField("", error);
        AddField("", Bar(save, cancel));
        return ShowDialog(owner) == DialogResult.OK;
    }
}
