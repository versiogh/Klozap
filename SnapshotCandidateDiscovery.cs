using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace CloseAllApps;

internal sealed record SnapshotWindow(
    int ProcessId,
    string ProcessName,
    string Title,
    string? ExecutablePath,
    int WindowX = 0,
    int WindowY = 0,
    int WindowWidth = 0,
    int WindowHeight = 0,
    bool IsMinimized = false,
    bool IsMaximized = false);

internal enum SnapshotCandidateKind
{
    Document,
    Application
}

internal sealed record SnapshotCandidate(
    int ProcessId,
    string ProcessName,
    string ItemName,
    string? DocumentPath,
    string WindowTitle,
    string? ExecutablePath,
    SnapshotCandidateKind Kind,
    string[]? LaunchArguments = null,
    int WindowX = 0,
    int WindowY = 0,
    int WindowWidth = 0,
    int WindowHeight = 0,
    bool IsMinimized = false,
    bool IsMaximized = false);

internal static class SnapshotCandidateDiscovery
{
    private sealed class ProcessRecord
    {
        public ProcessRecord() { }

        public int ProcessId { get; set; }
        public string? Name { get; set; }
        public string? ExecutablePath { get; set; }
        public string? CommandLine { get; set; }
    }

    [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CommandLineToArgvW(
        string commandLine,
        out int argumentCount);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    internal static List<SnapshotCandidate> Discover(
        IEnumerable<SnapshotWindow> eligibleWindows)
    {
        List<SnapshotWindow> windows = eligibleWindows.ToList();

        if (windows.Count == 0)
            return new List<SnapshotCandidate>();

        int[] processIds = windows
            .Select(window => window.ProcessId)
            .Distinct()
            .ToArray();

        string ids = string.Join(",", processIds);

        string script =
            "$ErrorActionPreference = 'Stop'; " +
            "[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false); " +
            $"$ids = @({ids}); " +
            "Get-CimInstance -ClassName Win32_Process | " +
            "Where-Object { $_.ProcessId -in $ids -and " +
            "$_.Name -notin @('explorer.exe','ApplicationFrameHost.exe','TextInputHost.exe') } | " +
            "Select-Object ProcessId, Name, ExecutablePath, CommandLine | " +
            "ConvertTo-Json -Compress";

        ProcessStartInfo startInfo = new()
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(script);

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("PowerShell n'a pas pu démarrer.");

        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(15000))
        {
            process.Kill(true);
            throw new TimeoutException("La récupération des lignes de commande a dépassé 15 secondes.");
        }

        Task.WaitAll(outputTask, errorTask);

        string output = outputTask.Result.Trim();
        string error = errorTask.Result.Trim();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(error)
                    ? $"PowerShell s'est terminé avec le code {process.ExitCode}."
                    : error);
        }

        if (string.IsNullOrWhiteSpace(output))
            return new List<SnapshotCandidate>();

        using JsonDocument document = JsonDocument.Parse(output);

        IEnumerable<JsonElement> records = document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.EnumerateArray().ToArray()
            : new[] { document.RootElement };

        Dictionary<int, List<SnapshotWindow>> windowsByProcess = windows
            .GroupBy(window => window.ProcessId)
            .ToDictionary(group => group.Key, group => group.ToList());

        Dictionary<int, ProcessRecord> processRecords = new();
        foreach (JsonElement element in records)
        {
            ProcessRecord? record = element.Deserialize<ProcessRecord>();
            if (record != null && record.ProcessId > 0 &&
                windowsByProcess.ContainsKey(record.ProcessId))
            {
                processRecords[record.ProcessId] = record;
            }
        }

        List<SnapshotCandidate> candidates = new();
        HashSet<string> seenPaths = new(StringComparer.OrdinalIgnoreCase);
        HashSet<int> processesWithDocuments = new();

        foreach (ProcessRecord record in processRecords.Values)
        {
            // Une ligne de commande null ou vide n'est pas une erreur :
            // elle signifie simplement qu'aucun document n'est détectable ainsi.
            if (string.IsNullOrWhiteSpace(record.CommandLine) ||
                !windowsByProcess.TryGetValue(record.ProcessId, out List<SnapshotWindow>? processWindows))
            {
                continue;
            }

            List<string> arguments = ParseCommandLine(record.CommandLine);
            if (arguments.Count < 2)
                continue;

            foreach (string argument in arguments.Skip(1))
            {
                if (!Path.IsPathFullyQualified(argument) || !File.Exists(argument))
                    continue;

                string path;
                try
                {
                    path = Path.GetFullPath(argument);
                }
                catch
                {
                    continue;
                }

                string uniqueKey = $"{record.ProcessId}|{path}";
                if (!seenPaths.Add(uniqueKey))
                    continue;

                string fileName = Path.GetFileName(path);
                SnapshotWindow? matchingWindow = processWindows.FirstOrDefault(window =>
                    window.Title.Contains(fileName, StringComparison.OrdinalIgnoreCase));

                string windowTitle = matchingWindow?.Title
                    ?? (processWindows.Count == 1
                        ? processWindows[0].Title
                        : string.Join(
                            " | ",
                            processWindows.Select(window => window.Title)
                                .Distinct(StringComparer.OrdinalIgnoreCase)));

                candidates.Add(new SnapshotCandidate(
                    record.ProcessId,
                    record.Name ?? processWindows[0].ProcessName + ".exe",
                    fileName,
                    path,
                    windowTitle,
                    record.ExecutablePath ?? processWindows[0].ExecutablePath,
                    SnapshotCandidateKind.Document,
                    arguments.Skip(1).ToArray(),
                    matchingWindow?.WindowX ?? 0,
                    matchingWindow?.WindowY ?? 0,
                    matchingWindow?.WindowWidth ?? 0,
                    matchingWindow?.WindowHeight ?? 0,
                    matchingWindow?.IsMinimized ?? false,
                    matchingWindow?.IsMaximized ?? false));

                processesWithDocuments.Add(record.ProcessId);
            }
        }

        // Les fenêtres sans chemin de document exploitable restent proposées
        // comme applications, afin que leur propre mécanisme puisse restaurer
        // une session (par exemple Firefox ou SumatraPDF).
        foreach (IGrouping<int, SnapshotWindow> processGroup in windows.GroupBy(window => window.ProcessId))
        {
            if (processesWithDocuments.Contains(processGroup.Key))
                continue;

            processRecords.TryGetValue(processGroup.Key, out ProcessRecord? record);
            string? executablePath = record?.ExecutablePath
                ?? processGroup.Select(window => window.ExecutablePath)
                    .FirstOrDefault(path => !string.IsNullOrWhiteSpace(path));

            // Sans chemin d'exécutable, l'application ne peut pas être relancée
            // de manière fiable : on ignore simplement cette entrée.
            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                continue;

            string processName = record?.Name
                ?? processGroup.First().ProcessName + ".exe";

            foreach (SnapshotWindow window in processGroup)
            {
                candidates.Add(new SnapshotCandidate(
                    window.ProcessId,
                    processName,
                    window.Title,
                    null,
                    window.Title,
                    executablePath,
                    SnapshotCandidateKind.Application,
                    record?.CommandLine is string commandLine
                        ? ParseCommandLine(commandLine).Skip(1).ToArray()
                        : Array.Empty<string>(),
                    window.WindowX,
                    window.WindowY,
                    window.WindowWidth,
                    window.WindowHeight,
                    window.IsMinimized,
                    window.IsMaximized));
            }
        }

        return candidates
            .OrderBy(candidate => candidate.Kind)
            .ThenBy(candidate => candidate.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.DocumentPath ?? candidate.WindowTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<string> ParseCommandLine(string commandLine)
    {
        IntPtr argumentVector = CommandLineToArgvW(commandLine, out int argumentCount);

        if (argumentVector == IntPtr.Zero || argumentCount <= 0)
            return new List<string>();

        try
        {
            List<string> arguments = new(argumentCount);

            for (int i = 0; i < argumentCount; i++)
            {
                IntPtr argumentPointer = Marshal.ReadIntPtr(
                    argumentVector,
                    i * IntPtr.Size);

                arguments.Add(Marshal.PtrToStringUni(argumentPointer) ?? string.Empty);
            }

            return arguments;
        }
        finally
        {
            LocalFree(argumentVector);
        }
    }
}
