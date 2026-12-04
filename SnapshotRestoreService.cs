using System.Text.Json;

namespace CloseAllApps;

internal sealed record SnapshotValidationResult(
    SnapshotDocument Snapshot,
    IReadOnlyList<string> Warnings);

internal static class SnapshotRestoreService
{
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
}
