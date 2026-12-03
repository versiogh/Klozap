
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace CloseAllApps;

internal sealed class Exclusions
{
    private sealed class ExclusionsData
    {
        public List<string> Titles { get; set; } = new();
        public List<string> Processes { get; set; } = new();
    }

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CloseAllApps");

    private static readonly string FilePath =
        Path.Combine(Folder, "exclusions.json");

    public List<string> Titles { get; private set; } = new();
    public List<string> Processes { get; private set; } = new();

    public Exclusions()
    {
        Load();
    }

    public bool ContainsTitle(string title) =>
        Titles.Contains(title, StringComparer.Ordinal);

    public bool ContainsProcess(string processName) =>
        Processes.Contains(processName, StringComparer.OrdinalIgnoreCase);

    public void SetRules(IEnumerable<string> titles, IEnumerable<string> processes)
    {
        Titles = titles
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        Processes = processes
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        Save();
    }
    
    
    public bool TryAddTitle(string title, out string error) =>
        TryAddRule(title, false, out error);

    public bool TryAddProcess(string processName, out string error) =>
        TryAddRule(processName, true, out error);

    private bool TryAddRule(string value, bool isProcess, out string error)
    {
        value = value.Trim();

        if (value.Length == 0)
        {
            error = AppStrings.Get("ExclusionValueEmpty");
            return false;
        }

        StringComparer comparer = isProcess
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

        List<string> rules = isProcess ? Processes : Titles;

        if (rules.Contains(value, comparer))
        {
            error = AppStrings.Get("ExclusionsDuplicateMessage");
            return false;
        }

        List<string> oldTitles = Titles;
        List<string> oldProcesses = Processes;

        Titles = new List<string>(Titles);
        Processes = new List<string>(Processes);

        try
        {
            List<string> target = isProcess ? Processes : Titles;
            target.Add(value);

            target.Sort(StringComparer.CurrentCultureIgnoreCase);

            Save();

            error = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            Titles = oldTitles;
            Processes = oldProcesses;

            error = ex.Message;
            return false;
        }
    }


    private void Load()
    {
        try
        {
            if (!System.IO.File.Exists(FilePath))
                return;

            string json = System.IO.File.ReadAllText(FilePath);
            ExclusionsData? data = JsonSerializer.Deserialize<ExclusionsData>(json);

            if (data == null)
                return;

            Titles = data.Titles
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            Processes = data.Processes
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (JsonException)
        {
            Titles = new();
            Processes = new();
        }
        catch (IOException)
        {
            Titles = new();
            Processes = new();
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(Folder);

        string json = JsonSerializer.Serialize(
            new ExclusionsData
            {
                Titles = Titles,
                Processes = Processes
            },
            new JsonSerializerOptions { WriteIndented = true });

        System.IO.File.WriteAllText(FilePath, json);
    }
}
