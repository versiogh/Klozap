using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class SnapshotSelectionForm : Form
{
    private readonly Func<string, string> getText;
    private readonly IReadOnlyList<SnapshotCandidate> candidates;
    private readonly DataGridView grid = new();
    private readonly Label statusLabel = new();

    internal SnapshotSelectionForm(
        IReadOnlyList<SnapshotCandidate> candidates,
        Func<string, string> getText)
    {
        this.getText = getText;
        this.candidates = candidates;

        Text = getText("SnapshotSelectionTitle");
        Width = 1120;
        Height = 620;
        MinimumSize = new Size(800, 420);
        StartPosition = FormStartPosition.CenterScreen;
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
            Name = "Application",
            HeaderText = getText("SnapshotColumnApplication"),
            Width = 150,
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
                "");

            DataGridViewRow sectionRow = grid.Rows[sectionIndex];
            sectionRow.Tag = kind;
            sectionRow.ReadOnly = true;
            sectionRow.DefaultCellStyle.Font = new Font(grid.Font, FontStyle.Bold);
            sectionRow.DefaultCellStyle.BackColor = SystemColors.Control;
            sectionRow.DefaultCellStyle.ForeColor = SystemColors.ControlText;

            foreach (SnapshotCandidate candidate in group)
            {
                string displayName = candidate.Kind == SnapshotCandidateKind.Document
                    ? candidate.ItemName
                    : getText("SnapshotApplicationOnly");

                string path = candidate.DocumentPath ?? candidate.ExecutablePath ?? string.Empty;

                int rowIndex = grid.Rows.Add(
                    true,
                    displayName,
                    candidate.ProcessName,
                    candidate.WindowTitle,
                    path);

                grid.Rows[rowIndex].Tag = candidate;
                grid.Rows[rowIndex].Cells["Path"].ToolTipText = path;
                grid.Rows[rowIndex].Cells["Window"].ToolTipText = candidate.WindowTitle;
            }
        }

        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty)
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };

        grid.CellValueChanged += (_, _) => UpdateStatus(candidates.Count);
        grid.RowsAdded += (_, _) => UpdateStatus(candidates.Count);
        grid.RowsRemoved += (_, _) => UpdateStatus(candidates.Count);

        Button selectAllButton = new()
        {
            Text = getText("SnapshotSelectAll"),
            AutoSize = true
        };

        Button deselectAllButton = new()
        {
            Text = getText("SnapshotDeselectAll"),
            AutoSize = true
        };

        Button copyButton = new()
        {
            Text = getText("SnapshotCopyPaths"),
            AutoSize = true
        };

        Button closeButton = new()
        {
            Text = getText("SnapshotClose"),
            AutoSize = true,
            DialogResult = DialogResult.Cancel
        };

        selectAllButton.Click += (_, _) => SetAllChecked(true);
        deselectAllButton.Click += (_, _) => SetAllChecked(false);
        copyButton.Click += (_, _) => CopySelectedPaths();
        closeButton.Click += (_, _) => Close();

        statusLabel.AutoSize = true;
        statusLabel.Padding = new Padding(10, 8, 10, 8);

        FlowLayoutPanel buttons = new()
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(8),
            BackColor = Color.FromArgb(225, 225, 225)
        };

        buttons.Controls.Add(selectAllButton);
        buttons.Controls.Add(deselectAllButton);
        buttons.Controls.Add(copyButton);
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
            AutoSize = true
        };

        statusLabel.Dock = DockStyle.Left;
        buttons.Dock = DockStyle.Right;
        footer.Controls.Add(statusLabel);
        footer.Controls.Add(buttons);
        layout.Controls.Add(footer, 0, 2);

        Controls.Add(layout);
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

    private void SetAllChecked(bool value)
    {
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.Tag is SnapshotCandidate)
                row.Cells["Include"].Value = value;
        }

        UpdateStatus(grid.Rows.Count);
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
