using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class SnapshotManagementForm : Form
{
    private readonly Func<string, string> getText;
    private readonly AppSettings settings;
    private readonly ListView snapshotsList = new();
    private readonly Label statusLabel = new();
    private readonly Button deleteButton = new();
    private readonly Button editButton = new();
    private readonly Button restoreButton = new();
    private readonly Button shortcutButton = new();
    private readonly ToolTip buttonToolTip = new() { ShowAlways = true };
    private readonly string theme;

    internal SnapshotManagementForm(Func<string, string> getText, AppSettings settings)
    {
        this.getText = getText;
        this.settings = settings;
        theme = settings.Theme;
        TopMost = settings.AlwaysOnTop;

        Text = getText("SnapshotManageTitle");
        Width = 760;
        Height = 440;
        MinimumSize = new Size(560, 300);
        StartPosition = FormStartPosition.CenterParent;
        RestoreManagementBounds();
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        Label description = new()
        {
            Text = getText("SnapshotManageDescription"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(10, 10, 10, 8)
        };

        snapshotsList.Dock = DockStyle.Fill;
        snapshotsList.View = View.Details;
        snapshotsList.FullRowSelect = true;
        snapshotsList.MultiSelect = true;
        snapshotsList.HideSelection = false;
        snapshotsList.Columns.Add(getText("SnapshotManageColumnName"), 390);
        snapshotsList.Columns.Add(getText("SnapshotManageColumnDate"), 155);
        snapshotsList.Columns.Add(getText("SnapshotManageColumnSize"), 90);
        snapshotsList.SelectedIndexChanged += (_, _) => UpdateButtons();
        snapshotsList.DoubleClick += (_, _) => { };

        statusLabel.AutoSize = true;
        statusLabel.Padding = new Padding(4, 8, 12, 8);

        ConfigureIconButton(editButton, "edit.png", "editb.png", getText("SnapshotManageEditTooltip"));
        editButton.AccessibleName = getText("SnapshotManageEdit");
        editButton.Enabled = false;
        editButton.Click += (_, _) => EditSelectedSnapshot();

        ConfigureIconButton(deleteButton, "minus.png", "minusb.png", getText("SnapshotManageDeleteTooltip"));
        deleteButton.AccessibleName = getText("SnapshotManageDelete");
        deleteButton.Enabled = false;
        deleteButton.Click += (_, _) => DeleteSelectedSnapshots();

        ConfigureIconButton(restoreButton, "restore.png", "restoreb.png", getText("SnapshotManageRestoreTooltip"));
        restoreButton.AccessibleName = getText("SnapshotManageRestore");
        restoreButton.Enabled = false;
        restoreButton.Click += async (_, _) => await RestoreSelectedSnapshotAsync();

        ConfigureIconButton(shortcutButton, "link.png", "linkb.png", getText("SnapshotManageShortcutTooltip"));
        shortcutButton.AccessibleName = getText("SnapshotManageShortcut");
        shortcutButton.Enabled = false;
        shortcutButton.Click += (_, _) => CreateSnapshotShortcut();

        Button cancelButton = new() { DialogResult = DialogResult.Cancel };
        ConfigureIconButton(cancelButton, "cancel.png", "cancelb.png", getText("SnapshotManageCloseTooltip"));
        cancelButton.AccessibleName = getText("SnapshotClose");
        cancelButton.Click += (_, _) => Close();

        FormClosed += (_, _) =>
        {
            foreach (Button button in new[] { editButton, deleteButton, restoreButton, shortcutButton, cancelButton })
                button.Image?.Dispose();
            buttonToolTip.Dispose();
        };

        FlowLayoutPanel buttons = new()
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(4),
            Margin = new Padding(0)
        };
        buttons.Controls.Add(editButton);
        buttons.Controls.Add(deleteButton);
        buttons.Controls.Add(restoreButton);
        buttons.Controls.Add(shortcutButton);
        buttons.Controls.Add(cancelButton);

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
        layout.Controls.Add(snapshotsList, 0, 1);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);

        ApplyTheme(description, footer, buttons);
        AcceptButton = cancelButton;
        CancelButton = cancelButton;
        RefreshSnapshots();
    }

        private void ConfigureIconButton(Button button, string lightIcon, string darkIcon, string tooltip)
    {
        bool darkTheme = theme is AppTheme.Dark or AppTheme.Dracula;
        string resourceName = $"CloseAllApps.{(darkTheme ? darkIcon : lightIcon)}";

        using Stream? stream = typeof(SnapshotManagementForm).Assembly.GetManifestResourceStream(resourceName);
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
        buttonToolTip.SetToolTip(button, tooltip);
    }

