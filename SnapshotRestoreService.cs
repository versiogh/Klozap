using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace CloseAllApps;

internal sealed record SnapshotValidationResult(
    SnapshotDocument Snapshot,
    IReadOnlyList<string> Warnings);

internal sealed record SnapshotLaunchItemResult(
    string Description,
    bool Started,
    bool Ignored,
    string? Error);

internal sealed record SnapshotRestoreExecutionResult(
    IReadOnlyList<SnapshotLaunchItemResult> Items)
{
    internal int StartedCount => Items.Count(item => item.Started);
    internal int FailedCount => Items.Count(item => !item.Started && !item.Ignored);
    internal int IgnoredCount => Items.Count(item => item.Ignored);
}

internal static class SnapshotRestoreService
{
    private sealed record ExistingWindow(string ProcessName, string Title);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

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

    private static List<ExistingWindow> GetExistingWindows()
    {
        List<ExistingWindow> windows = new();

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
                windows.Add(new ExistingWindow(process.ProcessName, windowTitle));
            }
            catch (ArgumentException)
            {
                // Le processus a pu se terminer pendant l'énumération.
            }
            catch (InvalidOperationException)
            {
                // Le processus n'est plus accessible.
            }

            return true;
        }, IntPtr.Zero);

        return windows;
    }

    private static bool IsDocumentAlreadyOpen(
        SnapshotEntry entry,
        string fullDocumentPath,
        IReadOnlyList<ExistingWindow> existingWindows)
    {
        string fileName = Path.GetFileName(fullDocumentPath);
        string expectedProcess = Path.GetFileNameWithoutExtension(entry.ProcessName);
        if (string.IsNullOrWhiteSpace(expectedProcess))
            return false;

        return existingWindows.Any(window =>
            string.Equals(window.ProcessName, expectedProcess, StringComparison.OrdinalIgnoreCase) &&
            window.Title.Contains(fileName, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false
    };

    internal static SnapshotValidationResult LoadAndValidate(string snapshotPath)
    {
        if (string.IsNullOrWhiteSpace(snapshotPath))
            throw new ArgumentException("Le chemin du snapshot est vide.", nameof(snapshotPath));

        string fullPath = Path.GetFullPath(snapshotPath);

        if (!File.Exists(fullPath))
            throw new FileNotFoundException("Le fichier snapshot est introuvable.", fullPath);

        string json = File.ReadAllText(fullPath);

        SnapshotDocument? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<SnapshotDocument>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Le fichier snapshot contient un JSON invalide.", ex);
        }

        if (snapshot is null)
            throw new InvalidDataException("Le fichier snapshot est vide ou ne contient pas de document exploitable.");

        if (snapshot.SchemaVersion != 1)
        {
            throw new InvalidDataException(
                $"Version de snapshot non prise en charge : {snapshot.SchemaVersion}.");
        }

        if (snapshot.Entries is null || snapshot.Entries.Count == 0)
            throw new InvalidDataException("Le snapshot ne contient aucune entrée.");

        List<string> warnings = new();

        if (!string.Equals(snapshot.MachineName, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add(
                $"Ce snapshot provient d'un autre ordinateur ({snapshot.MachineName}).");
        }

        if (!string.Equals(snapshot.UserName, Environment.UserName, StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add(
                $"Ce snapshot a été créé sous un autre compte Windows ({snapshot.UserName}).");
        }

        for (int index = 0; index < snapshot.Entries.Count; index++)
        {
            SnapshotEntry? entry = snapshot.Entries[index];
            int entryNumber = index + 1;

            if (entry is null)
                throw new InvalidDataException($"L'entrée {entryNumber} est nulle ou illisible.");

            if (string.IsNullOrWhiteSpace(entry.ProcessName))
                throw new InvalidDataException($"Le nom du processus est absent à l'entrée {entryNumber}.");

            if (string.IsNullOrWhiteSpace(entry.Kind) ||
                (!string.Equals(entry.Kind, nameof(SnapshotCandidateKind.Document), StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(entry.Kind, nameof(SnapshotCandidateKind.Application), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException(
                    $"Le type d'entrée « {entry.Kind} » n'est pas reconnu à l'entrée {entryNumber}.");
            }

            if (entry.WindowWidth < 0 || entry.WindowHeight < 0)
            {
                throw new InvalidDataException(
                    $"Les dimensions de fenêtre sont invalides à l'entrée {entryNumber}.");
            }

            if (string.IsNullOrWhiteSpace(entry.ExecutablePath))
            {
                warnings.Add($"Entrée {entryNumber} ({entry.ProcessName}) : chemin de l'exécutable absent.");
            }
            else if (!File.Exists(entry.ExecutablePath))
            {
                warnings.Add(
                    $"Entrée {entryNumber} ({entry.ProcessName}) : exécutable introuvable : {entry.ExecutablePath}");
            }

            if (!string.IsNullOrWhiteSpace(entry.DocumentPath) && !File.Exists(entry.DocumentPath))
            {
                warnings.Add(
                    $"Entrée {entryNumber} ({entry.ProcessName}) : document introuvable : {entry.DocumentPath}");
            }
        }

        return new SnapshotValidationResult(snapshot, warnings);
    }

    internal static SnapshotRestoreExecutionResult StartEntries(SnapshotDocument snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        List<SnapshotLaunchItemResult> results = new();
        List<ExistingWindow> existingWindows = GetExistingWindows();
        HashSet<string> startedDocuments = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> startedApplications = new(StringComparer.OrdinalIgnoreCase);

        foreach (SnapshotEntry entry in snapshot.Entries)
        {
            string kind = entry.Kind ?? string.Empty;

            if (string.Equals(kind, nameof(SnapshotCandidateKind.Document), StringComparison.OrdinalIgnoreCase))
            {
                string? documentPath = entry.DocumentPath;
                string description = string.IsNullOrWhiteSpace(documentPath)
                    ? entry.WindowTitle
                    : Path.GetFileName(documentPath);

                if (string.IsNullOrWhiteSpace(documentPath) || !File.Exists(documentPath))
                {
                    results.Add(new SnapshotLaunchItemResult(
                        description,
                        false,
                        false,
                        "Le chemin du document est absent ou le fichier est introuvable."));
                    continue;
                }

                string fullDocumentPath = Path.GetFullPath(documentPath);
                if (!startedDocuments.Add(fullDocumentPath))
                {
                    results.Add(new SnapshotLaunchItemResult(description, false, true, null));
                    continue;
                }

                if (IsDocumentAlreadyOpen(entry, fullDocumentPath, existingWindows))
                {
                    results.Add(new SnapshotLaunchItemResult(description, false, true, null));
                    continue;
                }

                try
                {
                    ProcessStartInfo startInfo = new()
                    {
                        FileName = fullDocumentPath,
                        UseShellExecute = true
                    };

                    Process.Start(startInfo);
                    results.Add(new SnapshotLaunchItemResult(description, true, false, null));
                }
                catch (Exception ex) when (
                    ex is ArgumentException ||
                    ex is InvalidOperationException ||
                    ex is System.ComponentModel.Win32Exception ||
                    ex is FileNotFoundException ||
                    ex is DirectoryNotFoundException ||
                    ex is NotSupportedException)
                {
                    results.Add(new SnapshotLaunchItemResult(description, false, false, ex.Message));
                }

                continue;
            }

            string applicationDescription = entry.ProcessName;
            string expectedApplicationProcess = Path.GetFileNameWithoutExtension(entry.ProcessName);
            if (!string.IsNullOrWhiteSpace(expectedApplicationProcess) &&
                existingWindows.Any(window =>
                    string.Equals(window.ProcessName, expectedApplicationProcess, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(window.Title, entry.WindowTitle, StringComparison.OrdinalIgnoreCase)))
            {
                results.Add(new SnapshotLaunchItemResult(applicationDescription, false, true, null));
                continue;
            }

            string? executablePath = entry.ExecutablePath;
            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            {
                results.Add(new SnapshotLaunchItemResult(
                    applicationDescription,
                    false,
                    false,
                    "Le chemin de l'exécutable est absent ou le fichier est introuvable."));
                continue;
            }

            string[] arguments = entry.LaunchArguments ?? Array.Empty<string>();
            string applicationKey = Path.GetFullPath(executablePath) + "\0" + string.Join("\0", arguments);
            if (!startedApplications.Add(applicationKey))
                continue;

            try
            {
                ProcessStartInfo startInfo = new()
                {
                    FileName = Path.GetFullPath(executablePath),
                    UseShellExecute = false
                };

                foreach (string argument in arguments)
                    startInfo.ArgumentList.Add(argument);

                Process.Start(startInfo);
                results.Add(new SnapshotLaunchItemResult(applicationDescription, true, false, null));
            }
            catch (Exception ex) when (
                ex is ArgumentException ||
                ex is InvalidOperationException ||
                ex is System.ComponentModel.Win32Exception ||
                ex is FileNotFoundException ||
                ex is DirectoryNotFoundException ||
                ex is NotSupportedException)
            {
                results.Add(new SnapshotLaunchItemResult(applicationDescription, false, false, ex.Message));
            }
        }

        return new SnapshotRestoreExecutionResult(results);
    }
}
