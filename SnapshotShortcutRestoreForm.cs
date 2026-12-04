using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class SnapshotShortcutRestoreForm : Form
{
    private readonly string snapshotPath;
    private readonly AppSettings settings;
    private bool restoreStarted;

    private SnapshotShortcutRestoreForm(string snapshotPath, AppSettings settings)
    {
        this.snapshotPath = snapshotPath;
        this.settings = settings;

        Text = Program.AppName;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ClientSize = new Size(460, 100);
        TopMost = settings.AlwaysOnTop;

        Label statusLabel = new()
        {
            Dock = DockStyle.Fill,
            Text = AppStrings.Get("SnapshotShortcutStarting"),
            TextAlign = ContentAlignment.MiddleCenter,
            Padding = new Padding(16)
        };
        Controls.Add(statusLabel);

        Shown += async (_, _) => await RestoreSnapshotAsync();
    }

    internal static void Run(string snapshotPath, AppSettings settings)
    {
        Application.Run(new SnapshotShortcutRestoreForm(snapshotPath, settings));
    }

    private async Task RestoreSnapshotAsync()
    {
        if (restoreStarted)
            return;

        restoreStarted = true;

        try
        {
            if (string.IsNullOrWhiteSpace(snapshotPath) || !File.Exists(snapshotPath))
            {
                MessageBox.Show(
                    string.Format(AppStrings.Get("SnapshotShortcutFileMissing"), snapshotPath),
                    AppStrings.Get("SnapshotRestoreResultTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            SnapshotValidationResult validation = SnapshotRestoreService.LoadAndValidate(snapshotPath);
            string confirmation = AppStrings.Get("SnapshotRestoreConfirmMessage");

            if (validation.Warnings.Count > 0)
            {
                confirmation += Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine, validation.Warnings.Select(warning => "• " + warning));
            }

            DialogResult answer = MessageBox.Show(
                this,
                confirmation,
                AppStrings.Get("SnapshotRestoreConfirmTitle"),
                MessageBoxButtons.YesNo,
                validation.Warnings.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question);

            if (answer != DialogResult.Yes)
                return;

            SnapshotRestoreExecutionResult result = await ActivityIndicatorForm.RunAsync(
                this,
                AppStrings.Get("ActivityRestoringSnapshot"),
                async () =>
                {
                    HashSet<IntPtr> existingWindowHandles = SnapshotWindowRestorer.CaptureExistingWindowHandles();
                    SnapshotRestoreExecutionResult execution = SnapshotRestoreService.StartEntries(validation.Snapshot);
                    await SnapshotWindowRestorer.RestoreNewWindowsAsync(validation.Snapshot, existingWindowHandles);
                    return execution;
                });

            List<string> details = result.Items.Select(item => item.Ignored
                ? string.Format(AppStrings.Get("SnapshotRestoreItemIgnored"), item.Description)
                : item.Started
                    ? string.Format(AppStrings.Get("SnapshotRestoreItemSuccess"), item.Description)
                    : string.Format(AppStrings.Get("SnapshotRestoreItemFailure"), item.Description, item.Error ?? string.Empty))
                .ToList();

            string summary = string.Format(
                AppStrings.Get("SnapshotRestoreResultSummary"),
                result.StartedCount,
                result.FailedCount,
                result.IgnoredCount);

            string message = result.Items.Count == 0
                ? AppStrings.Get("SnapshotRestoreNoActions")
                : string.Format(
                    AppStrings.Get("SnapshotRestoreResultDetails"),
                    summary,
                    string.Join(Environment.NewLine, details));

            MessageBox.Show(
                this,
                message,
                AppStrings.Get("SnapshotRestoreResultTitle"),
                MessageBoxButtons.OK,
                result.FailedCount > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                string.Format(AppStrings.Get("SnapshotManageValidationError"), ex.Message),
                AppStrings.Get("SnapshotManageErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            Close();
        }
    }
}
