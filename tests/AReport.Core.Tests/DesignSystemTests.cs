using System.Text.RegularExpressions;

namespace AReport.Core.Tests;

/// <summary>
/// Enforces DESIGN.md R1 (no hard-coded colours or fonts outside Tokens.xaml) and R2 (every token named in
/// DESIGN.md exists). Plain text checks, so they run on any OS even though the designer itself is Windows-only.
/// </summary>
public class DesignSystemTests
{
    private static readonly string Root = FindRepositoryRoot();
    private static readonly string DesignerDir = Path.Combine(Root, "src", "AReport.Designer");

    private static string FindRepositoryRoot()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("AREPORT_REPO_ROOT");
        if (!string.IsNullOrEmpty(fromEnvironment)) return fromEnvironment;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "A-Report.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Could not find the repository root (A-Report.slnx).");
    }

    private static string ThemeFile(string name) => Path.Combine(DesignerDir, "Themes", name);

    /// <summary>All token files together: the theme-independent tokens and both colour dictionaries.</summary>
    private static string AllTokens() =>
        File.ReadAllText(ThemeFile("Tokens.xaml")) + File.ReadAllText(ThemeFile("Colors.Light.xaml")) + File.ReadAllText(ThemeFile("Colors.Dark.xaml"));

    private static bool IsTokenFile(string path)
    {
        var name = Path.GetFileName(path);
        return name.Equals("Tokens.xaml", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Colors.Light.xaml", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Colors.Dark.xaml", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, string> Colours(string themeFile) =>
        Regex.Matches(File.ReadAllText(ThemeFile(themeFile)), @"<Color x:Key=""Color\.([A-Za-z]+)"">(#[0-9A-Fa-f]{6})</Color>")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    private static double Luminance(string hex)
    {
        static double Channel(int value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(Convert.ToInt32(hex[1..3], 16)) + 0.7152 * Channel(Convert.ToInt32(hex[3..5], 16)) + 0.0722 * Channel(Convert.ToInt32(hex[5..7], 16));
    }

    private static double Contrast(string a, string b)
    {
        var (hi, lo) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (hi + 0.05) / (lo + 0.05);
    }

    private static IEnumerable<string> DesignerSources() =>
        Directory.EnumerateFiles(DesignerDir, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => !IsTokenFile(f));

    [Fact]
    public void Every_token_named_in_DESIGN_md_exists_in_Tokens_xaml()
    {
        var design = File.ReadAllText(Path.Combine(Root, "DESIGN.md"));
        var tokens = AllTokens();

        var named = Regex.Matches(design, @"`((?:Color|Brush|Font|Space|Size|Radius|Inset)\.[A-Za-z0-9.]+)`")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .ToList();

        Assert.True(named.Count > 40, $"expected many tokens in DESIGN.md, found {named.Count}");

        var missing = named.Where(token => !tokens.Contains($"x:Key=\"{token}\"")).ToList();
        Assert.True(missing.Count == 0, "Tokens named in DESIGN.md but missing from Tokens.xaml: " + string.Join(", ", missing));
    }

    [Theory]
    [InlineData("Colors.Light.xaml")]
    [InlineData("Colors.Dark.xaml")]
    public void Every_colour_token_has_a_matching_brush(string themeFile)
    {
        var text = File.ReadAllText(ThemeFile(themeFile));
        var colors = Regex.Matches(text, "x:Key=\"Color\\.([A-Za-z]+)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(colors);
        foreach (var color in colors)
            Assert.Contains($"x:Key=\"Brush.{color}\"", text);
    }

    [Fact]
    public void Light_and_dark_define_exactly_the_same_keys()
    {
        // DESIGN.md R16: a second dictionary with the same keys, so views never need to change.
        static List<string> Keys(string file) => Regex.Matches(File.ReadAllText(ThemeFile(file)), "x:Key=\"([^\"]+)\"").Select(m => m.Groups[1].Value).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var light = Keys("Colors.Light.xaml");
        var dark = Keys("Colors.Dark.xaml");
        Assert.NotEmpty(light);
        Assert.Equal(light, dark);
    }

    [Fact]
    public void Tokens_xaml_holds_no_colours_or_brushes()
    {
        var tokens = File.ReadAllText(ThemeFile("Tokens.xaml"));
        Assert.DoesNotContain("<Color ", tokens);
        Assert.DoesNotContain("SolidColorBrush", tokens);
    }

    [Theory]
    [InlineData("Colors.Light.xaml")]
    [InlineData("Colors.Dark.xaml")]
    public void Text_and_controls_meet_the_contrast_rules_in_every_theme(string themeFile)
    {
        // DESIGN.md R9: text >= 4.5 : 1, control outlines and focus >= 3 : 1.
        var c = Colours(themeFile);
        var failures = new List<string>();
        void Text(string foreground, string background)
        {
            var ratio = Contrast(c[foreground], c[background]);
            if (ratio < 4.5) failures.Add($"{foreground} on {background} = {ratio:0.00} (needs 4.5)");
        }
        void Control(string foreground, string background)
        {
            var ratio = Contrast(c[foreground], c[background]);
            if (ratio < 3.0) failures.Add($"{foreground} on {background} = {ratio:0.00} (needs 3)");
        }

        foreach (var surface in new[] { "Background", "Surface", "Canvas" }) Text("TextPrimary", surface);
        foreach (var surface in new[] { "Background", "Surface" }) Text("TextSecondary", surface);
        foreach (var fill in new[] { "Primary", "PrimaryHover", "PrimaryPressed" }) Text("TextOnPrimary", fill);
        foreach (var status in new[] { "Danger", "Success", "Warning" })
            foreach (var surface in new[] { "Background", "Surface" }) Text(status, surface);
        Text("PageText", "Page");
        Text("PageTextSecondary", "Page");
        Text("PageTextSecondary", "PageMuted");
        Text("PageFlag", "Page");

        Control("BorderStrong", "Surface");
        foreach (var surface in new[] { "Background", "Surface", "Canvas" }) Control("Selection", surface);

        Assert.True(failures.Count == 0, themeFile + ":\n" + string.Join("\n", failures));
    }

    [Fact]
    public void The_report_page_stays_white_in_both_themes()
    {
        foreach (var file in new[] { "Colors.Light.xaml", "Colors.Dark.xaml" })
        {
            var c = Colours(file);
            Assert.Equal("#FFFFFF", c["Page"].ToUpperInvariant());
            Assert.True(Contrast(c["PageText"], c["Page"]) >= 7, file);
        }
    }

    [Fact]
    public void Every_resource_a_view_uses_is_defined_somewhere()
    {
        var files = Directory.EnumerateFiles(DesignerDir, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")).ToList();
        var defined = files.SelectMany(f => Regex.Matches(File.ReadAllText(f), "x:Key=\"([^\"]+)\"").Select(m => m.Groups[1].Value)).ToHashSet();

        var missing = new List<string>();
        foreach (var file in files)
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\{(?:Static|Dynamic)Resource\s+([A-Za-z][A-Za-z0-9_.]*)\}"))
                if (!defined.Contains(m.Groups[1].Value)) missing.Add($"{Path.GetRelativePath(Root, file)}: {m.Groups[1].Value}");

        foreach (var file in DesignerSources().Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), "(?:FindResource|Res)\\(\"([^\"]+)\"\\)"))
                if (!defined.Contains(m.Groups[1].Value)) missing.Add($"{Path.GetRelativePath(Root, file)}: {m.Groups[1].Value}");

        Assert.True(missing.Count == 0, "Resources used but not defined:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void The_app_starts_with_light_colours_and_swaps_in_the_dark_set_at_run_time()
    {
        var app = File.ReadAllText(Path.Combine(DesignerDir, "App.xaml"));
        Assert.Contains("Themes/Colors.Light.xaml", app);
        Assert.DoesNotContain("Colors.Dark.xaml", app);
        Assert.Contains("Colors.{theme}.xaml", File.ReadAllText(Path.Combine(DesignerDir, "Views", "ThemeService.cs")));
    }

    [Fact]
    public void The_main_window_has_theme_and_help_buttons_and_the_welcome_card()
    {
        var window = File.ReadAllText(Path.Combine(DesignerDir, "Views", "MainWindow.xaml"));
        Assert.Contains("Command=\"{Binding CycleThemeCommand}\"", window);
        Assert.Contains("Command=\"ApplicationCommands.Help\"", window);
        Assert.Contains("Binding ShowWelcome", window);
        Assert.Contains("Binding HintText", window);
    }

    [Fact]
    public void The_update_banner_offers_download_notes_later_and_skip_and_is_hidden_by_default()
    {
        var window = File.ReadAllText(Path.Combine(DesignerDir, "Views", "MainWindow.xaml"));
        Assert.Contains("x:Name=\"UpdateBanner\"", window);
        Assert.Contains("Binding IsUpdateAvailable", window);
        foreach (var command in new[] { "DownloadUpdateCommand", "ViewReleaseNotesCommand", "RemindLaterCommand", "SkipUpdateCommand" })
            Assert.Contains($"Command=\"{{Binding {command}}}\"", window);

        var help = File.ReadAllText(Path.Combine(DesignerDir, "Views", "HelpDialog.xaml"));
        Assert.Contains("CheckForUpdatesOnStartup", help);
        Assert.Contains("OnCheckForUpdates", help);
    }

    [Fact]
    public void The_checks_tab_lists_where_the_pdf_differs_and_the_canvas_flags_those_elements()
    {
        var window = File.ReadAllText(Path.Combine(DesignerDir, "Views", "MainWindow.xaml"));
        Assert.Contains("Binding ChecksTabHeader", window);
        Assert.Contains("ItemsSource=\"{Binding Checks}\"", window);
        Assert.Contains("DataContext.SelectCheckCommand", window);
        Assert.Contains("Binding ChecksSummary", window);

        var code = File.ReadAllText(Path.Combine(DesignerDir, "Views", "MainWindow.xaml.cs"));
        Assert.Contains("RefreshChecks", code);
        Assert.Contains("Surface.Flagged", code);

        var surface = File.ReadAllText(Path.Combine(DesignerDir, "Views", "DesignSurface.cs"));
        Assert.Contains("Brush.PageFlag", surface);
        Assert.Contains("DrawFlag", surface);
    }

    [Fact]
    public void The_command_bar_has_an_import_menu_with_stimulsoft_and_fastreport_both_connected()
    {
        var window = File.ReadAllText(Path.Combine(DesignerDir, "Views", "MainWindow.xaml"));
        Assert.Contains("x:Name=\"ImportButton\"", window);

        var stimulsoft = Regex.Match(window, "<MenuItem[^>]*Stimulsoft[^>]*/>", RegexOptions.Singleline);
        Assert.True(stimulsoft.Success, "the Stimulsoft menu item is missing");
        Assert.Contains("Command=\"{Binding ImportStimulsoftCommand}\"", stimulsoft.Value);

        var fastReport = Regex.Match(window, "<MenuItem[^>]*FastReport[^>]*/>", RegexOptions.Singleline);
        Assert.True(fastReport.Success, "the FastReport menu item is missing");
        Assert.Contains("Command=\"{Binding ImportFastReportCommand}\"", fastReport.Value);
        Assert.DoesNotContain("IsEnabled=\"False\"", fastReport.Value);
        Assert.DoesNotContain("coming soon", fastReport.Value, StringComparison.OrdinalIgnoreCase);

        // the Data tab offers the same two imports
        Assert.Contains("Command=\"{Binding ImportStimulsoftCommand}\"", window[(window.IndexOf("Icon.Dictionary", StringComparison.Ordinal))..]);
        Assert.Contains("Command=\"{Binding ImportFastReportCommand}\"", window[(window.IndexOf("Icon.Dictionary", StringComparison.Ordinal))..]);
    }

    [Fact]
    public void The_app_icon_files_exist_and_the_ico_holds_several_sizes()
    {
        var png = Path.Combine(Root, "assets", "icon.png");
        var ico = Path.Combine(Root, "assets", "icon.ico");
        Assert.True(File.Exists(png));
        Assert.True(File.Exists(ico));

        var bytes = File.ReadAllBytes(ico);
        Assert.Equal(0, BitConverter.ToUInt16(bytes, 0));   // reserved
        Assert.Equal(1, BitConverter.ToUInt16(bytes, 2));   // icon type
        Assert.True(BitConverter.ToUInt16(bytes, 4) >= 5, "the .ico should hold at least 16, 32, 48, 64 and 256 px images");
        Assert.True(File.ReadAllBytes(png).Take(8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }));
    }

    [Fact]
    public void Views_and_code_contain_no_hard_coded_hex_colours()
    {
        var offenders = new List<string>();
        foreach (var file in DesignerSources())
        {
            var text = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(text, @"#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6})\b"))
                offenders.Add($"{Path.GetRelativePath(Root, file)}: {match.Value}");
        }
        Assert.True(offenders.Count == 0, "Use a token from Tokens.xaml instead (DESIGN.md R1):\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void Xaml_does_not_set_font_family_or_size_literals()
    {
        var offenders = new List<string>();
        foreach (var file in DesignerSources().Where(f => f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)))
        {
            var text = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(text, "(?:FontFamily|FontSize)=\"(?!\\{)[^\"]+\""))
                offenders.Add($"{Path.GetRelativePath(Root, file)}: {match.Value}");
        }
        Assert.True(offenders.Count == 0, "Use Font.* tokens (DESIGN.md R1):\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void Controls_xaml_uses_only_tokens_for_brushes()
    {
        var controls = File.ReadAllText(ThemeFile("Controls.xaml"));
        var literal = Regex.Matches(controls, "(?:Background|Foreground|BorderBrush|Stroke|Fill)=\"(?!\\{|Transparent\")[^\"]+\"");
        Assert.True(literal.Count == 0, "Literal brushes in Controls.xaml: " + string.Join(", ", literal.Select(m => m.Value)));
    }

    [Fact]
    public void The_documented_shortcuts_are_bound_in_the_main_window()
    {
        var window = File.ReadAllText(Path.Combine(DesignerDir, "Views", "MainWindow.xaml"));
        foreach (var command in new[] { "NewCommand", "OpenCommand", "SaveCommand", "SaveAsCommand", "UndoCommand", "RedoCommand", "DuplicateCommand", "PreviewCommand", "ZoomResetCommand", "ZoomInCommand", "ZoomOutCommand" })
            Assert.Contains($"Command=\"{{Binding {command}}}\"", window);
    }

    [Fact]
    public void Icon_only_or_symbol_buttons_have_automation_names()
    {
        var window = File.ReadAllText(Path.Combine(DesignerDir, "Views", "MainWindow.xaml"));
        foreach (Match button in Regex.Matches(window, "<Button [^>]*Content=\"(?:−|\\+)\"[^>]*>"))
            Assert.Contains("AutomationProperties.Name=", button.Value);
    }
}