private void RestoreManagementBounds()
    {
        if (!settings.SnapshotManagementWindowX.HasValue ||
            !settings.SnapshotManagementWindowY.HasValue ||
            !settings.SnapshotManagementWindowWidth.HasValue ||
            !settings.SnapshotManagementWindowHeight.HasValue)
        {
            return;
        }

        Rectangle savedBounds = new(
            settings.SnapshotManagementWindowX.Value,
            settings.SnapshotManagementWindowY.Value,
            settings.SnapshotManagementWindowWidth.Value,
            settings.SnapshotManagementWindowHeight.Value);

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
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel)
            return;

        Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        settings.SnapshotManagementWindowX = bounds.X;
        settings.SnapshotManagementWindowY = bounds.Y;
        settings.SnapshotManagementWindowWidth = bounds.Width;
        settings.SnapshotManagementWindowHeight = bounds.Height;
        settings.Save();
    }

    private void RefreshSnapshots()
    {
        snapshotsList.BeginUpdate();
        try
        {
            snapshotsList.Items.Clear();
            Directory.CreateDirectory(SnapshotService.SnapshotFolder);

            foreach (FileInfo file in new DirectoryInfo(SnapshotService.SnapshotFolder)
                .EnumerateFiles("*.json")
                .OrderByDescending(file => file.LastWriteTime))
            {
                ListViewItem item = new(file.Name) { Tag = file.FullName };
                item.SubItems.Add(file.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
                item.SubItems.Add(FormatSize(file.Length));
                item.ToolTipText = file.FullName;
                snapshotsList.Items.Add(item);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                string.Format(getText("SnapshotManageListError"), ex.Message),
                getText("SnapshotManageErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            snapshotsList.EndUpdate();
        }

        statusLabel.Text = snapshotsList.Items.Count == 0
            ? getText("SnapshotManageEmpty")
            : string.Format(getText("SnapshotManageCount"), snapshotsList.Items.Count);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        int selectedCount = snapshotsList.SelectedItems.Count;
        editButton.Enabled = selectedCount == 1;
        deleteButton.Enabled = selectedCount > 0;
        restoreButton.Enabled = selectedCount == 1;
        shortcutButton.Enabled = selectedCount == 1;
    }

    private async Task RestoreSelectedSnapshotAsync()
    {
        if (snapshotsList.SelectedItems.Count != 1)
            return;

        string path = snapshotsList.SelectedItems[0].Tag?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            SnapshotValidationResult validation = SnapshotRestoreService.LoadAndValidate(path);
            string confirmation = getText("SnapshotRestoreConfirmMessage");

            if (validation.Warnings.Count > 0)
            {
                confirmation += Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine, validation.Warnings.Select(warning => "• " + warning));
            }

            DialogResult answer = MessageBox.Show(
                this,
                confirmation,
                getText("SnapshotRestoreConfirmTitle"),
                MessageBoxButtons.YesNo,
                validation.Warnings.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question);

            if (answer != DialogResult.Yes)
                return;

            restoreButton.Enabled = false;
            SnapshotRestoreExecutionResult result = await ActivityIndicatorForm.RunAsync(
                this,
                getText("ActivityRestoringSnapshot"),
                async () =>
                {
                    HashSet<IntPtr> existingWindowHandles = SnapshotWindowRestorer.CaptureExistingWindowHandles();
                    SnapshotRestoreExecutionResult execution = SnapshotRestoreService.StartEntries(validation.Snapshot);
                    await SnapshotWindowRestorer.RestoreNewWindowsAsync(validation.Snapshot, existingWindowHandles);
                    return execution;
                });

            List<string> details = result.Items.Select(item => item.Ignored
                ? string.Format(getText("SnapshotRestoreItemIgnored"), item.Description)
                : item.Started
                    ? string.Format(getText("SnapshotRestoreItemSuccess"), item.Description)
                    : string.Format(getText("SnapshotRestoreItemFailure"), item.Description, item.Error ?? string.Empty))
                .ToList();

            string summary = string.Format(
                getText("SnapshotRestoreResultSummary"),
                result.StartedCount,
                result.FailedCount,
                result.IgnoredCount);

            string message = result.Items.Count == 0
                ? getText("SnapshotRestoreNoActions")
                : string.Format(
                    getText("SnapshotRestoreResultDetails"),
                    summary,
                    string.Join(Environment.NewLine, details));

            MessageBox.Show(
                this,
                message,
                getText("SnapshotRestoreResultTitle"),
                MessageBoxButtons.OK,
                result.FailedCount > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);

            // Refresh the owning main window only after the user dismisses
            // the restoration result dialog.
            if (Owner is MainForm mainForm && !mainForm.IsDisposed)
                mainForm.RefreshApps();
        }
        catch (Exception ex)
        {
            // La fenêtre peut avoir été fermée pendant l'attente de création des fenêtres restaurées.
            if (!IsDisposed && !Disposing && IsHandleCreated)
            {
                MessageBox.Show(
                    this,
                    string.Format(getText("SnapshotManageValidationError"), ex.Message),
                    getText("SnapshotManageErrorTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
        finally
        {
            if (!IsDisposed && !Disposing)
                UpdateButtons();
        }
    }

    private void EditSelectedSnapshot()
    {
        if (snapshotsList.SelectedItems.Count != 1)
            return;

        ListViewItem selected = snapshotsList.SelectedItems[0];
        string path = selected.Tag?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            RefreshSnapshots();
            return;
        }

        string currentName = Path.GetFileNameWithoutExtension(path);
        using SnapshotNameForm nameForm = new(getText, currentName, this, path);
        if (nameForm.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            string renamedPath = SnapshotService.Rename(path, nameForm.SnapshotName);
            RefreshSnapshots();

            foreach (ListViewItem item in snapshotsList.Items)
            {
                if (string.Equals(item.Tag?.ToString(), renamedPath, StringComparison.OrdinalIgnoreCase))
                {
                    item.Selected = true;
                    item.Focused = true;
                    item.EnsureVisible();
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                string.Format(getText("SnapshotManageRenameError"), ex.Message),
                getText("SnapshotManageErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void CreateSnapshotShortcut()
    {
        if (snapshotsList.SelectedItems.Count != 1)
            return;

        string snapshotPath = snapshotsList.SelectedItems[0].Tag?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(snapshotPath) || !File.Exists(snapshotPath))
        {
            MessageBox.Show(
                this,
                string.Format(getText("SnapshotShortcutFileMissing"), snapshotPath),
                getText("SnapshotManageErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            RefreshSnapshots();
            return;
        }

        string snapshotName = Path.GetFileNameWithoutExtension(snapshotPath);
        string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        using SaveFileDialog dialog = new()
        {
            Title = getText("SnapshotShortcutSaveTitle"),
            FileName = snapshotName + ".lnk",
            InitialDirectory = Directory.Exists(desktopPath) ? desktopPath : SnapshotService.SnapshotFolder,
            DefaultExt = "lnk",
            AddExtension = true,
            Filter = "Windows shortcut (*.lnk)|*.lnk",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        object? shell = null;
        object? shortcut = null;
        try
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
                throw new InvalidOperationException("WScript.Shell is unavailable.");

            shell = Activator.CreateInstance(shellType);
            if (shell is null)
                throw new InvalidOperationException("Unable to initialize WScript.Shell.");

            dynamic shellObject = shell;
            shortcut = shellObject.CreateShortcut(dialog.FileName);
            dynamic shortcutObject = shortcut;

            shortcutObject.TargetPath = Application.ExecutablePath;
            shortcutObject.Arguments = "--restore-snapshot \"" + Path.GetFullPath(snapshotPath) + "\"";
            shortcutObject.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath)!;
            shortcutObject.IconLocation = Application.ExecutablePath + ",0";
            shortcutObject.Description = string.Format(getText("SnapshotShortcutDescription"), snapshotName);
            shortcutObject.Save();

            MessageBox.Show(
                this,
                getText("ShortcutCreated"),
                Program.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                string.Format(getText("ShortcutCreateError"), ex.Message),
                getText("ShortcutErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            if (shortcut is not null && System.Runtime.InteropServices.Marshal.IsComObject(shortcut))
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    private void DeleteSelectedSnapshots()
    {
        if (snapshotsList.SelectedItems.Count == 0)
            return;

        List<(string Path, string Name)> selectedSnapshots = snapshotsList.SelectedItems
            .Cast<ListViewItem>()
            .Select(item => (Path: item.Tag?.ToString() ?? string.Empty, Name: item.Text))
            .Where(item => !string.IsNullOrWhiteSpace(item.Path))
            .ToList();

        if (selectedSnapshots.Count == 0)
        {
            RefreshSnapshots();
            return;
        }

        string confirmation = selectedSnapshots.Count == 1
            ? string.Format(getText("SnapshotManageDeleteConfirm"), selectedSnapshots[0].Name)
            : string.Format(getText("SnapshotManageDeleteMultipleConfirm"), selectedSnapshots.Count);

        if (MessageBox.Show(
            this,
            confirmation,
            getText("SnapshotManageDeleteTitle"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        List<string> failures = new();
        foreach ((string path, string name) in selectedSnapshots)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
                else
                    failures.Add($"{name}: {getText("SnapshotManageDeleteSourceMissing")}");
            }
            catch (Exception ex)
            {
                failures.Add($"{name}: {ex.Message}");
            }
        }

        RefreshSnapshots();

        if (failures.Count > 0)
        {
            MessageBox.Show(
                this,
                string.Format(getText("SnapshotManageDeleteError"), string.Join(Environment.NewLine, failures)),
                getText("SnapshotManageErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private static string FormatSize(long bytes) =>
        bytes < 1024 ? $"{bytes} B" :
        bytes < 1024 * 1024 ? $"{bytes / 1024d:0.0} KB" :
        $"{bytes / (1024d * 1024d):0.0} MB";

    private void ApplyTheme(Control description, Control footer, Control buttons)
    {
        bool white = string.Equals(theme, AppTheme.White, StringComparison.OrdinalIgnoreCase);
        bool dark = string.Equals(theme, AppTheme.Dark, StringComparison.OrdinalIgnoreCase);
        bool dracula = string.Equals(theme, AppTheme.Dracula, StringComparison.OrdinalIgnoreCase);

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
        snapshotsList.BackColor = listBack;
        snapshotsList.ForeColor = listFore;
        snapshotsList.BorderStyle = BorderStyle.FixedSingle;

        foreach (Control control in buttons.Controls)
        {
            control.BackColor = formBack;
            control.ForeColor = formFore;
        }
    }
}
