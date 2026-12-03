using System.Text.Json;

namespace CloseAllApps;

internal sealed record SnapshotDocument(
    int SchemaVersion,
    DateTime CreatedAt,
    string MachineName,
    string UserName,
    List<SnapshotEntry> Entries);

internal sealed record SnapshotEntry(
    int ProcessId,
    string ProcessName,
    string WindowTitle,
    string? ExecutablePath,
    string? DocumentPath,
    string[] LaunchArguments,
    string Kind,
    int WindowX,
    int WindowY,
    int WindowWidth,
    int WindowHeight,
    bool IsMinimized,
    bool IsMaximized);

internal static class SnapshotService
{
    internal static readonly string SnapshotFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Klozap",
        "Snapshots");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    internal static string Create(IEnumerable<SnapshotCandidate> selectedCandidates)
    {
        List<SnapshotCandidate> selected = selectedCandidates.ToList();
        if (selected.Count == 0)
            throw new InvalidOperationException(AppStrings.Get("SnapshotNoSelection"));

        List<SnapshotEntry> entries = selected.Select(candidate => new SnapshotEntry(
            candidate.ProcessId,
            candidate.ProcessName,
            candidate.WindowTitle,
            candidate.ExecutablePath,
            candidate.DocumentPath,
            candidate.LaunchArguments ?? Array.Empty<string>(),
            candidate.Kind.ToString(),
            candidate.WindowX,
            candidate.WindowY,
            candidate.WindowWidth,
            candidate.WindowHeight,
            candidate.IsMinimized,
            candidate.IsMaximized)).ToList();

        SnapshotDocument snapshot = new(
            SchemaVersion: 1,
            CreatedAt: DateTime.Now,
            MachineName: Environment.MachineName,
            UserName: Environment.UserName,
            Entries: entries);

        Directory.CreateDirectory(SnapshotFolder);

        string baseName = $"Snapshot_{snapshot.CreatedAt:yyyy-MM-dd_HH-mm-ss}";
        string destination = Path.Combine(SnapshotFolder, $"{baseName}.json");
        int suffix = 1;
        while (File.Exists(destination))
        {
            destination = Path.Combine(SnapshotFolder, $"{baseName}_{suffix:D2}.json");
            suffix++;
        }
        string temporary = destination + ".tmp";

        try
        {
            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            File.WriteAllText(temporary, json);
            File.Move(temporary, destination);
            return destination;
        }
        catch
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch
            {
                // Preserve the original save error.
            }

            throw;
        }
    }
}
