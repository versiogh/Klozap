using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CloseAllApps;

/// <summary>
/// Affiche un indicateur réutilisable pendant une opération asynchrone.
/// </summary>
internal sealed class ActivityIndicatorForm : Form
{
    private const int MinimumDisplayMilliseconds = 300;

    private ActivityIndicatorForm(string message, Form? owner)
    {
        Text = AppStrings.Get("ActivityWindowTitle");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        ShowInTaskbar = false;
        StartPosition = owner is null ? FormStartPosition.CenterScreen : FormStartPosition.Manual;
        TopMost = owner?.TopMost ?? true;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(360, 92);
        Padding = new Padding(14);
        if (owner is not null)
            Font = owner.Font;

        Label messageLabel = new()
        {
            Text = message,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 28,
            TextAlign = ContentAlignment.MiddleLeft
        };

        ProgressBar progress = new()
        {
            Dock = DockStyle.Bottom,
            Height = 18,
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 28
        };

        Controls.Add(progress);
        Controls.Add(messageLabel);
    }

    private static Point GetCenteredLocation(Form owner, Size indicatorSize)
    {
        Rectangle ownerBounds = owner.Bounds;
        Rectangle workingArea = Screen.FromControl(owner).WorkingArea;

        int x = ownerBounds.Left + (ownerBounds.Width - indicatorSize.Width) / 2;
        int y = ownerBounds.Top + (ownerBounds.Height - indicatorSize.Height) / 2;

        x = Math.Clamp(x, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - indicatorSize.Width));
        y = Math.Clamp(y, workingArea.Top, Math.Max(workingArea.Top, workingArea.Bottom - indicatorSize.Height));

        return new Point(x, y);
    }

    internal static async Task RunAsync(Form? owner, string message, Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await RunAsync(owner, message, async () =>
        {
            await operation();
            return true;
        });
    }

    internal static async Task<T> RunAsync<T>(Form? owner, string message, Func<Task<T>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        using ActivityIndicatorForm indicator = new(message, owner);
        bool ownerWasEnabled = owner?.Enabled ?? false;
        Stopwatch stopwatch = Stopwatch.StartNew();

        if (owner is not null)
        {
            owner.Enabled = false;
            indicator.Location = GetCenteredLocation(owner, indicator.Size);
        }

        try
        {
            if (owner is null)
                indicator.Show();
            else
                indicator.Show(owner);

            // Laisse WinForms afficher la fenêtre et lancer l'animation avant le travail.
            await Task.Yield();

            return await operation();
        }
        finally
        {
            int remaining = MinimumDisplayMilliseconds - (int)stopwatch.ElapsedMilliseconds;
            if (remaining > 0)
                await Task.Delay(remaining);

            try
            {
                if (!indicator.IsDisposed)
                    indicator.Close();
            }
            finally
            {
                if (owner is not null && !owner.IsDisposed)
                {
                    owner.Enabled = ownerWasEnabled;
                    if (ownerWasEnabled)
                        owner.Activate();
                }
            }
        }
    }
}
