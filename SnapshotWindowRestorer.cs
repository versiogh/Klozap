using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CloseAllApps;

internal static class SnapshotWindowRestorer
{
    private sealed record WindowInfo(IntPtr Handle, int ProcessId, string ProcessName, string Title);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const int SwRestore = 9;
    private const int SwMinimize = 6;
    private const int SwMaximize = 3;

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    internal static HashSet<IntPtr> CaptureExistingWindowHandles() =>
        EnumerateWindows().Select(window => window.Handle).ToHashSet();

    internal static async Task<int> RestoreNewWindowsAsync(
        SnapshotDocument snapshot,
        IReadOnlySet<IntPtr> existingHandles,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(existingHandles);

        List<SnapshotEntry> pending = snapshot.Entries
            .Where(entry => entry.WindowWidth > 0 && entry.WindowHeight > 0)
            .ToList();

        if (pending.Count == 0)
            return 0;

        HashSet<SnapshotEntry> restored = new();
        HashSet<IntPtr> assignedHandles = new();
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline && restored.Count < pending.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();

            List<WindowInfo> currentWindows = EnumerateWindows();

            foreach (SnapshotEntry entry in pending.Where(entry => !restored.Contains(entry)))
            {
                string expectedProcess = Path.GetFileNameWithoutExtension(entry.ProcessName);
                if (string.IsNullOrWhiteSpace(expectedProcess))
                    continue;

                string? documentName = string.Equals(
                    entry.Kind, nameof(SnapshotCandidateKind.Document), StringComparison.OrdinalIgnoreCase)
                    ? Path.GetFileName(entry.DocumentPath)
                    : null;

                bool MatchesEntry(WindowInfo window) =>
                    string.Equals(window.ProcessName, expectedProcess, StringComparison.OrdinalIgnoreCase) &&
                    (documentName is not null
                        ? window.Title.Contains(documentName, StringComparison.OrdinalIgnoreCase)
                        : string.Equals(window.Title, entry.WindowTitle, StringComparison.OrdinalIgnoreCase));

                // Une fenêtre déjà présente au début de la restauration reste intacte.
                if (currentWindows.Any(window =>
                    existingHandles.Contains(window.Handle) && MatchesEntry(window)))
                {
                    restored.Add(entry);
                    continue;
                }

                WindowInfo? match = currentWindows.FirstOrDefault(window =>
                    !existingHandles.Contains(window.Handle) &&
                    !assignedHandles.Contains(window.Handle) &&
                    MatchesEntry(window));

                if (match is null)
                    continue;

                RestoreWindow(match.Handle, entry);
                assignedHandles.Add(match.Handle);
                restored.Add(entry);
            }

            if (restored.Count < pending.Count)
                await Task.Delay(250, cancellationToken).ConfigureAwait(true);
        }

        return restored.Count;
    }

    private static void RestoreWindow(IntPtr handle, SnapshotEntry entry)
    {
        ShowWindow(handle, SwRestore);

        // Les anciens snapshots peuvent contenir le rectangle artificiel d'une
        // fenêtre minimisée (par exemple -32000, -32000, 160 x 28).
        // Dans ce cas, conserver la géométrie choisie par l'application au lancement.
        bool hasUsableBounds = !(entry.IsMinimized &&
            (entry.WindowX <= -10000 ||
             entry.WindowY <= -10000 ||
             entry.WindowWidth < 200 ||
             entry.WindowHeight < 100));

        if (hasUsableBounds)
        {
            SetWindowPos(
                handle,
                IntPtr.Zero,
                entry.WindowX,
                entry.WindowY,
                entry.WindowWidth,
                entry.WindowHeight,
                SwpNoZOrder | SwpNoActivate);
        }

        if (entry.IsMaximized)
            ShowWindow(handle, SwMaximize);
        else if (entry.IsMinimized)
            ShowWindow(handle, SwMinimize);
    }

    private static List<WindowInfo> EnumerateWindows()
    {
        List<WindowInfo> windows = new();

        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle))
                return true;

            int length = GetWindowTextLength(handle);
            if (length <= 0)
                return true;

            StringBuilder title = new(length + 1);
            GetWindowText(handle, title, title.Capacity);
            string windowTitle = title.ToString().Trim();
            if (windowTitle.Length == 0)
                return true;

            GetWindowThreadProcessId(handle, out uint processId);
            if (processId == 0)
                return true;

            try
            {
                using Process process = Process.GetProcessById((int)processId);
                windows.Add(new WindowInfo(handle, (int)processId, process.ProcessName, windowTitle));
            }
            catch (ArgumentException)
            {
                // Le processus a pu se terminer pendant l'énumération.
            }
            catch (InvalidOperationException)
            {
                // Le processus n'est plus accessible.
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Windows refuse parfois l'accès aux informations d'un processus.
            }

            return true;
        }, IntPtr.Zero);

        return windows;
    }
}
