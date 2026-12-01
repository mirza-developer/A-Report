using System.Windows.Input;
using AReport.Designer.Services;
using AReport.Model;

namespace AReport.Designer;

// Teaching the user (welcome card, hint line) and the theme choice. No WPF types here, so it is unit-tested.
public sealed partial class DesignerViewModel
{
    private readonly DesignerSettingsStore _settings;

    public ICommand CycleThemeCommand { get; }
    public ICommand DismissWelcomeCommand { get; }
    public ICommand ShowWelcomeAgainCommand { get; }

    /// <summary>Raised when the theme choice changed; the window then applies the matching colours.</summary>
    public event EventHandler? ThemeChanged;

    // ---------- theme ----------

    public ThemePreference ThemePreference
    {
        get => _settings.Current.Theme;
        set
        {
            if (_settings.Current.Theme == value) return;
            _settings.Current.Theme = value;
            _settings.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThemeLabel));
            OnPropertyChanged(nameof(ThemeToolTip));
            ThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string ThemeLabel => ThemeResolver.Label(ThemePreference);

    public string ThemeToolTip => ThemePreference switch
    {
        ThemePreference.Light => "Theme: light. Click to switch to dark.",
        ThemePreference.Dark => "Theme: dark. Click to follow your Windows setting.",
        _ => "Theme: follows your Windows setting. Click to switch to light.",
    };

    private void CycleTheme() => ThemePreference = ThemeResolver.Next(ThemePreference);

    // ---------- welcome card ----------

    /// <summary>True while the design has no elements at all.</summary>
    public bool HasElements => SectionLayout.Enumerate(Design).Any();

    /// <summary>The welcome card shows on an empty design until the person closes it once.</summary>
    public bool ShowWelcome => !HasElements && !_settings.Current.WelcomeDismissed;

    private void DismissWelcome()
    {
        _settings.Current.WelcomeDismissed = true;
        _settings.Save();
        OnPropertyChanged(nameof(ShowWelcome));
    }

    private void ShowWelcomeAgain()
    {
        _settings.Current.WelcomeDismissed = false;
        _settings.Save();
        OnPropertyChanged(nameof(ShowWelcome));
    }

    // ---------- hint line ----------

    /// <summary>One sentence about what the person can do next, based on what is selected.</summary>
    public string HintText => _selected switch
    {
        null when !HasElements => "Start here: click Text on the left to add your first element.",
        null => "Click an element to edit it. Add more from the left. Press F5 to preview the PDF.",
        TextElement => "Text: drag to move, drag a handle to resize, edit the words in Properties. Write {Name} to show data.",
        TableElement => "Table: use Edit columns to choose which fields appear. It shows one row for each item of its data.",
        RepeaterElement => "Data band: open the Sections tab to edit its header, row and footer.",
        ImageElement => "Image: set its picture in Properties. Your application can also supply it by name.",
        BarcodeElement => "Barcode: type the value in Properties. Use {Name} to fill it from your data.",
        _ => "Drag to move, drag a handle to resize. Arrow keys nudge 1 mm, Shift+arrow 10 mm. Delete removes it.",
    };

    private void RaiseGuidance()
    {
        OnPropertyChanged(nameof(HasElements));
        OnPropertyChanged(nameof(ShowWelcome));
        OnPropertyChanged(nameof(HintText));
    }
}
