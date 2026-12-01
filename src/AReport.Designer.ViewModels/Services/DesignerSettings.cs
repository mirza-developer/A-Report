using System.Text.Json;

namespace AReport.Designer.Services;

/// <summary>Things the designer remembers between runs. Kept tiny on purpose: a broken file never stops the app.</summary>
public sealed class DesignerSettings
{
    public ThemePreference Theme { get; set; } = ThemePreference.System;

    /// <summary>True once the person has closed the welcome card with "Got it".</summary>
    public bool WelcomeDismissed { get; set; }

    /// <summary>Ask GitHub for a newer designer release when the app starts.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>A release the person chose to skip ("1.2.0"). Only newer releases are announced after that.</summary>
    public string? SkippedUpdateVersion { get; set; }
}

/// <summary>Reads and writes <see cref="DesignerSettings"/>. With no path it keeps the values in memory only (used by tests).</summary>
public sealed class DesignerSettingsStore(string? filePath = null)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DefaultPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "A-Report", "designer-settings.json");

    public DesignerSettings Current { get; private set; } = new();

    public string? FilePath { get; } = filePath;

    /// <summary>Loads the file. A missing, unreadable or invalid file gives the defaults.</summary>
    public DesignerSettings Load()
    {
        if (FilePath is null || !File.Exists(FilePath)) return Current;
        try
        {
            var loaded = JsonSerializer.Deserialize<DesignerSettings>(File.ReadAllText(FilePath), Options);
            if (loaded is not null && Enum.IsDefined(loaded.Theme)) Current = loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Current = new DesignerSettings();
        }
        return Current;
    }

    /// <summary>Saves the file. Failing to save is not worth interrupting the person for, so it returns false instead of throwing.</summary>
    public bool Save()
    {
        if (FilePath is null) return true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Options));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
