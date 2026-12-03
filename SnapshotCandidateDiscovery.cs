using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace CloseAllApps;

internal sealed record SnapshotWindow(
    int ProcessId,
    string ProcessName,
    string Title,
    string? ExecutablePath);

internal sealed record SnapshotCandidate(
    int ProcessId,
    string ProcessName,
    string DocumentName,
    string DocumentPath,
    string WindowTitle,
    string? ExecutablePath);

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

        List<SnapshotCandidate> candidates = new();
        HashSet<string> seenPaths = new(StringComparer.OrdinalIgnoreCase);

        foreach (JsonElement element in records)
        {
            ProcessRecord? record = element.Deserialize<ProcessRecord>();

            if (record == null ||
                record.ProcessId <= 0 ||
                string.IsNullOrWhiteSpace(record.CommandLine) ||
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
                    record.ExecutablePath ?? processWindows[0].ExecutablePath));
            }
        }

        return candidates
            .OrderBy(candidate => candidate.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.DocumentPath, StringComparer.OrdinalIgnoreCase)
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
