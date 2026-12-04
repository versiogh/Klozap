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

    internal static string GetSuggestedName(DateTime? dateTime = null)
    {
        string baseName = $"Snapshot_{(dateTime ?? DateTime.Now):yyyy-MM-dd_HH-mm-ss}";
        string candidate = baseName;
        int suffix = 1;

        while (NameExists(candidate))
        {
            candidate = $"{baseName}_{suffix:D2}";
            suffix++;
        }

        return candidate;
    }

    internal static bool NameExists(string name, string? excludedPath = null)
    {
        if (string.IsNullOrWhiteSpace(name) || !Directory.Exists(SnapshotFolder))
            return false;

        string expectedFileName = name.Trim() + ".json";
        return Directory.EnumerateFiles(SnapshotFolder, "*.json", SearchOption.TopDirectoryOnly)
            .Where(path => excludedPath is null ||
                !string.Equals(Path.GetFullPath(path), Path.GetFullPath(excludedPath), StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileName)
            .Any(fileName => string.Equals(fileName, expectedFileName, StringComparison.OrdinalIgnoreCase));
    }

    internal static string Rename(string sourcePath, string name)
    {
        string source = Path.GetFullPath(sourcePath);
        string folder = Path.GetFullPath(SnapshotFolder);
        if (!string.Equals(Path.GetDirectoryName(source), folder, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetExtension(source), ".json", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(source))
        {
            throw new IOException(AppStrings.Get("SnapshotManageRenameSourceError"));
        }

        string normalizedName = name.Trim();
        string? validationError = GetNameValidationError(normalizedName, AppStrings.Get);
        if (validationError is not null)
            throw new InvalidOperationException(validationError);

        if (NameExists(normalizedName, source))
            throw new IOException(AppStrings.Get("SnapshotNameDuplicate"));

        string destination = Path.Combine(folder, normalizedName + ".json");
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            return source;

        File.Move(source, destination);
        return destination;
    }

    internal static string? GetNameValidationError(string name, Func<string, string> getText)
    {
        if (string.IsNullOrWhiteSpace(name))
            return getText("SnapshotNameEmpty");

        if (name.Length > 180)
            return getText("SnapshotNameTooLong");

        char[] invalidCharacters = Path.GetInvalidFileNameChars()
            .Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' })
            .Distinct()
            .ToArray();

        if (name.IndexOfAny(invalidCharacters) >= 0 || name.Any(char.IsControl))
            return getText("SnapshotNameInvalidCharacters");

        if (name.EndsWith(' ') || name.EndsWith('.'))
            return getText("SnapshotNameTrailingCharacter");

        string deviceName = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        if (deviceName is "CON" or "PRN" or "AUX" or "NUL" ||
            (deviceName.Length == 4 &&
             (deviceName.StartsWith("COM", StringComparison.Ordinal) ||
              deviceName.StartsWith("LPT", StringComparison.Ordinal)) &&
             deviceName[3] is >= '1' and <= '9'))
            return getText("SnapshotNameReserved");

        return null;
    }

    internal static string Create(IEnumerable<SnapshotCandidate> selectedCandidates, string name)
    {
        List<SnapshotCandidate> selected = selectedCandidates.ToList();
        if (selected.Count == 0)
            throw new InvalidOperationException(AppStrings.Get("SnapshotNoSelection"));

        string normalizedName = name.Trim();
        string? validationError = GetNameValidationError(normalizedName, AppStrings.Get);
        if (validationError is not null)
            throw new InvalidOperationException(validationError);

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
        if (NameExists(normalizedName))
            throw new IOException(AppStrings.Get("SnapshotNameDuplicate"));

        string destination = Path.Combine(SnapshotFolder, $"{normalizedName}.json");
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
