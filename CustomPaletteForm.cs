using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class CustomPaletteForm : Form
{
    private readonly AppSettings settings;
    private readonly string currentTheme;
    private readonly TextBox nameBox = new() { Dock = DockStyle.Fill };
    private readonly Dictionary<string, Button> colorButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> labels = new(StringComparer.Ordinal);
    private readonly FlowLayoutPanel colorList = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        Padding = new Padding(8)
    };

    private static readonly (string Key, string LabelKey)[] Roles =
    {
        (nameof(CustomPaletteSettings.FormBackColor), "PaletteRoleForm"),
        (nameof(CustomPaletteSettings.ForeColor), "PaletteRoleText"),
        (nameof(CustomPaletteSettings.GridBackColor), "PaletteRoleGrid"),
        (nameof(CustomPaletteSettings.RowBackColor), "PaletteRoleRow"),
        (nameof(CustomPaletteSettings.WindowTextColor), "PaletteRoleWindowText"),
        (nameof(CustomPaletteSettings.ProcessTextColor), "PaletteRoleProcessText"),
        (nameof(CustomPaletteSettings.SelectionBackColor), "PaletteRoleSelectionBack"),
        (nameof(CustomPaletteSettings.SelectionForeColor), "PaletteRoleSelectionText"),
        (nameof(CustomPaletteSettings.HeaderBackColor), "PaletteRoleHeaderBack"),
        (nameof(CustomPaletteSettings.HeaderForeColor), "PaletteRoleHeaderText"),
        (nameof(CustomPaletteSettings.HeaderSelectionBackColor), "PaletteRoleHeaderSelectionBack"),
        (nameof(CustomPaletteSettings.HeaderSelectionForeColor), "PaletteRoleHeaderSelectionText"),
        (nameof(CustomPaletteSettings.BorderColor), "PaletteRoleBorder")
    };

    private readonly CustomPaletteSettings working;

    public CustomPaletteForm(AppSettings settings, string currentTheme)
    {
        this.settings = settings;
        this.currentTheme = currentTheme;

        Text = AppStrings.Get("PaletteEditorTitle");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        MinimumSize = new Size(520, 540);
        Size = new Size(600, 700);
        ShowInTaskbar = false;

        if (currentTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal) &&
            settings.CustomPalettes.TryGetValue(currentTheme.Substring(AppTheme.CustomPrefix.Length), out CustomPaletteSettings? existing))
        {
            working = Clone(existing);
        }
        else
        {
            working = FromPalette(AppTheme.GetPalette(currentTheme, settings));
        }

        nameBox.Text = currentTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal) &&
            settings.CustomPalettes.TryGetValue(currentTheme.Substring(AppTheme.CustomPrefix.Length), out CustomPaletteSettings? named)
                ? named.Name
                : AppStrings.Get("PaletteDefaultName");

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var namePanel = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true };
        namePanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        namePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        namePanel.Controls.Add(new Label
        {
            Text = AppStrings.Get("PaletteNameLabel"),
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 7, 10, 3)
        }, 0, 0);
        namePanel.Controls.Add(nameBox, 1, 0);
        root.Controls.Add(namePanel, 0, 0);

        colorList.Size = new Size(540, 500);
        foreach (var role in Roles)
        {
            string label = AppStrings.Get(role.LabelKey);
            var row = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                Width = 530,
                Height = 38,
                Margin = new Padding(2),
                Padding = new Padding(2)
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
            row.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 8, 3, 3)
            }, 0, 0);

            var button = new Button
            {
                Text = AppStrings.Get("PaletteChooseColor"),
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(GetColor(working, role.Key)),
                UseVisualStyleBackColor = false,
                Tag = role.Key
            };
            button.Click += ChooseColor;
            colorButtons.Add(role.Key, button);
            labels.Add(role.Key, label);
            row.Controls.Add(button, 1, 0);
            colorList.Controls.Add(row);
        }
        root.Controls.Add(colorList, 0, 1);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0)
        };
        var save = new Button { Text = AppStrings.Get("PaletteSave"), AutoSize = true };
        var cancel = new Button { Text = AppStrings.Get("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += SavePalette;
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        root.Controls.Add(buttons, 0, 2);

        Controls.Add(root);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private void ChooseColor(object? sender, EventArgs e)
    {
        if (sender is not Button button || button.Tag is not string key)
            return;

        using var dialog = new ColorDialog
        {
            Color = Color.FromArgb(GetColor(working, key)),
            FullOpen = true,
            AnyColor = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        SetColor(working, key, dialog.Color.ToArgb());
        button.BackColor = dialog.Color;
        button.ForeColor = dialog.Color.GetBrightness() < 0.5f ? Color.White : Color.Black;
    }

    private void SavePalette(object? sender, EventArgs e)
    {
        string name = nameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, AppStrings.Get("PaletteNameRequired"),
                AppStrings.Get("PaletteEditorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            nameBox.Focus();
            return;
        }

        string? id = null;
        if (currentTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal))
        {
            string currentId = currentTheme.Substring(AppTheme.CustomPrefix.Length);
            if (settings.CustomPalettes.ContainsKey(currentId))
                id = currentId;
        }

        id ??= Guid.NewGuid().ToString("N");
        working.Name = name;
        settings.CustomPalettes[id] = Clone(working);
        settings.ActiveCustomPaletteId = id;
        settings.Theme = AppTheme.CustomPrefix + id;
        settings.Save();
        DialogResult = DialogResult.OK;
        Close();
    }

    private static CustomPaletteSettings FromPalette(AppTheme.Palette p) => new()
    {
        Name = AppStrings.Get("PaletteDefaultName"),
        FormBackColor = p.FormBackColor.ToArgb(),
        ForeColor = p.ForeColor.ToArgb(),
        GridBackColor = p.GridBackColor.ToArgb(),
        RowBackColor = p.RowBackColor.ToArgb(),
        WindowTextColor = p.WindowTextColor.ToArgb(),
        ProcessTextColor = p.ProcessTextColor.ToArgb(),
        SelectionBackColor = p.SelectionBackColor.ToArgb(),
        SelectionForeColor = p.SelectionForeColor.ToArgb(),
        HeaderBackColor = p.HeaderBackColor.ToArgb(),
        HeaderForeColor = p.HeaderForeColor.ToArgb(),
        HeaderSelectionBackColor = p.HeaderSelectionBackColor.ToArgb(),
        HeaderSelectionForeColor = p.HeaderSelectionForeColor.ToArgb(),
        BorderColor = p.BorderColor.ToArgb()
    };

    private static CustomPaletteSettings Clone(CustomPaletteSettings p) => new()
    {
        Name = p.Name,
        FormBackColor = p.FormBackColor,
        ForeColor = p.ForeColor,
        GridBackColor = p.GridBackColor,
        RowBackColor = p.RowBackColor,
        WindowTextColor = p.WindowTextColor,
        ProcessTextColor = p.ProcessTextColor,
        SelectionBackColor = p.SelectionBackColor,
        SelectionForeColor = p.SelectionForeColor,
        HeaderBackColor = p.HeaderBackColor,
        HeaderForeColor = p.HeaderForeColor,
        HeaderSelectionBackColor = p.HeaderSelectionBackColor,
        HeaderSelectionForeColor = p.HeaderSelectionForeColor,
        BorderColor = p.BorderColor
    };

    private static int GetColor(CustomPaletteSettings p, string key) => key switch
    {
        nameof(CustomPaletteSettings.FormBackColor) => p.FormBackColor,
        nameof(CustomPaletteSettings.ForeColor) => p.ForeColor,
        nameof(CustomPaletteSettings.GridBackColor) => p.GridBackColor,
        nameof(CustomPaletteSettings.RowBackColor) => p.RowBackColor,
        nameof(CustomPaletteSettings.WindowTextColor) => p.WindowTextColor,
        nameof(CustomPaletteSettings.ProcessTextColor) => p.ProcessTextColor,
        nameof(CustomPaletteSettings.SelectionBackColor) => p.SelectionBackColor,
        nameof(CustomPaletteSettings.SelectionForeColor) => p.SelectionForeColor,
        nameof(CustomPaletteSettings.HeaderBackColor) => p.HeaderBackColor,
        nameof(CustomPaletteSettings.HeaderForeColor) => p.HeaderForeColor,
        nameof(CustomPaletteSettings.HeaderSelectionBackColor) => p.HeaderSelectionBackColor,
        nameof(CustomPaletteSettings.HeaderSelectionForeColor) => p.HeaderSelectionForeColor,
        nameof(CustomPaletteSettings.BorderColor) => p.BorderColor,
        _ => Color.Black.ToArgb()
    };

    private static void SetColor(CustomPaletteSettings p, string key, int value)
    {
        switch (key)
        {
            case nameof(CustomPaletteSettings.FormBackColor): p.FormBackColor = value; break;
            case nameof(CustomPaletteSettings.ForeColor): p.ForeColor = value; break;
            case nameof(CustomPaletteSettings.GridBackColor): p.GridBackColor = value; break;
            case nameof(CustomPaletteSettings.RowBackColor): p.RowBackColor = value; break;
            case nameof(CustomPaletteSettings.WindowTextColor): p.WindowTextColor = value; break;
            case nameof(CustomPaletteSettings.ProcessTextColor): p.ProcessTextColor = value; break;
            case nameof(CustomPaletteSettings.SelectionBackColor): p.SelectionBackColor = value; break;
            case nameof(CustomPaletteSettings.SelectionForeColor): p.SelectionForeColor = value; break;
            case nameof(CustomPaletteSettings.HeaderBackColor): p.HeaderBackColor = value; break;
            case nameof(CustomPaletteSettings.HeaderForeColor): p.HeaderForeColor = value; break;
            case nameof(CustomPaletteSettings.HeaderSelectionBackColor): p.HeaderSelectionBackColor = value; break;
            case nameof(CustomPaletteSettings.HeaderSelectionForeColor): p.HeaderSelectionForeColor = value; break;
            case nameof(CustomPaletteSettings.BorderColor): p.BorderColor = value; break;
        }
    }
}
