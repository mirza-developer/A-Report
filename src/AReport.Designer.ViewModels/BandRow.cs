using System.Globalization;
using System.Windows.Input;
using AReport.Designer.Mvvm;

namespace AReport.Designer;

/// <summary>One line of the "Sections" list: switch a page/report band on or off, set its height, make it the place new elements go.</summary>
public sealed class BandRow : ObservableObject
{
    private readonly DesignerViewModel _vm;

    public BandRow(DesignerViewModel vm, DesignSection section)
    {
        _vm = vm;
        Section = section;
        Title = new Container(section).Title;
        ActivateCommand = new RelayCommand(() => _vm.Activate(new Container(Section)), () => IsEnabled);
    }

    public DesignSection Section { get; }
    public string Title { get; }
    public ICommand ActivateCommand { get; }

    public bool IsEnabled
    {
        get => _vm.Design is { } d && SectionLayout.BandOf(d, Section) is not null;
        set => _vm.SetBandEnabled(Section, value);
    }

    public string HeightText
    {
        get => SectionLayout.BandOf(_vm.Design, Section) is { } band ? band.HeightMm.ToString("0.###", CultureInfo.CurrentCulture) : "";
        set
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var mm) || double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out mm))
                _vm.SetBandHeight(Section, mm);
            OnPropertyChanged();
        }
    }

    public bool IsActive => _vm.ActiveContainer.Section == Section;

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(HeightText));
        OnPropertyChanged(nameof(IsActive));
        (ActivateCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }
}

/// <summary>A variable, field or built-in that can be inserted into a text or barcode as a placeholder.</summary>
public sealed record DictionaryItem(string Group, string Display, string Placeholder);
