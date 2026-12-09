
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace CloseAllApps;

internal sealed class AppSettings
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Klozap");

    private static readonly string FilePath =
        Path.Combine(Folder, "settings.json");

    public int FontSize { get; set; } = 12;

    public string Language { get; set; } = "fr";
    
    public string Theme { get; set; } = "Light";

    public Dictionary<string, string> CustomWindowNames { get; set; } = new();
    
    public bool AlwaysOnTop { get; set; } = false;

    public bool SelectAllAtStartup { get; set; } = false;

    public bool ShowProcessColumn { get; set; } = false;

    public bool ShowPidColumn { get; set; } = false;

    public bool ShowMemoryColumn { get; set; } = false;

    public int? WindowX { get; set; }

    public int? WindowY { get; set; }

    public int? WindowWidth { get; set; }

    public int? WindowHeight { get; set; }

    public int? ExclusionsWindowX { get; set; }

    public int? ExclusionsWindowY { get; set; }

    public int? ExclusionsWindowWidth { get; set; }

    public int? ExclusionsWindowHeight { get; set; }

    public int? SnapshotWindowX { get; set; }

    public int? SnapshotWindowY { get; set; }

    public int? SnapshotWindowWidth { get; set; }

    public int? SnapshotWindowHeight { get; set; }

    public int? SnapshotManagementWindowX { get; set; }

    public int? SnapshotManagementWindowY { get; set; }

    public int? SnapshotManagementWindowWidth { get; set; }

    public int? SnapshotManagementWindowHeight { get; set; }

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new AppSettings();

            string json = File.ReadAllText(FilePath);

            return JsonSerializer.Deserialize<AppSettings>(json)
                   ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);

            string json = JsonSerializer.Serialize(
                this,
                new JsonSerializerOptions { WriteIndented = true });

            File.WriteAllText(FilePath, json);
        }
        catch (Exception ex)
        {
            throw new IOException(
                AppStrings.Get("SettingsSaveError"),
                ex);
        }
    }
}
