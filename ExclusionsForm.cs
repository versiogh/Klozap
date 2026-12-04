
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class ExclusionsForm : Form
{
    private readonly Exclusions _exclusions;
    private readonly List<string> _titles;
    private readonly List<string> _processes;
    private readonly string _theme;
    private readonly AppSettings _settings;

    private readonly DarkBorderTabControl _tabs = new();
    private readonly ListBox _titleList = CreateListBox();
    private readonly ListBox _processList = CreateListBox();
    private readonly Button _editButton = new();
    private readonly Button _removeButton = new();
    private readonly ToolTip _buttonToolTip = new() { ShowAlways = true };

    public ExclusionsForm(Exclusions exclusions, string theme, AppSettings settings)
    {
        _exclusions = exclusions;
        _titles = new List<string>(exclusions.Titles);
        _processes = new List<string>(exclusions.Processes);
        _theme = theme;
        _settings = settings;
        Tag = _theme;

        Text = AppStrings.Get("ExclusionsTitle");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(540, 340);
        MinimumSize = new Size(460, 300);
        MinimizeBox = false;
        ShowInTaskbar = false;

        if (_settings.ExclusionsWindowX.HasValue &&
            _settings.ExclusionsWindowY.HasValue &&
            _settings.ExclusionsWindowWidth.HasValue &&
            _settings.ExclusionsWindowHeight.HasValue)
        {
            Rectangle savedBounds = new(
                _settings.ExclusionsWindowX.Value,
                _settings.ExclusionsWindowY.Value,
                _settings.ExclusionsWindowWidth.Value,
                _settings.ExclusionsWindowHeight.Value);

            Screen? targetScreen = Screen.AllScreens.FirstOrDefault(screen =>
                screen.WorkingArea.IntersectsWith(savedBounds));

            if (targetScreen != null)
            {
                Rectangle area = targetScreen.WorkingArea;
                int restoredWidth = Math.Clamp(savedBounds.Width, MinimumSize.Width, area.Width);
                int restoredHeight = Math.Clamp(savedBounds.Height, MinimumSize.Height, area.Height);
                int restoredX = Math.Clamp(savedBounds.X, area.Left, area.Right - restoredWidth);
                int restoredY = Math.Clamp(savedBounds.Y, area.Top, area.Bottom - restoredHeight);

                StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(restoredX, restoredY, restoredWidth, restoredHeight);
            }
        }

        FormClosing += (_, e) =>
        {
            if (e.Cancel)
                return;

            Rectangle bounds = WindowState == FormWindowState.Normal
                ? Bounds
                : RestoreBounds;

            _settings.ExclusionsWindowX = bounds.X;
            _settings.ExclusionsWindowY = bounds.Y;
            _settings.ExclusionsWindowWidth = bounds.Width;
            _settings.ExclusionsWindowHeight = bounds.Height;
            _settings.Save();
        };

        _tabs.Dock = DockStyle.Fill;

        TabPage titleTab = new() { Text = AppStrings.Get("ExclusionsTitlesTab") };
        TabPage processTab = new() { Text = AppStrings.Get("ExclusionsProcessesTab") };

        titleTab.Padding = new Padding(6);
        processTab.Padding = new Padding(6);

        _titleList.Dock = DockStyle.Fill;
        _processList.Dock = DockStyle.Fill;

        titleTab.Controls.Add(_titleList);
        processTab.Controls.Add(_processList);

        _tabs.TabPages.Add(titleTab);
        _tabs.TabPages.Add(processTab);

        _tabs.SelectedIndexChanged += (_, _) => UpdateButtons();
        _titleList.SelectedIndexChanged += (_, _) => UpdateButtons();
        _processList.SelectedIndexChanged += (_, _) => UpdateButtons();

        _titleList.DoubleClick += (_, _) => EditSelected();
        _processList.DoubleClick += (_, _) => EditSelected();

        Button addButton = new();
        ConfigureIconButton(addButton, "plus.png", "plusb.png", AppStrings.Get("ExclusionsAddTooltip"));
        addButton.AccessibleName = AppStrings.Get("ButtonAdd");
        addButton.Click += (_, _) => AddNew();

        ConfigureIconButton(_editButton, "edit.png", "editb.png", AppStrings.Get("ExclusionsEditTooltip"));
        _editButton.AccessibleName = AppStrings.Get("ButtonEdit");
        _editButton.Click += (_, _) => EditSelected();

        ConfigureIconButton(_removeButton, "minus.png", "minusb.png", AppStrings.Get("ExclusionsRemoveTooltip"));
        _removeButton.AccessibleName = AppStrings.Get("ButtonRemove");
        _removeButton.Click += (_, _) => RemoveSelected();

        Button cancelButton = new() { DialogResult = DialogResult.Cancel };
        ConfigureIconButton(cancelButton, "cancel.png", "cancelb.png", AppStrings.Get("ExclusionsCancelTooltip"));
        cancelButton.AccessibleName = AppStrings.Get("ButtonCancel");

        Button okButton = new();
        ConfigureIconButton(okButton, "check.png", "checkb.png", AppStrings.Get("ExclusionsOkTooltip"));
        okButton.AccessibleName = AppStrings.Get("ButtonOK");
        okButton.Click += (_, _) =>
        {
            _exclusions.SetRules(_titles, _processes);
            DialogResult = DialogResult.OK;
            Close();
        };
        
	FormClosed += (_, _) =>
        {
            foreach (Button button in new[] { addButton, _editButton, _removeButton, okButton, cancelButton })
                button.Image?.Dispose();
            _buttonToolTip.Dispose();
        };

        FlowLayoutPanel actions = new()
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            WrapContents = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };
        actions.Controls.Add(okButton);
        actions.Controls.Add(cancelButton);
        actions.Controls.Add(_removeButton);
        actions.Controls.Add(_editButton);
        actions.Controls.Add(addButton);

        Controls.Add(_tabs);
        Controls.Add(actions);

        AcceptButton = okButton;
        CancelButton = cancelButton;

        RefreshLists();
        UpdateButtons();
        ApplyTheme();
    }
    
        private void ConfigureIconButton(Button button, string lightIcon, string darkIcon, string tooltip)
    {
        bool darkTheme = _theme is AppTheme.Dark or AppTheme.Dracula;
        string resourceName = $"CloseAllApps.{(darkTheme ? darkIcon : lightIcon)}";

        using Stream? stream = typeof(ExclusionsForm).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
            throw new InvalidOperationException($"Missing icon resource: {resourceName}");

        using Image source = Image.FromStream(stream);
        Bitmap icon = new(20, 20);
        using (Graphics graphics = Graphics.FromImage(icon))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            graphics.Clear(Color.Transparent);
            graphics.DrawImage(source, new Rectangle(0, 0, 20, 20));
        }

        button.Text = string.Empty;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Image = icon;
        button.ImageAlign = ContentAlignment.MiddleCenter;
        button.TextImageRelation = TextImageRelation.Overlay;
        button.AutoSize = false;
        button.Size = new Size(36, 32);
        button.Margin = new Padding(3);
        button.Padding = new Padding(3);
        button.AccessibleName = tooltip;
        _buttonToolTip.SetToolTip(button, tooltip);
    }

