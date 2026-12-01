namespace AReport.Designer.Services;

/// <summary>What the person chose: follow Windows, or force one theme.</summary>
public enum ThemePreference { System, Light, Dark }

/// <summary>The theme that is actually shown.</summary>
public enum ResolvedTheme { Light, Dark }

public static class ThemeResolver
{
    /// <summary>"System" follows the machine setting; the other two ignore it.</summary>
    public static ResolvedTheme Resolve(ThemePreference preference, bool systemIsDark) => preference switch
    {
        ThemePreference.Light => ResolvedTheme.Light,
        ThemePreference.Dark => ResolvedTheme.Dark,
        _ => systemIsDark ? ResolvedTheme.Dark : ResolvedTheme.Light,
    };

    /// <summary>Order of the theme button: Auto, then Light, then Dark, then back to Auto.</summary>
    public static ThemePreference Next(ThemePreference preference) => preference switch
    {
        ThemePreference.System => ThemePreference.Light,
        ThemePreference.Light => ThemePreference.Dark,
        _ => ThemePreference.System,
    };

    public static string Label(ThemePreference preference) => preference switch
    {
        ThemePreference.Light => "Light",
        ThemePreference.Dark => "Dark",
        _ => "Auto",
    };
}
