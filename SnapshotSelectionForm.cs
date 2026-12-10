using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class SnapshotSelectionForm : Form
{
    private readonly Func<string, string> getText;
    private readonly IReadOnlyList<SnapshotCandidate> candidates;
    private readonly AppSettings settings;
    private readonly string theme;
    private readonly DataGridView grid = new();
    private bool hasSavedBounds;
    private readonly Label statusLabel = new();
    private bool updatingChecks;

    internal string? SnapshotPathToRestore { get; private set; }

    internal SnapshotSelectionForm(
        IReadOnlyList<SnapshotCandidate> candidates,
        Func<string, string> getText,
        AppSettings settings)
    {
        this.getText = getText;
        this.candidates = candidates;
        this.settings = settings;
        this.theme = settings.Theme;
        TopMost = settings.AlwaysOnTop;

        Text = getText("SnapshotSelectionTitle");
        Width = 1120;
        Height = 620;
        MinimumSize = new Size(800, 200);
        StartPosition = FormStartPosition.CenterScreen;
        RestoreSnapshotBounds();
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        Label description = new()
        {
            Text = getText("SnapshotSelectionDescription"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(10, 10, 10, 8)
        };

        grid.Dock = DockStyle.Fill;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.BackgroundColor = Color.FromArgb(235, 235, 235);
        grid.DefaultCellStyle.BackColor = Color.FromArgb(227, 227, 227);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(240, 240, 240);
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(188, 220, 244);
        grid.DefaultCellStyle.SelectionForeColor = SystemColors.ControlText;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.None;
        grid.ShowCellToolTips = true;

        grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Include",
            HeaderText = getText("SnapshotColumnInclude"),
            Width = 70,
            ThreeState = false,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Document",
            HeaderText = getText("SnapshotColumnDocument"),
            Width = 170,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Alias",
            HeaderText = getText("SnapshotColumnAlias"),
            Width = 140,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Application",
            HeaderText = getText("SnapshotColumnApplication"),
            Width = 140,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Window",
            HeaderText = getText("SnapshotColumnWindow"),
            Width = 250,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Path",
            HeaderText = getText("SnapshotColumnPath"),
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 250,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        foreach (SnapshotCandidateKind kind in Enum.GetValues<SnapshotCandidateKind>())
        {
            List<SnapshotCandidate> group = candidates
                .Where(candidate => candidate.Kind == kind)
                .OrderBy(
                    candidate => candidate.Kind == SnapshotCandidateKind.Document
                        ? candidate.ItemName
                        : candidate.WindowTitle,
                    StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(candidate => candidate.ProcessName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            if (group.Count == 0)
                continue;

            int sectionIndex = grid.Rows.Add(
                false,
                getText(kind == SnapshotCandidateKind.Document
                    ? "SnapshotDocumentsGroup"
                    : "SnapshotApplicationsGroup"),
                "",
                "",
                "",
                "");

            DataGridViewRow sectionRow = grid.Rows[sectionIndex];
            sectionRow.Tag = kind;
            sectionRow.ReadOnly = false;
            for (int columnIndex = 1; columnIndex < sectionRow.Cells.Count; columnIndex++)
                sectionRow.Cells[columnIndex].ReadOnly = true;
            sectionRow.Cells["Include"].ToolTipText = getText("SnapshotGroupToggleTooltip");
            sectionRow.DefaultCellStyle.Font = new Font(grid.Font, FontStyle.Bold);
            sectionRow.DefaultCellStyle.BackColor = SystemColors.Control;
            sectionRow.DefaultCellStyle.ForeColor = SystemColors.ControlText;

            foreach (SnapshotCandidate candidate in group)
            {
                string displayName = candidate.Kind == SnapshotCandidateKind.Document
                    ? candidate.ItemName
                    : getText("SnapshotApplicationOnly");

                string path = candidate.DocumentPath ?? candidate.ExecutablePath ?? string.Empty;
                string alias = GetCandidateAlias(candidate);

                int rowIndex = grid.Rows.Add(
                    false,
                    displayName,
                    alias,
                    candidate.ProcessName,
                    candidate.WindowTitle,
                    path);

                grid.Rows[rowIndex].Tag = candidate;
                grid.Rows[rowIndex].Cells["Path"].ToolTipText = path;
                grid.Rows[rowIndex].Cells["Window"].ToolTipText = candidate.WindowTitle;
            }
        }

        grid.RowPostPaint += (_, e) =>
        {
            if (e.RowIndex < 0 || grid.Rows[e.RowIndex].Tag is not SnapshotCandidateKind)
                return;

            using Pen separatorPen = new(grid.GridColor);
            int lineStartX = e.RowBounds.Left
                + grid.Columns["Include"].Width
                + grid.Columns["Document"].Width
                + grid.Columns["Alias"].Width
                + 8;
            int y = e.RowBounds.Top + (e.RowBounds.Height / 2);
            e.Graphics.DrawLine(separatorPen, lineStartX, y, e.RowBounds.Right - 4, y);
        };

        grid.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex == grid.Columns["Include"].Index)
                return;

            DataGridViewRow row = grid.Rows[e.RowIndex];
            if (row.Tag is SnapshotCandidateKind kind)
            {
                bool selected = row.Cells["Include"].Value is bool value && value;
                SetGroupChecked(kind, !selected);
            }
            else if (row.Tag is SnapshotCandidate)
            {
                bool selected = row.Cells["Include"].Value is bool value && value;
                row.Cells["Include"].Value = !selected;
            }
        };

        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty)
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };

        grid.CellValueChanged += (_, e) =>
        {
            if (updatingChecks || e.RowIndex < 0 || e.ColumnIndex != grid.Columns["Include"].Index)
                return;

            DataGridViewRow changedRow = grid.Rows[e.RowIndex];
            if (changedRow.Tag is SnapshotCandidateKind groupKind)
                SetGroupChecked(groupKind, changedRow.Cells["Include"].Value is bool groupChecked && groupChecked);
            else if (changedRow.Tag is SnapshotCandidate)
                UpdateGroupCheckboxes();

            UpdateStatus(candidates.Count);
        };
        grid.RowsAdded += (_, _) => UpdateStatus(candidates.Count);
        grid.RowsRemoved += (_, _) => UpdateStatus(candidates.Count);

        Button selectAllButton = new()
        {
            AutoSize = false,
            Size = new Size(36, 32),
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Image = LoadSnapshotIcon(IsDarkTheme ? "select_allb.png" : "select_all.png"),
            ImageAlign = ContentAlignment.MiddleCenter,
            AccessibleName = getText("SnapshotSelectAll")
        };

        Button deselectAllButton = new()
        {
            AutoSize = false,
            Size = new Size(36, 32),
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Image = LoadSnapshotIcon(IsDarkTheme ? "select_noneb.png" : "select_none.png"),
            ImageAlign = ContentAlignment.MiddleCenter,
            AccessibleName = getText("SnapshotDeselectAll")
        };

        Button invertButton = new()
        {
            AutoSize = false,
            Size = new Size(36, 32),
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Image = LoadSnapshotIcon(IsDarkTheme ? "invertb.png" : "invert.png"),
            ImageAlign = ContentAlignment.MiddleCenter,
            AccessibleName = getText("SnapshotInvertSelection")
        };

        Button copyButton = new()
        {
            AutoSize = false,
            Size = new Size(36, 32),
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Image = LoadSnapshotIcon(IsDarkTheme ? "snapshotb.png" : "snapshot.png"),
            ImageAlign = ContentAlignment.MiddleCenter,
            AccessibleName = getText("Snapshot")
        };

        Button manageButton = new()
        {
            AutoSize = false,
            Size = new Size(36, 32),
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Image = LoadSnapshotIcon(IsDarkTheme ? "snapmanageb.png" : "snapmanage.png"),
            ImageAlign = ContentAlignment.MiddleCenter,
            AccessibleName = getText("SnapshotManage")
        };

        Button closeButton = new()
        {
            AutoSize = false,
            Size = new Size(36, 32),
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Image = LoadSnapshotIcon(IsDarkTheme ? "cancelb.png" : "cancel.png"),
            ImageAlign = ContentAlignment.MiddleCenter,
            AccessibleName = getText("SnapshotClose"),
            DialogResult = DialogResult.Cancel
        };

        selectAllButton.Click += (_, _) => SetAllChecked(true);
        deselectAllButton.Click += (_, _) => SetAllChecked(false);
        invertButton.Click += (_, _) => InvertSelection();
        copyButton.Click += (_, _) => ConfirmSnapshotAction();
        manageButton.Click += (_, _) =>
        {
            using SnapshotManagementForm form = new(getText, settings, path => SnapshotPathToRestore = path);
            form.ShowDialog(this);

            if (!string.IsNullOrWhiteSpace(SnapshotPathToRestore))
                Close();
        };
        closeButton.Click += (_, _) => Close();

        statusLabel.AutoSize = true;
        statusLabel.Padding = new Padding(4, 8, 12, 8);

        ToolTip buttonToolTip = new()
        {
            ShowAlways = true
        };
        buttonToolTip.SetToolTip(selectAllButton, getText("SnapshotSelectAll"));
        buttonToolTip.SetToolTip(deselectAllButton, getText("SnapshotDeselectAll"));
        buttonToolTip.SetToolTip(invertButton, getText("SnapshotInvertSelection"));
        buttonToolTip.SetToolTip(copyButton, getText("Snapshot"));
        buttonToolTip.SetToolTip(manageButton, getText("SnapshotManage"));
        buttonToolTip.SetToolTip(closeButton, getText("SnapshotClose"));

        FlowLayoutPanel buttons = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(4),
            Margin = new Padding(0)
        };

        buttons.Controls.Add(selectAllButton);
        buttons.Controls.Add(deselectAllButton);
        buttons.Controls.Add(invertButton);
        buttons.Controls.Add(copyButton);
        buttons.Controls.Add(manageButton);
        buttons.Controls.Add(closeButton);

        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(description, 0, 0);
        layout.Controls.Add(grid, 0, 1);

        Panel footer = new()
        {
            Dock = DockStyle.Fill,
            Height = 48,
            MinimumSize = new Size(0, 48),
            MaximumSize = new Size(0, 48),
            Padding = new Padding(6)
        };

        statusLabel.Dock = DockStyle.Left;
        footer.Controls.Add(statusLabel);
        footer.Controls.Add(buttons);

        void PositionToolbar()
        {
            buttons.Left = Math.Max(statusLabel.Right + 16, (footer.ClientSize.Width - buttons.Width) / 2);
            buttons.Top = Math.Max(0, (footer.ClientSize.Height - buttons.Height) / 2);
        }

        footer.Resize += (_, _) => PositionToolbar();
        buttons.SizeChanged += (_, _) => PositionToolbar();
        statusLabel.SizeChanged += (_, _) => PositionToolbar();

        layout.Controls.Add(footer, 0, 2);

        Controls.Add(layout);
        RegisterOutsideGridMouseDown(this);
        ApplySnapshotTheme(footer);
        PositionToolbar();
        Shown += (_, _) =>
        {
            if (!hasSavedBounds)
                FitHeightToRows();
        };
        AcceptButton = copyButton;
        CancelButton = closeButton;

        UpdateStatus(candidates.Count);

        if (candidates.Count == 0)
        {
            MessageBox.Show(
                this,
                getText("SnapshotNoDocuments"),
                getText("SnapshotSelectionTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    private void RegisterOutsideGridMouseDown(Control control)
    {
        if (control == grid)
            return;

        control.MouseDown += (_, _) =>
        {
            if (grid.SelectedRows.Count > 0)
                grid.ClearSelection();
            grid.CurrentCell = null;
        };

        foreach (Control child in control.Controls)
            RegisterOutsideGridMouseDown(child);
    }

    private string GetCandidateAlias(SnapshotCandidate candidate)
    {
        string executablePath = candidate.ExecutablePath ?? candidate.ProcessName;
        try
        {
            executablePath = System.IO.Path.GetFullPath(executablePath);
        }
        catch
        {
            // Use the process name when the executable path is unavailable.
        }

        string key = executablePath.ToUpperInvariant() + "\n" + candidate.WindowTitle;
        return settings.CustomWindowNames.TryGetValue(key, out string? alias)
            && !string.IsNullOrWhiteSpace(alias)
                ? alias
                : string.Empty;
    }

    private void RestoreSnapshotBounds()
    {
        if (!settings.SnapshotWindowX.HasValue ||
            !settings.SnapshotWindowY.HasValue ||
            !settings.SnapshotWindowWidth.HasValue ||
            !settings.SnapshotWindowHeight.HasValue)
            return;

        Rectangle savedBounds = new(
            settings.SnapshotWindowX.Value,
            settings.SnapshotWindowY.Value,
            settings.SnapshotWindowWidth.Value,
            settings.SnapshotWindowHeight.Value);

        Screen? targetScreen = Screen.AllScreens.FirstOrDefault(screen =>
            screen.WorkingArea.IntersectsWith(savedBounds));
        if (targetScreen is null)
            return;

        Rectangle area = targetScreen.WorkingArea;
        int restoredWidth = Math.Clamp(savedBounds.Width, MinimumSize.Width, area.Width);
        int restoredHeight = Math.Clamp(savedBounds.Height, MinimumSize.Height, area.Height);
        int restoredX = Math.Clamp(savedBounds.X, area.Left, area.Right - restoredWidth);
        int restoredY = Math.Clamp(savedBounds.Y, area.Top, area.Bottom - restoredHeight);

        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(restoredX, restoredY, restoredWidth, restoredHeight);
        hasSavedBounds = true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel)
            return;

        Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        settings.SnapshotWindowX = bounds.X;
        settings.SnapshotWindowY = bounds.Y;
        settings.SnapshotWindowWidth = bounds.Width;
        settings.SnapshotWindowHeight = bounds.Height;
        settings.Save();
    }

    private void FitHeightToRows()
    {
        int nonGridClientHeight = ClientSize.Height - grid.Height;
        int desiredGridHeight = grid.ColumnHeadersHeight
            + grid.Rows.Cast<DataGridViewRow>().Where(row => row.Visible).Sum(row => row.Height)
            + 4;
        int desiredClientHeight = nonGridClientHeight + desiredGridHeight;
        Rectangle workingArea = Screen.FromControl(this).WorkingArea;
        int nonClientHeight = Height - ClientSize.Height;
        int maxClientHeight = Math.Max(200, workingArea.Height - nonClientHeight - 20);
        ClientSize = new Size(ClientSize.Width, Math.Min(desiredClientHeight, maxClientHeight));
        Location = new Point(
            workingArea.Left + (workingArea.Width - Width) / 2,
            workingArea.Top + (workingArea.Height - Height) / 2);
    }

    private bool IsDarkTheme =>
        string.Equals(theme, AppTheme.Dark, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(theme, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase);

    private void ApplySnapshotTheme(Control footer)
    {
        Color formBack;
        Color formFore;
        Color gridBack;
        Color cellBack;
        Color cellFore;
        Color selectionBack;
        Color selectionFore;
        bool useVisualHeaders;

        if (string.Equals(theme, AppTheme.White, StringComparison.OrdinalIgnoreCase))
        {
            formBack = SystemColors.Control;
            formFore = SystemColors.ControlText;
            gridBack = SystemColors.Window;
            cellBack = SystemColors.Window;
            cellFore = SystemColors.WindowText;
            selectionBack = SystemColors.Highlight;
            selectionFore = SystemColors.HighlightText;
            useVisualHeaders = true;
        }
        else if (string.Equals(theme, AppTheme.Dark, StringComparison.OrdinalIgnoreCase))
        {
            formBack = AppTheme.DarkBackColor;
            formFore = AppTheme.DarkForeColor;
            gridBack = AppTheme.DarkBackColor;
            cellBack = AppTheme.DarkGridBackColor;
            cellFore = AppTheme.DarkForeColor;
            selectionBack = AppTheme.DarkSelectionBackColor;
            selectionFore = AppTheme.DarkForeColor;
            useVisualHeaders = false;
        }
        else if (string.Equals(theme, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase))
        {
            formBack = AppTheme.DraculaBackColor;
            formFore = AppTheme.DraculaForeColor;
            gridBack = AppTheme.DraculaBackColor;
            cellBack = AppTheme.DraculaBackColor;
            cellFore = AppTheme.DraculaWindowColor;
            selectionBack = AppTheme.DraculaSelectionColor;
            selectionFore = AppTheme.DraculaBackColor;
            useVisualHeaders = false;
        }
        else
        {
            formBack = Color.FromArgb(225, 225, 225);
            formFore = SystemColors.ControlText;
            gridBack = Color.FromArgb(235, 235, 235);
            cellBack = Color.FromArgb(227, 227, 227);
            cellFore = SystemColors.ControlText;
            selectionBack = Color.FromArgb(188, 220, 244);
            selectionFore = SystemColors.ControlText;
            useVisualHeaders = false;
        }

        BackColor = formBack;
        ForeColor = formFore;
        footer.BackColor = formBack;
        statusLabel.ForeColor = formFore;

        grid.BackgroundColor = gridBack;
        grid.DefaultCellStyle.BackColor = cellBack;
        grid.DefaultCellStyle.ForeColor = cellFore;
        grid.DefaultCellStyle.SelectionBackColor = selectionBack;
        grid.DefaultCellStyle.SelectionForeColor = selectionFore;
        grid.EnableHeadersVisualStyles = useVisualHeaders;
        grid.AlternatingRowsDefaultCellStyle.BackColor = theme switch
        {
            var value when string.Equals(value, AppTheme.Dark, StringComparison.OrdinalIgnoreCase) => Color.FromArgb(52, 55, 60),
            var value when string.Equals(value, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase) => Color.FromArgb(48, 50, 62),
            var value when string.Equals(value, AppTheme.White, StringComparison.OrdinalIgnoreCase) => Color.FromArgb(245, 245, 245),
            _ => Color.FromArgb(240, 240, 240)
        };
        grid.GridColor = theme switch
        {
            var value when string.Equals(value, AppTheme.Dark, StringComparison.OrdinalIgnoreCase) => Color.FromArgb(90, 90, 90),
            var value when string.Equals(value, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase) => Color.FromArgb(80, 82, 100),
            var value when string.Equals(value, AppTheme.White, StringComparison.OrdinalIgnoreCase) => Color.FromArgb(190, 190, 190),
            _ => Color.FromArgb(190, 190, 190)
        };

        if (!useVisualHeaders)
        {
            grid.ColumnHeadersDefaultCellStyle.BackColor = formBack;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = formFore;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = formBack;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = formFore;
        }

        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.Tag is SnapshotCandidateKind)
            {
                Color processColor = string.Equals(theme, AppTheme.Dark, StringComparison.OrdinalIgnoreCase)
                    ? AppTheme.DarkProcessColor
                    : string.Equals(theme, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase)
                        ? AppTheme.DraculaProcessColor
                        : formFore;

                row.DefaultCellStyle.BackColor = formBack;
                row.DefaultCellStyle.ForeColor = processColor;
                row.DefaultCellStyle.SelectionBackColor = string.Equals(theme, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase)
                    ? AppTheme.DraculaSelectionColor
                    : string.Equals(theme, AppTheme.Dark, StringComparison.OrdinalIgnoreCase)
                        ? AppTheme.DarkSelectionBackColor
                        : formBack;
                row.DefaultCellStyle.SelectionForeColor = string.Equals(theme, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase)
                    ? AppTheme.DraculaBackColor
                    : formFore;
            }
        }

        foreach (Control control in footer.Controls)
        {
            control.BackColor = formBack;
            if (control is FlowLayoutPanel panel)
            {
                foreach (Control child in panel.Controls)
                {
                    child.BackColor = formBack;
                    child.ForeColor = formFore;
                    if (child is Button button)
                        button.UseVisualStyleBackColor = false;
                }
            }
        }
    }

    private static Image LoadSnapshotIcon(string fileName)
    {
        string resourceName = $"CloseAllApps.{fileName}";
        using Stream? stream = typeof(SnapshotSelectionForm).Assembly
            .GetManifestResourceStream(resourceName);

        if (stream is null)
            throw new InvalidOperationException($"Ressource introuvable : {resourceName}");

        using Image source = Image.FromStream(stream);
        Bitmap icon = new(20, 20);
        using Graphics graphics = Graphics.FromImage(icon);
        graphics.Clear(Color.Transparent);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
        graphics.DrawImage(source, new Rectangle(0, 0, 20, 20));
        return icon;
    }

    private void SetAllChecked(bool value)
    {
        updatingChecks = true;
        try
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.Tag is SnapshotCandidate || row.Tag is SnapshotCandidateKind)
                    row.Cells["Include"].Value = value;
            }
        }
        finally
        {
            updatingChecks = false;
        }

        UpdateStatus(candidates.Count);
    }

    private void SetGroupChecked(SnapshotCandidateKind kind, bool value)
    {
        updatingChecks = true;
        try
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.Tag is SnapshotCandidate candidate && candidate.Kind == kind)
                    row.Cells["Include"].Value = value;
            }

            DataGridViewRow? groupRow = grid.Rows
                .Cast<DataGridViewRow>()
                .FirstOrDefault(row => row.Tag is SnapshotCandidateKind rowKind && rowKind == kind);

            if (groupRow != null)
                groupRow.Cells["Include"].Value = value;
        }
        finally
        {
            updatingChecks = false;
        }

        UpdateStatus(candidates.Count);
    }

    private void UpdateGroupCheckboxes()
    {
        updatingChecks = true;
        try
        {
            foreach (SnapshotCandidateKind kind in Enum.GetValues<SnapshotCandidateKind>())
            {
                List<DataGridViewRow> groupRows = grid.Rows
                    .Cast<DataGridViewRow>()
                    .Where(row => row.Tag is SnapshotCandidate candidate && candidate.Kind == kind)
                    .ToList();

                DataGridViewRow? header = grid.Rows
                    .Cast<DataGridViewRow>()
                    .FirstOrDefault(row => row.Tag is SnapshotCandidateKind rowKind && rowKind == kind);

                if (header != null && groupRows.Count > 0)
                    header.Cells["Include"].Value = groupRows.All(row => row.Cells["Include"].Value is bool selected && selected);
            }
        }
        finally
        {
            updatingChecks = false;
        }
    }

    private void InvertSelection()
    {
        updatingChecks = true;
        try
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.Tag is SnapshotCandidate)
                    row.Cells["Include"].Value = !(row.Cells["Include"].Value is bool selected && selected);
            }
        }
        finally
        {
            updatingChecks = false;
        }

        UpdateGroupCheckboxes();
        UpdateStatus(candidates.Count);
    }

    private void ConfirmSnapshotAction()
    {
        List<SnapshotCandidate> selectedCandidates = grid.Rows
            .Cast<DataGridViewRow>()
            .Where(row =>
                row.Tag is SnapshotCandidate &&
                row.Cells["Include"].Value is bool selected &&
                selected)
            .Select(row => (SnapshotCandidate)row.Tag!)
            .ToList();

        if (selectedCandidates.Count == 0)
        {
            MessageBox.Show(
                this,
                getText("SnapshotNoSelection"),
                getText("SnapshotSelectionTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        List<SnapshotCandidate> selectedApplications = selectedCandidates
            .Where(candidate => candidate.Kind == SnapshotCandidateKind.Application)
            .ToList();

        if (selectedApplications.Count > 0)
        {
            string warning = getText("SnapshotApplicationRestoreWarning");
            bool hasOtherIdentifiedDocuments = selectedApplications.Any(application =>
                candidates.Any(candidate =>
                    candidate.Kind == SnapshotCandidateKind.Document &&
                    string.Equals(candidate.ProcessName, application.ProcessName, StringComparison.OrdinalIgnoreCase)));

            if (hasOtherIdentifiedDocuments)
                warning += Environment.NewLine + Environment.NewLine + getText("SnapshotUnidentifiedDocumentWarning");

            if (MessageBox.Show(
                this,
                warning,
                getText("SnapshotRestoreWarningTitle"),
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning) != DialogResult.OK)
            {
                return;
            }
        }

        using SnapshotNameForm nameForm = new(
            getText,
            SnapshotService.GetSuggestedName(),
            this);

        if (nameForm.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            string snapshotPath = SnapshotService.Create(selectedCandidates, nameForm.SnapshotName);
            MessageBox.Show(
                this,
                string.Format(getText("SnapshotCreated"), snapshotPath),
                getText("SnapshotSelectionTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                string.Format(getText("SnapshotCreateError"), ex.Message),
                getText("SnapshotCreateErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }


    private void CopySelectedPaths()
    {
        List<string> paths = grid.Rows
            .Cast<DataGridViewRow>()
            .Where(row =>
                row.Tag is SnapshotCandidate &&
                row.Cells["Include"].Value is bool selected &&
                selected)
            .Select(row => row.Cells["Path"].Value?.ToString())
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Cast<string>()
            .ToList();

        if (paths.Count == 0)
        {
            MessageBox.Show(
                this,
                getText("SnapshotNoSelection"),
                getText("SnapshotSelectionTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        List<SnapshotCandidate> selectedCandidates = grid.Rows
            .Cast<DataGridViewRow>()
            .Where(row =>
                row.Tag is SnapshotCandidate &&
                row.Cells["Include"].Value is bool selected &&
                selected)
            .Select(row => (SnapshotCandidate)row.Tag!)
            .ToList();

        List<SnapshotCandidate> selectedApplications = selectedCandidates
            .Where(candidate => candidate.Kind == SnapshotCandidateKind.Application)
            .ToList();

        if (selectedApplications.Count > 0)
        {
            string warning = getText("SnapshotApplicationRestoreWarning");

            bool hasOtherIdentifiedDocuments = selectedApplications.Any(application =>
                candidates.Any(candidate =>
                    candidate.Kind == SnapshotCandidateKind.Document &&
                    string.Equals(
                        candidate.ProcessName,
                        application.ProcessName,
                        StringComparison.OrdinalIgnoreCase)));

            if (hasOtherIdentifiedDocuments)
            {
                warning += Environment.NewLine + Environment.NewLine
                    + getText("SnapshotUnidentifiedDocumentWarning");
            }

            DialogResult result = MessageBox.Show(
                this,
                warning,
                getText("SnapshotRestoreWarningTitle"),
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning);

            if (result != DialogResult.OK)
                return;
        }

        Clipboard.SetText(string.Join(Environment.NewLine, paths));

        MessageBox.Show(
            this,
            string.Format(getText("SnapshotPathsCopied"), paths.Count),
            getText("SnapshotSelectionTitle"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void UpdateStatus(int total)
    {
        int selected = grid.Rows
            .Cast<DataGridViewRow>()
            .Count(row =>
                row.Tag is SnapshotCandidate &&
                row.Cells["Include"].Value is bool value &&
                value);

        statusLabel.Text = string.Format(
            getText("SnapshotSelectedCount"),
            selected,
            total);
    }
}
