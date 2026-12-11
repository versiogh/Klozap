using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class CustomPaletteManagementForm : Form
{
    private readonly AppSettings settings;
    private readonly ListView list = new() { Dock = DockStyle.Fill, View = View.List, FullRowSelect = true, HideSelection = false };
    private readonly ToolTip tips = new() { ShowAlways = true };
    private readonly bool darkIcons;

    public CustomPaletteManagementForm(AppSettings settings)
    {
        this.settings = settings;
        TopMost = settings.AlwaysOnTop;
        Text = AppStrings.Get("PaletteManageTitle");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        MinimumSize = new Size(420, 300);
        Size = new Size(500, 390);
        darkIcons = settings.Theme == "Dark" || settings.Theme == "Dracula";

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), RowCount = 2, ColumnCount = 1 };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        list.MultiSelect = false;
        list.SelectedIndexChanged += (_, _) => UpdateButtons();
        list.DoubleClick += (_, _) => EditSelected();
        root.Controls.Add(list, 0, 0);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.None };
        var edit = MakeButton("edit.png", "editb.png", "PaletteManageEditTooltip", (_, _) => EditSelected());
        var rename = MakeButton("edit.png", "editb.png", "PaletteManageRenameTooltip", (_, _) => RenameSelected());
        var duplicate = MakeButton("overview.png", "overviewb.png", "PaletteManageDuplicateTooltip", (_, _) => DuplicateSelected());
        var delete = MakeButton("minus.png", "minusb.png", "PaletteManageDeleteTooltip", (_, _) => DeleteSelected());
        var close = MakeButton("cancel.png", "cancelb.png", "PaletteManageCloseTooltip", (_, _) => Close());
        footer.Controls.AddRange(new Control[] { edit, rename, duplicate, delete, close });
        root.Controls.Add(footer, 0, 1);
        Controls.Add(root);
        RefreshList();
        UpdateButtons();
    }

    private Button MakeButton(string light, string dark, string key, EventHandler click)
    {
        var button = new Button { Size = new Size(36, 32), FlatStyle = FlatStyle.Flat, FlatAppearance = { BorderSize = 0 }, AccessibleName = AppStrings.Get(key) };
        string resource = "CloseAllApps." + (darkIcons ? dark : light);
        using var stream = typeof(CustomPaletteManagementForm).Assembly.GetManifestResourceStream(resource);
        if (stream != null)
        {
            using Image source = Image.FromStream(stream);
            button.Image = new Bitmap(source, new Size(20, 20));
        }
        button.Click += click;
        tips.SetToolTip(button, AppStrings.Get(key));
        return button;
    }

    private string? SelectedId => list.SelectedItems.Count == 0 ? null : list.SelectedItems[0].Tag as string;

    private void RefreshList(string? selectId = null)
    {
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var item in settings.CustomPalettes.Where(x => x.Key != "__KlozapPreview__").OrderBy(x => x.Value.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            string active = settings.Theme == AppTheme.CustomPrefix + item.Key ? "  ✓" : string.Empty;
            var row = new ListViewItem(item.Value.Name + active) { Tag = item.Key };
            list.Items.Add(row);
            if (item.Key == selectId) row.Selected = true;
        }
        list.EndUpdate();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool selected = SelectedId != null;
        foreach (Control control in ControlsRecursive(this).OfType<Button>())
        {
            string name = control.AccessibleName ?? string.Empty;
            if (name == AppStrings.Get("PaletteManageEditTooltip") ||
                name == AppStrings.Get("PaletteManageRenameTooltip") ||
                name == AppStrings.Get("PaletteManageDuplicateTooltip") ||
                name == AppStrings.Get("PaletteManageDeleteTooltip"))
                control.Enabled = selected;
        }
    }

    private static System.Collections.Generic.IEnumerable<Control> ControlsRecursive(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control nested in ControlsRecursive(child)) yield return nested;
        }
    }

    private void EditSelected()
    {
        string? id = SelectedId;
        if (id == null || !settings.CustomPalettes.ContainsKey(id)) return;
        using var editor = new CustomPaletteForm(settings, AppTheme.CustomPrefix + id) { TopMost = settings.AlwaysOnTop };
        if (editor.ShowDialog(this) == DialogResult.OK) RefreshList(settings.ActiveCustomPaletteId);
    }

    private void RenameSelected()
    {
        string? id = SelectedId;
        if (id == null || !settings.CustomPalettes.TryGetValue(id, out var palette)) return;
        using var dialog = new PaletteNameDialog(AppStrings.Get("PaletteManageRenameTitle"), palette.Name, settings.AlwaysOnTop);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string name = dialog.Value.Trim();
        if (name.Length == 0) return;
        palette.Name = name;
        settings.Save();
        RefreshList(id);
    }

    private void DuplicateSelected()
    {
        string? id = SelectedId;
        if (id == null || !settings.CustomPalettes.TryGetValue(id, out var p)) return;
        var copy = new CustomPaletteSettings
        {
            Name = p.Name + AppStrings.Get("PaletteManageCopySuffix"),
            FormBackColor = p.FormBackColor, ForeColor = p.ForeColor, GridBackColor = p.GridBackColor,
            RowBackColor = p.RowBackColor, WindowTextColor = p.WindowTextColor, ProcessTextColor = p.ProcessTextColor,
            SelectionBackColor = p.SelectionBackColor, SelectionForeColor = p.SelectionForeColor,
            HeaderBackColor = p.HeaderBackColor, HeaderForeColor = p.HeaderForeColor,
            HeaderSelectionBackColor = p.HeaderSelectionBackColor, HeaderSelectionForeColor = p.HeaderSelectionForeColor,
            BorderColor = p.BorderColor
        };
        string newId = Guid.NewGuid().ToString("N");
        settings.CustomPalettes[newId] = copy;
        settings.Save();
        RefreshList(newId);
    }

    private void DeleteSelected()
    {
        string? id = SelectedId;
        if (id == null || !settings.CustomPalettes.TryGetValue(id, out var palette)) return;
        if (MessageBox.Show(this, string.Format(AppStrings.Get("PaletteManageDeleteConfirm"), palette.Name),
            AppStrings.Get("PaletteManageDeleteTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        settings.CustomPalettes.Remove(id);
        if (settings.ActiveCustomPaletteId == id || settings.Theme == AppTheme.CustomPrefix + id)
        {
            settings.ActiveCustomPaletteId = null;
            settings.Theme = "Light";
        }
        settings.Save();
        RefreshList();
    }
}

internal sealed class PaletteNameDialog : Form
{
    private readonly TextBox nameBox = new() { Dock = DockStyle.Top };
    public string Value => nameBox.Text;

    public PaletteNameDialog(string title, string name, bool topMost)
    {
        Text = title;
        TopMost = topMost;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(330, 100);
        nameBox.Text = name;
        nameBox.Location = new Point(10, 10);
        nameBox.Width = 310;
        var ok = new Button { Text = AppStrings.Get("PaletteSave"), DialogResult = DialogResult.OK, Width = 85, Location = new Point(140, 50) };
        var cancel = new Button { Text = AppStrings.Get("Cancel"), DialogResult = DialogResult.Cancel, Width = 85, Location = new Point(230, 50) };
        Controls.Add(nameBox);
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
