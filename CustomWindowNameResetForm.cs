using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class CustomWindowNameResetForm : Form
{
    private readonly Func<string, string> getText;
    private readonly AppSettings settings;
    private readonly ListView aliasesList = new();
    private readonly Label statusLabel = new();
    private readonly Button resetButton = new();
    private readonly Button cancelButton = new();

    internal CustomWindowNameResetForm(
        Func<string, string> getText,
        AppSettings settings)
    {
        this.getText = getText;
        this.settings = settings;

        Text = getText("CustomWindowNameResetTitle");
        Width = 780;
        Height = 440;
        MinimumSize = new Size(600, 300);
        StartPosition = FormStartPosition.CenterParent;
        TopMost = settings.AlwaysOnTop;
        AutoScaleMode = AutoScaleMode.Dpi;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)!;

        Label description = new()
        {
            Text = getText("CustomWindowNameResetDescription"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(10, 10, 10, 8)
        };

        aliasesList.Dock = DockStyle.Fill;
        aliasesList.View = View.Details;
        aliasesList.FullRowSelect = true;
        aliasesList.MultiSelect = true;
        aliasesList.HideSelection = false;
        aliasesList.Columns.Add(getText("CustomWindowNameResetColumnTitle"), 300);
        aliasesList.Columns.Add(getText("CustomWindowNameResetColumnAlias"), 250);
        aliasesList.Columns.Add(getText("CustomWindowNameResetColumnApplication"), 190);
        aliasesList.SelectedIndexChanged += (_, _) => UpdateButtons();

        statusLabel.AutoSize = true;
        statusLabel.Padding = new Padding(4, 8, 12, 8);

        resetButton.Text = getText("CustomWindowNameResetButton");
        resetButton.AutoSize = true;
        resetButton.Enabled = false;
        resetButton.Click += (_, _) => ResetSelectedAliases();

        cancelButton.Text = getText("ButtonCancel");
        cancelButton.AutoSize = true;
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Click += (_, _) => Close();

        FlowLayoutPanel buttonsPanel = new()
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(4, 3, 8, 5)
        };
        buttonsPanel.Controls.Add(resetButton);
        buttonsPanel.Controls.Add(cancelButton);

        Panel footer = new()
        {
            Dock = DockStyle.Fill,
            Height = 42
        };
        footer.Controls.Add(buttonsPanel);
        footer.Controls.Add(statusLabel);
        statusLabel.Dock = DockStyle.Left;

        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(description, 0, 0);
        layout.Controls.Add(aliasesList, 0, 1);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);

        AcceptButton = resetButton;
        CancelButton = cancelButton;

        PopulateAliases();
        ApplyTheme(description, footer, buttonsPanel);
    }

    private void PopulateAliases()
    {
        aliasesList.BeginUpdate();
        try
        {
            aliasesList.Items.Clear();

            foreach (var entry in settings.CustomWindowNames
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Value))
                .OrderBy(entry => GetOriginalTitle(entry.Key), StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(entry => entry.Value, StringComparer.CurrentCultureIgnoreCase))
            {
                string executablePath = GetExecutablePath(entry.Key);
                ListViewItem item = new(GetOriginalTitle(entry.Key))
                {
                    Tag = entry.Key
                };
                item.SubItems.Add(entry.Value);
                item.SubItems.Add(Path.GetFileName(executablePath));
                item.ToolTipText = executablePath;
                aliasesList.Items.Add(item);
            }
        }
        finally
        {
            aliasesList.EndUpdate();
        }

        statusLabel.Text = aliasesList.Items.Count == 0
            ? getText("CustomWindowNameResetNoAliases")
            : string.Format(
                getText("CustomWindowNameResetCount"),
                aliasesList.Items.Count,
                0);
        UpdateButtons();
    }

    private static string GetOriginalTitle(string key)
    {
        int separator = key.LastIndexOf('\n');
        return separator >= 0 ? key[(separator + 1)..] : key;
    }

    private static string GetExecutablePath(string key)
    {
        int separator = key.LastIndexOf('\n');
        return separator >= 0 ? key[..separator] : string.Empty;
    }

    private void UpdateButtons()
    {
        int selectedCount = aliasesList.SelectedItems.Count;
        resetButton.Enabled = selectedCount > 0;
        statusLabel.Text = aliasesList.Items.Count == 0
            ? getText("CustomWindowNameResetNoAliases")
            : string.Format(
                getText("CustomWindowNameResetCount"),
                aliasesList.Items.Count,
                selectedCount);
    }

    private void ResetSelectedAliases()
    {
        if (aliasesList.SelectedItems.Count == 0)
            return;

        List<(string Key, string Alias)> selectedAliases = aliasesList.SelectedItems
            .Cast<ListViewItem>()
            .Select(item => (
                Key: item.Tag?.ToString() ?? string.Empty,
                Alias: item.SubItems[1].Text))
            .Where(item => !string.IsNullOrEmpty(item.Key))
            .ToList();

        if (selectedAliases.Count == 0)
            return;

        string confirmation = selectedAliases.Count == 1
            ? string.Format(
                getText("CustomWindowNameResetConfirmSingle"),
                selectedAliases[0].Alias)
            : string.Format(
                getText("CustomWindowNameResetConfirmMultiple"),
                selectedAliases.Count);

        if (MessageBox.Show(
            this,
            confirmation,
            getText("CustomWindowNameResetConfirmTitle"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            foreach (var selectedAlias in selectedAliases)
                settings.CustomWindowNames.Remove(selectedAlias.Key);

            settings.Save();
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            foreach (var selectedAlias in selectedAliases)
                settings.CustomWindowNames[selectedAlias.Key] = selectedAlias.Alias;

            MessageBox.Show(
                this,
                ex.Message,
                getText("CustomWindowNameResetErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void ApplyTheme(Control description, Control footer, Control buttons)
    {
        bool white = string.Equals(settings.Theme, AppTheme.White, StringComparison.OrdinalIgnoreCase);
        bool dark = string.Equals(settings.Theme, AppTheme.Dark, StringComparison.OrdinalIgnoreCase);
        bool dracula = string.Equals(settings.Theme, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase);

        Color formBack = white ? SystemColors.Control :
            dark ? AppTheme.DarkBackColor :
            dracula ? AppTheme.DraculaBackColor : Color.FromArgb(225, 225, 225);
        Color formFore = white ? SystemColors.ControlText :
            dark ? AppTheme.DarkForeColor :
            dracula ? AppTheme.DraculaWindowColor : SystemColors.ControlText;
        Color listBack = white ? SystemColors.Window :
            dark ? AppTheme.DarkGridBackColor :
            dracula ? AppTheme.DraculaBackColor : Color.FromArgb(227, 227, 227);
        Color listFore = white ? SystemColors.WindowText : formFore;

        BackColor = formBack;
        ForeColor = formFore;
        description.ForeColor = formFore;
        footer.BackColor = formBack;
        statusLabel.ForeColor = formFore;
        aliasesList.BackColor = listBack;
        aliasesList.ForeColor = listFore;
        aliasesList.BorderStyle = BorderStyle.FixedSingle;

        foreach (Control control in buttons.Controls)
        {
            control.BackColor = formBack;
            control.ForeColor = formFore;
        }
    }
}
