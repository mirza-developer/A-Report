using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using AReport.Designer.Services;
using Microsoft.Win32;

namespace AReport.Designer.Views;

/// <summary>
/// Applies the light or dark colour dictionary (DESIGN.md R16), switches the built-in Fluent controls to the same theme,
/// darkens the Windows title bar, and follows the Windows setting while the preference is "Auto".
/// </summary>
public sealed class ThemeService : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private readonly Application _application;
    private readonly Func<ThemePreference> _preference;
    private ResolvedTheme _applied = ResolvedTheme.Light;

    public ThemeService(Application application, Func<ThemePreference> preference)
    {
        _application = application;
        _preference = preference;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
    }

    /// <summary>Raised after the colours changed, so custom-drawn surfaces can redraw.</summary>
    public event EventHandler? Applied;

    public ResolvedTheme Current => _applied;

    /// <summary>True when Windows is set to dark app mode. Light when the setting cannot be read.</summary>
    public static bool SystemIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Apply()
    {
        var theme = ThemeResolver.Resolve(_preference(), SystemIsDark());
        SwapColours(theme);
        try
        {
            _application.ThemeMode = theme == ResolvedTheme.Dark ? ThemeMode.Dark : ThemeMode.Light;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or PlatformNotSupportedException)
        {
            // The colour dictionary alone still themes everything the designer draws itself.
        }

        _applied = theme;
        foreach (Window window in _application.Windows) ApplyTitleBar(window, theme);
        Applied?.Invoke(this, EventArgs.Empty);
    }

    private void SwapColours(ResolvedTheme theme)
    {
        var merged = _application.Resources.MergedDictionaries;
        var replacement = new ResourceDictionary { Source = new Uri($"Themes/Colors.{theme}.xaml", UriKind.Relative) };
        var index = -1;
        for (var i = 0; i < merged.Count; i++)
        {
            if (merged[i].Source?.OriginalString.Contains("Colors.", StringComparison.Ordinal) == true) { index = i; break; }
        }
        if (index >= 0) merged[index] = replacement;
        else merged.Add(replacement);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_preference() != ThemePreference.System) return;
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)) return;
        _application.Dispatcher.BeginInvoke(Apply);
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Window window && ReferenceEquals(e.OriginalSource, window)) ApplyTitleBar(window, _applied);
    }

    // ---------- Windows title bar ----------

    private const int UseImmersiveDarkModeBefore20H1 = 19;
    private const int UseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static void ApplyTitleBar(Window window, ResolvedTheme theme)
    {
        try
        {
            var handle = new WindowInteropHelper(window).EnsureHandle();
            var dark = theme == ResolvedTheme.Dark ? 1 : 0;
            if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, UseImmersiveDarkModeBefore20H1, ref dark, sizeof(int));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            // An old Windows without dark title bars: keep the default one.
        }
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
}