private void ApplyTheme()
	{
	    switch (_theme)
	    {
	        case AppTheme.Dark:
	            BackColor = AppTheme.DarkBackColor;
	            ForeColor = AppTheme.DarkForeColor;
	
	            _tabs.BackColor = AppTheme.DarkBackColor;
	            _tabs.ForeColor = AppTheme.DarkForeColor;
	            _tabs.BorderColor = AppTheme.DarkBorderColor;
	
	            foreach (TabPage page in _tabs.TabPages)
	            {
	                page.BackColor = AppTheme.DarkBackColor;
	                page.ForeColor = AppTheme.DarkForeColor;
	            }
	
	            foreach (ListBox list in new[] { _titleList, _processList })
	            {
	                list.BackColor = AppTheme.DarkBackColor;
	                list.ForeColor = AppTheme.DarkForeColor;
	            }
	            break;
	            
	        case AppTheme.Dracula:
	            BackColor = AppTheme.DraculaBackColor;
	            ForeColor = AppTheme.DraculaForeColor;

	            _tabs.BackColor = AppTheme.DraculaBackColor;
	            _tabs.ForeColor = AppTheme.DraculaForeColor;
	            _tabs.BorderColor = AppTheme.DraculaBorderColor;

	            foreach (TabPage page in _tabs.TabPages)
	            {
	                page.BackColor = AppTheme.DraculaBackColor;
	                page.ForeColor = AppTheme.DraculaForeColor;
	            }

	            foreach (ListBox list in new[] { _titleList, _processList })
	            {
	                list.BackColor = AppTheme.DraculaBackColor;
	                list.ForeColor = AppTheme.DraculaForeColor;
	            }
	            break;
	
	        case AppTheme.White:
	            BackColor = SystemColors.Control;
	            ForeColor = SystemColors.ControlText;
	
	            _titleList.BackColor = SystemColors.Window;
	            _titleList.ForeColor = SystemColors.WindowText;
	            _processList.BackColor = SystemColors.Window;
	            _processList.ForeColor = SystemColors.WindowText;
	            break;
	
	        default: // Light
	            BackColor = Color.FromArgb(225, 225, 225);
	            ForeColor = SystemColors.ControlText;
	
	            _titleList.BackColor = Color.FromArgb(248, 248, 248);
	            _titleList.ForeColor = SystemColors.ControlText;
	            _processList.BackColor = Color.FromArgb(248, 248, 248);
	            _processList.ForeColor = SystemColors.ControlText;
	            break;
	    }
	
	    Invalidate(true);
	    _titleList.Invalidate();
	    _processList.Invalidate();
	}

    private static ListBox CreateListBox()
	{
	    ListBox list = new()
	    {
	        IntegralHeight = false,
	        SelectionMode = SelectionMode.One,
	        DrawMode = DrawMode.OwnerDrawFixed,
	        ItemHeight = 22
	    };
	
	    list.DrawItem += DrawAlternatingItem;
	
	    return list;
	}
	
	
	private static void DrawAlternatingItem(
	    object? sender,
	    DrawItemEventArgs e)
	{
	    if (sender is not ListBox list || e.Index < 0)
	        return;
	
	    bool selected = (e.State & DrawItemState.Selected) != 0;
	
	    Color backgroundColor;
	    Color foregroundColor = list.ForeColor;
	
	    if (list.FindForm() is ExclusionsForm form)
	    {
	        if (form._theme == AppTheme.Dark)
	        {
	            backgroundColor = e.Index % 2 == 0
	                ? AppTheme.DarkBackColor
	                : AppTheme.DarkGridBackColor;
	
	            foregroundColor = AppTheme.DarkForeColor;
	
	            if (selected)
	                backgroundColor = AppTheme.DarkSelectionBackColor;
	        }
	        else if (form._theme == AppTheme.Dracula)
	        {
	            backgroundColor = AppTheme.DraculaBackColor;
	            foregroundColor = AppTheme.DraculaForeColor;

	            if (selected)
	            {
	                backgroundColor = AppTheme.DraculaSelectionColor;
	                foregroundColor = AppTheme.DraculaBackColor;
	            }
	        }
	        else if (form._theme == AppTheme.White)
	        {
	            backgroundColor = SystemColors.Window;
	
	            if (selected)
	            {
	                backgroundColor = SystemColors.Highlight;
	                foregroundColor = SystemColors.HighlightText;
	            }
	        }
	        else
	        {
	            backgroundColor = e.Index % 2 == 0
	                ? Color.FromArgb(248, 248, 248)
	                : Color.FromArgb(232, 232, 232);
	
	            if (selected)
	            {
	                backgroundColor = SystemColors.Highlight;
	                foregroundColor = SystemColors.HighlightText;
	            }
	        }
	    }
	    else
	    {
	        backgroundColor = list.BackColor;
	    }
	
	    using SolidBrush backgroundBrush = new(backgroundColor);
	    e.Graphics.FillRectangle(backgroundBrush, e.Bounds);
	
	    string text = list.Items[e.Index]?.ToString() ?? string.Empty;
	
	    TextRenderer.DrawText(
	        e.Graphics,
	        text,
	        e.Font ?? list.Font,
	        new Rectangle(
	            e.Bounds.Left + 4,
	            e.Bounds.Top,
	            e.Bounds.Width - 8,
	            e.Bounds.Height),
	        foregroundColor,
	        TextFormatFlags.Left |
	        TextFormatFlags.VerticalCenter |
	        TextFormatFlags.SingleLine |
	        TextFormatFlags.EndEllipsis);
	
	    e.DrawFocusRectangle();
	}


    private ListBox CurrentList =>
        _tabs.SelectedIndex == 0 ? _titleList : _processList;

    private List<string> CurrentRules =>
        _tabs.SelectedIndex == 0 ? _titles : _processes;

    private bool IsProcessTab => _tabs.SelectedIndex == 1;

    private void AddNew()
    {
        string? value = PromptForText(
            AppStrings.Get(IsProcessTab
                ? "ExclusionsAddProcessTitle"
                : "ExclusionsAddWindowTitle"),
            string.Empty);

        if (value == null)
            return;

        value = value.Trim();

        if (value.Length == 0)
            return;

        StringComparer comparer = IsProcessTab
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

        if (CurrentRules.Contains(value, comparer))
        {
            MessageBox.Show(
                this,
                AppStrings.Get("ExclusionsDuplicateMessage"),
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        CurrentRules.Add(value);
        RefreshCurrentList(value);
    }

    private void EditSelected()
    {
        ListBox list = CurrentList;

        if (list.SelectedItem is not string original)
            return;

        string? value = PromptForText(
            AppStrings.Get(IsProcessTab
                ? "ExclusionsEditProcessTitle"
                : "ExclusionsEditWindowTitle"),
            original);

        if (value == null)
            return;

        value = value.Trim();

        if (value.Length == 0)
            return;

        StringComparer comparer = IsProcessTab
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

        if (CurrentRules.Any(x =>
            !string.Equals(x, original, IsProcessTab
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal)
            && comparer.Equals(x, value)))
        {
            MessageBox.Show(
                this,
                AppStrings.Get("ExclusionsDuplicateMessage"),
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        int index = CurrentRules.IndexOf(original);
        if (index >= 0)
            CurrentRules[index] = value;

        RefreshCurrentList(value);
    }

    private void RemoveSelected()
    {
        if (CurrentList.SelectedItem is string value)
            CurrentRules.Remove(value);

        RefreshCurrentList();
    }

    private void RefreshCurrentList(string? select = null)
    {
        RefreshList(CurrentList, CurrentRules, select);
        UpdateButtons();
    }

    private void RefreshLists()
    {
        RefreshList(_titleList, _titles);
        RefreshList(_processList, _processes);
    }

    private static void RefreshList(
        ListBox list,
        IEnumerable<string> values,
        string? select = null)
    {
        list.BeginUpdate();
        try
        {
            list.Items.Clear();
            list.Items.AddRange(values
                .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)
                .Cast<object>()
                .ToArray());

            if (select != null)
                list.SelectedItem = select;
        }
        finally
        {
            list.EndUpdate();
        }
    }

    private void UpdateButtons()
    {
        bool selected = CurrentList.SelectedIndex >= 0;
        _editButton.Enabled = selected;
        _removeButton.Enabled = selected;
    }

    private string? PromptForText(string title, string initial)
    {
        using Form form = new()
        {
            Text = title,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(440, 82),
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            TopMost = this.TopMost
        };

        TextBox input = new()
        {
            Text = initial,
            Location = new Point(8, 10),
            Width = 424,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        Button save = new()
        {
            Text = AppStrings.Get("ButtonValidate"),
            Location = new Point(264, 45),
            Size = new Size(80, 27),
            DialogResult = DialogResult.OK
        };

        Button cancel = new()
        {
            Text = AppStrings.Get("ButtonCancel"),
            Location = new Point(352, 45),
            Size = new Size(80, 27),
            DialogResult = DialogResult.Cancel
        };

        form.AcceptButton = save;
        form.CancelButton = cancel;
        form.Controls.AddRange(new Control[] { input, save, cancel });

        form.Shown += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };

        return form.ShowDialog(this) == DialogResult.OK
            ? input.Text
            : null;
    }
}
