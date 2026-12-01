using System.Windows;
using AReport.Designer.Services;
using AReport.Designer.Views;

namespace AReport.Designer;

public partial class App : Application
{
    private ThemeService? _theme;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Settings first, so the window opens in the right theme (no light flash for dark-mode users).
        var settings = new DesignerSettingsStore(DesignerSettingsStore.DefaultPath());
        settings.Load();
        _theme = new ThemeService(this, () => settings.Current.Theme);
        _theme.Apply();

        var window = new MainWindow(settings, _theme);
        MainWindow = window;
        window.Show();

        // "AReport.Designer.exe report.art" opens the file directly.
        if (e.Args.Length > 0)
            window.OpenFile(e.Args[0]);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _theme?.Dispose();
        base.OnExit(e);
    }
}
