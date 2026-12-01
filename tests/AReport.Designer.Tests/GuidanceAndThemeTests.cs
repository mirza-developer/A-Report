using AReport.Designer.Services;
using AReport.Model;

namespace AReport.Designer.Tests;

public class ThemeResolverTests
{
    [Theory]
    [InlineData(ThemePreference.System, false, ResolvedTheme.Light)]
    [InlineData(ThemePreference.System, true, ResolvedTheme.Dark)]
    [InlineData(ThemePreference.Light, true, ResolvedTheme.Light)]
    [InlineData(ThemePreference.Dark, false, ResolvedTheme.Dark)]
    public void Resolve_follows_the_machine_only_for_system(ThemePreference preference, bool systemIsDark, ResolvedTheme expected) =>
        Assert.Equal(expected, ThemeResolver.Resolve(preference, systemIsDark));

    [Fact]
    public void The_theme_button_cycles_auto_light_dark_and_back()
    {
        var order = new List<ThemePreference>();
        var current = ThemePreference.System;
        for (var i = 0; i < 4; i++) { order.Add(current); current = ThemeResolver.Next(current); }
        Assert.Equal([ThemePreference.System, ThemePreference.Light, ThemePreference.Dark, ThemePreference.System], order);
    }

    [Fact]
    public void Every_preference_has_a_label()
    {
        foreach (var preference in Enum.GetValues<ThemePreference>())
            Assert.False(string.IsNullOrWhiteSpace(ThemeResolver.Label(preference)));
    }
}

public class DesignerSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "areport-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void A_missing_file_gives_the_defaults()
    {
        var store = new DesignerSettingsStore(Path.Combine(_dir, "none.json"));
        var settings = store.Load();
        Assert.Equal(ThemePreference.System, settings.Theme);
        Assert.False(settings.WelcomeDismissed);
    }

    [Fact]
    public void Settings_survive_a_save_and_load()
    {
        var path = Path.Combine(_dir, "nested", "settings.json");
        var store = new DesignerSettingsStore(path);
        store.Current.Theme = ThemePreference.Dark;
        store.Current.WelcomeDismissed = true;
        Assert.True(store.Save());

        var loaded = new DesignerSettingsStore(path).Load();
        Assert.Equal(ThemePreference.Dark, loaded.Theme);
        Assert.True(loaded.WelcomeDismissed);
    }

    [Fact]
    public void A_broken_file_never_stops_the_app()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "broken.json");
        File.WriteAllText(path, "{ this is not json");
        Assert.Equal(ThemePreference.System, new DesignerSettingsStore(path).Load().Theme);

        File.WriteAllText(path, "{\"Theme\": 99}");
        Assert.Equal(ThemePreference.System, new DesignerSettingsStore(path).Load().Theme);
    }

    [Fact]
    public void Without_a_path_nothing_is_written()
    {
        var store = new DesignerSettingsStore();
        store.Current.WelcomeDismissed = true;
        Assert.True(store.Save());
        Assert.Null(store.FilePath);
    }
}

public class GuidanceTests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly string _settingsPath;

    public GuidanceTests() => _settingsPath = _shell.Path_("settings.json");

    public void Dispose() => _shell.Dispose();

    private DesignerViewModel Create() => new(_shell, settings: new DesignerSettingsStore(_settingsPath));

    [Fact]
    public void An_empty_design_shows_the_welcome_card_until_an_element_is_added()
    {
        var vm = Create();
        Assert.False(vm.HasElements);
        Assert.True(vm.ShowWelcome);

        vm.AddElement("text");
        Assert.True(vm.HasElements);
        Assert.False(vm.ShowWelcome);

        vm.Undo();
        Assert.False(vm.HasElements);
        Assert.True(vm.ShowWelcome);
    }

    [Fact]
    public void Closing_the_welcome_card_is_remembered_and_can_be_undone_from_help()
    {
        var vm = Create();
        vm.DismissWelcomeCommand.Execute(null);
        Assert.False(vm.ShowWelcome);

        Assert.False(Create().ShowWelcome);   // a new run reads the saved choice

        vm.ShowWelcomeAgainCommand.Execute(null);
        Assert.True(vm.ShowWelcome);
        Assert.True(Create().ShowWelcome);
    }

    [Fact]
    public void The_welcome_card_notifies_the_view()
    {
        var vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.AddElement("text");
        Assert.Contains(nameof(DesignerViewModel.ShowWelcome), changed);
        Assert.Contains(nameof(DesignerViewModel.HintText), changed);
    }

    [Fact]
    public void The_hint_follows_what_is_selected()
    {
        var vm = Create();
        var empty = vm.HintText;
        Assert.Contains("Text", empty);

        vm.AddElement("text");
        vm.Select(null);
        var idle = vm.HintText;
        Assert.Contains("F5", idle);
        Assert.NotEqual(empty, idle);

        vm.Select(vm.Design.Elements[0]);
        Assert.StartsWith("Text:", vm.HintText);

        vm.AddElement("table");
        Assert.StartsWith("Table:", vm.HintText);

        vm.AddElement("repeater");
        Assert.StartsWith("Data band:", vm.HintText);

        vm.AddElement("shape-star");
        Assert.Contains("Arrow keys", vm.HintText);
    }

    [Fact]
    public void Opening_a_report_with_content_hides_the_welcome_card()
    {
        var vm = Create();
        vm.AddElement("text");
        _shell.SaveAnswers.Enqueue(_shell.Path_("r.art"));
        Assert.True(vm.SaveAsync(true).GetAwaiter().GetResult());
        Assert.True(File.Exists(_shell.Path_("r.art")));

        var second = Create();
        second.OpenFile(_shell.Path_("r.art"));
        Assert.True(second.HasElements);
        Assert.False(second.ShowWelcome);
    }

    [Fact]
    public void The_theme_button_cycles_saves_and_raises_ThemeChanged()
    {
        var vm = Create();
        var raised = 0;
        vm.ThemeChanged += (_, _) => raised++;

        Assert.Equal(ThemePreference.System, vm.ThemePreference);
        Assert.Equal("Auto", vm.ThemeLabel);

        vm.CycleThemeCommand.Execute(null);
        Assert.Equal(ThemePreference.Light, vm.ThemePreference);
        vm.CycleThemeCommand.Execute(null);
        Assert.Equal(ThemePreference.Dark, vm.ThemePreference);
        Assert.Equal("Dark", vm.ThemeLabel);
        Assert.Equal(2, raised);

        Assert.Equal(ThemePreference.Dark, Create().ThemePreference);   // remembered

        vm.CycleThemeCommand.Execute(null);
        Assert.Equal(ThemePreference.System, vm.ThemePreference);
        Assert.Contains("Windows", vm.ThemeToolTip);
    }

    [Fact]
    public void Setting_the_same_theme_again_does_nothing()
    {
        var vm = Create();
        var raised = 0;
        vm.ThemeChanged += (_, _) => raised++;
        vm.ThemePreference = ThemePreference.System;
        Assert.Equal(0, raised);
    }
}
