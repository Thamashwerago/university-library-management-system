using UniversityLibrary.Core;
using static UniversityLibrary.Desktop.Controls;

namespace UniversityLibrary.Desktop;

// Validate before closing, so a correction never requires retyping the rest of the form.
internal sealed class Editor : Form
{
    private readonly TableLayoutPanel fields = new() { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
    private readonly Label error = Caption("");
    // Set up the modal form and its two-column layout for labelled fields.
    public Editor(string title)
    {
        Text = title;
        Font = new Font("Segoe UI", 10);
        BackColor = ControlsPalette.Canvas;
        ForeColor = ControlsPalette.Ink;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(14);
        error.ForeColor = Color.Firebrick;
        Controls.Add(fields);
    }
    // Add an editable text field with its initial value and return it to the caller.
    public TextBox Input(string label, string value)
    {
        var input = new TextBox { Text = value, Width = 300, AccessibleName = label };
        AddField(label, input);
        return input;
    }
    // Place the field's label and input together on the next row.
    public void AddField(string label, Control control)
    {
        int row = fields.RowCount++;
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (label.Length > 0)
        {
            fields.Controls.Add(Caption(label), 0, row);
            control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        }
        control.Margin = new Padding(0, 3, 0, 3);
        fields.Controls.Add(control, 1, row);
    }
    // The caller supplies the add or edit operation as a delegate. This lets one
    // dialog handle validation feedback for both member and catalogue forms.
    public bool Save(IWin32Window owner, Action persist, Action? reload = null)
    {
        var reloadButton = Button("Reload latest values", () =>
        {
            try { reload?.Invoke(); error.Text = "Latest values loaded. Review before saving."; }
            catch (LibraryException ex) { error.Text = ex.Message; }
        });
        reloadButton.Visible = false;
        TextBox? invalid = null;
        var save = Button("Save", () =>
        {
            if (invalid != null) invalid.BackColor = SystemColors.Window;
            try { persist(); DialogResult = DialogResult.OK; }
            catch (FieldValidationException ex)
            {
                error.Text = ex.Message;
                invalid = fields.Controls.OfType<TextBox>().FirstOrDefault(c => c.AccessibleName == ex.Field);
                if (invalid != null) { invalid.BackColor = Color.MistyRose; invalid.Focus(); invalid.SelectAll(); }
            }
            catch (EditConflictException ex)
            {
                error.Text = ex.Message;
                reloadButton.Visible = reload != null;
            }
            catch (LibraryException ex) { error.Text = ex.Message; }
        });
        var cancel = Button("Cancel", () => DialogResult = DialogResult.Cancel);
        StyleButton(save, primary: true);
        AcceptButton = save;
        CancelButton = cancel;
        AddField("", error);
        AddField("", Bar(save, reloadButton, cancel));
        return ShowDialog(owner) == DialogResult.OK;
    }
}
