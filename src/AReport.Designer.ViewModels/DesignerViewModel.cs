using System.Collections.ObjectModel;
using System.Windows.Input;
using AReport.Data;
using AReport.Designer.Mvvm;
using AReport.Designer.Services;
using AReport.Fonts;
using AReport.Import;
using AReport.Model;
using AReport.Serialization;
using AReport.Services;

namespace AReport.Designer;

/// <summary>State and commands of the designer window. Contains no WPF types, so it is unit-tested.</summary>
public sealed partial class DesignerViewModel : ObservableObject
{
    public const double MinZoom = 0.25;
    public const double MaxZoom = 4.0;
    public const double SnapMm = 1.0;

    private readonly ArtSerializer _serializer = new();
    private readonly HistoryService _history = new();
    private readonly IDesignerShell _shell;
    private readonly IReportService _reports;

    private ReportDesign _design = NewDesign();
    private ReportElement? _selected;
    private string? _filePath;
    private bool _dirty;
    private double _zoom = 1;
    private string _status = "Ready";
    private ReportData? _sampleData;
    private bool _editing;
    private bool _editChanged;
    private Container _active = Container.Body;
    private readonly Lazy<IReadOnlyList<string>> _fontFamilies;

    public DesignerViewModel(IDesignerShell shell, IReportService? reports = null, Func<IReadOnlyList<string>>? fontFamilies = null, DesignerSettingsStore? settings = null, IDesignChecker? checker = null)
    {
        _shell = shell;
        _settings = settings ?? new DesignerSettingsStore();
        _settings.Load();
        _reports = reports ?? ReportServiceFactory.Create();
        _fontFamilies = new Lazy<IReadOnlyList<string>>(fontFamilies ?? DefaultFontFamilies);

        NewCommand = new RelayCommand(New);
        OpenCommand = new RelayCommand(Open);
        SaveCommand = new RelayCommand(() => _ = SaveAsync(false));
        SaveAsCommand = new RelayCommand(() => _ = SaveAsync(true));
        PreviewCommand = new RelayCommand(() => _ = PreviewAsync());
        UndoCommand = new RelayCommand(Undo, () => _history.CanUndo);
        RedoCommand = new RelayCommand(Redo, () => _history.CanRedo);
        AddElementCommand = new RelayCommand(p => AddElement(p as string ?? ""));
        DeleteCommand = new RelayCommand(DeleteSelected, () => _selected is not null);
        DuplicateCommand = new RelayCommand(DuplicateSelected, () => _selected is not null);
        BringToFrontCommand = new RelayCommand(() => Reorder(toFront: true), () => _selected is not null);
        SendToBackCommand = new RelayCommand(() => Reorder(toFront: false), () => _selected is not null);
        ZoomInCommand = new RelayCommand(() => SetZoom(Zoom * 1.25));
        ZoomOutCommand = new RelayCommand(() => SetZoom(Zoom / 1.25));
        ZoomResetCommand = new RelayCommand(() => SetZoom(1));
        LoadSampleDataCommand = new RelayCommand(LoadSampleData);
        EditColumnsCommand = new RelayCommand(EditColumns, () => _selected is TableElement);
        EditDictionaryCommand = new RelayCommand(EditDictionary);
        ImportStimulsoftCommand = new RelayCommand(ImportStimulsoft);
        ImportFastReportCommand = new RelayCommand(ImportFastReport);
        InsertPlaceholderCommand = new RelayCommand(p => InsertPlaceholder(p as string ?? ""));
        ActivateBodyCommand = new RelayCommand(() => Activate(Container.Body));
        ToggleRepeaterFooterCommand = new RelayCommand(ToggleRepeaterFooter, () => CurrentRepeater is not null);
        ActivateRepeaterPartCommand = new RelayCommand(p => ActivateRepeaterPart(p as string ?? ""), p => CurrentRepeater is not null && (p as string != nameof(DesignSection.RepeaterFooter) || HasRepeaterFooter));
        SetAlignmentCommand = new RelayCommand(p => SetAlignment(p as string ?? ""), _ => HasTextSelection);
        CycleThemeCommand = new RelayCommand(CycleTheme);
        InitializeUpdateCommands();
        InitializeChecks(checker);
        DismissWelcomeCommand = new RelayCommand(DismissWelcome);
        ShowWelcomeAgainCommand = new RelayCommand(ShowWelcomeAgain);

        Bands = new ObservableCollection<BandRow>(SectionLayout.Bands.Select(b => new BandRow(this, b)));
        RebuildProperties();
        RebuildDictionaryItems();
    }

    // ---------- state ----------

    public ReportDesign Design
    {
        get => _design;
        private set
        {
            _design = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WindowTitle));
            OnPropertyChanged(nameof(PageSizeText));
        }
    }

    public ReportElement? SelectedElement => _selected;

    public ObservableCollection<PropertyRow> Properties { get; } = [];

    public string? FilePath
    {
        get => _filePath;
        private set
        {
            if (Set(ref _filePath, value)) OnPropertyChanged(nameof(WindowTitle));
        }
    }

    public bool IsDirty
    {
        get => _dirty;
        private set
        {
            if (!Set(ref _dirty, value)) return;
            OnPropertyChanged(nameof(WindowTitle));
            OnPropertyChanged(nameof(UnsavedText));
        }
    }

    public double Zoom
    {
        get => _zoom;
        private set
        {
            if (!Set(ref _zoom, value)) return;
            OnPropertyChanged(nameof(ZoomText));
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string ZoomText => $"{Math.Round(Zoom * 100)} %";

    public string UnsavedText => IsDirty ? "Unsaved changes" : "";

    public string PageSizeText => $"{Design.Page.WidthMm:0.#} × {Design.Page.HeightMm:0.#} mm";

    public string SelectionText => _selected is null ? "Nothing selected" : $"{_selected.Label}: {_selected.X:0.#}, {_selected.Y:0.#} · {_selected.Width:0.#} × {(_selected is RepeaterElement r ? SectionLayout.ExtentHeight(r) : _selected.Height):0.#} mm";

    public string WindowTitle
    {
        get
        {
            var name = _filePath is null ? Design.Name : Path.GetFileNameWithoutExtension(_filePath);
            return $"{(IsDirty ? "● " : "")}{name} — A-Report Designer";
        }
    }

    public bool HasSampleData => _sampleData is not null;

    /// <summary>Raised when something that affects the drawing changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when the selected element changed.</summary>
    public event EventHandler? SelectionChanged;

    // ---------- commands ----------

    public ICommand NewCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand PreviewCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }
    public ICommand AddElementCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand DuplicateCommand { get; }
    public ICommand BringToFrontCommand { get; }
    public ICommand SendToBackCommand { get; }
    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand ZoomResetCommand { get; }
    public ICommand LoadSampleDataCommand { get; }
    public ICommand EditColumnsCommand { get; }
    public ICommand EditDictionaryCommand { get; }
    public ICommand ImportStimulsoftCommand { get; }
    public ICommand ImportFastReportCommand { get; }
    public ICommand InsertPlaceholderCommand { get; }
    public ICommand ActivateBodyCommand { get; }
    public ICommand ToggleRepeaterFooterCommand { get; }
    public ICommand ActivateRepeaterPartCommand { get; }
    public ICommand SetAlignmentCommand { get; }

    // ---------- file operations ----------

    public static ReportDesign NewDesign() => new() { Name = "Untitled report" };

    /// <summary>Call from the window's closing event. False cancels the close.</summary>
    public bool CanClose() => !IsDirty || _shell.ConfirmDiscardChanges();

    public void New()
    {
        if (!CanClose()) return;
        Load(NewDesign(), null);
        Status = "New report";
    }

    public void Open()
    {
        if (!CanClose()) return;
        var path = _shell.PickOpenFile("Open report", FileFilters.Design);
        if (path is not null) OpenFile(path);
    }

    public void OpenFile(string path)
    {
        try
        {
            Load(_serializer.LoadFromFileAsync(path).GetAwaiter().GetResult(), path);
            Status = $"Opened {Path.GetFileName(path)}";
        }
        catch (ArtFormatException ex)
        {
            _shell.ShowError("Error: cannot open the file", ex.Message + " Open a file saved by A-Report.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _shell.ShowError("Error: cannot open the file", ex.Message);
        }
    }

    public async Task<bool> SaveAsync(bool saveAs)
    {
        var path = _filePath;
        if (saveAs || path is null)
        {
            path = _shell.PickSaveFile("Save report", FileFilters.Design, Design.Name + ArtFormat.Extension);
            if (path is null) return false;
            if (!path.EndsWith(ArtFormat.Extension, StringComparison.OrdinalIgnoreCase)) path += ArtFormat.Extension;
        }

        try
        {
            await _serializer.SaveToFileAsync(Design, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _shell.ShowError("Error: cannot save the file", ex.Message);
            return false;
        }

        FilePath = path;
        IsDirty = false;
        Status = $"Saved {Path.GetFileName(path)}";
        return true;
    }

    public async Task<string?> PreviewAsync()
    {
        try
        {
            var data = _sampleData ?? SampleData.CreateFor(Design);
            var result = await _reports.GenerateAsync(Design, data, Design.Name);
            var path = Path.Combine(Path.GetTempPath(), $"areport-preview-{Guid.NewGuid():N}.pdf");
            await File.WriteAllBytesAsync(path, result.Content);
            _shell.OpenExternally(path);
            Status = result.Warnings.Count == 0
                ? $"Preview opened ({result.PageCount} {(result.PageCount == 1 ? "page" : "pages")})"
                : $"Preview opened with {result.Warnings.Count} warning(s): {result.Warnings[0]}";
            return path;
        }
        catch (ReportException ex)
        {
            _shell.ShowError("Error: cannot create the preview", ex.Message);
            return null;
        }
    }

    public void LoadSampleData()
    {
        var path = _shell.PickOpenFile("Load sample data", FileFilters.SampleData);
        if (path is null) return;
        try
        {
            _sampleData = ReportData.FromJson(File.ReadAllText(path));
            OnPropertyChanged(nameof(HasSampleData));
            Status = $"Sample data: {Path.GetFileName(path)}";
        }
        catch (Exception ex) when (ex is ReportException or IOException)
        {
            _shell.ShowError("Error: cannot load the sample data", ex.Message);
        }
    }

    private void Load(ReportDesign design, string? path)
    {
        Design = design;
        FilePath = path;
        IsDirty = false;
        _history.Clear();
        Select(null);
        ResetContainer();
        RebuildDictionaryItems();
        Notify();
    }

    // ---------- editing ----------

    /// <summary>Runs one undoable change. Everything that edits the design goes through here (or BeginEdit/EndEdit).</summary>
    public void Mutate(Action change)
    {
        _history.Push(Snapshot());
        change();
        IsDirty = true;
        AfterChange();
    }

    public void Select(ReportElement? element)
    {
        if (ReferenceEquals(_selected, element)) return;
        _selected = element;
        if (element is not null) SyncActiveContainer(element);
        RebuildProperties();
        OnPropertyChanged(nameof(SelectedElement));
        OnPropertyChanged(nameof(SelectedRepeater));
        OnPropertyChanged(nameof(CurrentRepeater));
        OnPropertyChanged(nameof(HasRepeaterFooter));
        OnPropertyChanged(nameof(RepeaterHeaderHeightText));
        OnPropertyChanged(nameof(RepeaterRowHeightText));
        OnPropertyChanged(nameof(RepeaterFooterHeightText));
        OnPropertyChanged(nameof(SelectionText));
        RaiseGuidance();
        RaiseFormatBar();
        RefreshBands();
        RefreshCommands();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private List<ReportElement>? ListOf(ReportElement element) =>
        SectionLayout.Find(Design, element) is { } placed ? SectionLayout.ElementsOf(Design, placed.Container) : null;

    public void AddElement(string kind)
    {
        var container = ElementFactory.IsBodyOnly(kind) ? Container.Body : _active;
        var list = SectionLayout.ElementsOf(Design, container);
        if (list is null)
        {
            container = Container.Body;
            list = Design.Elements;
        }

        int step = list.Count % 10 * 5;
        var element = container.Section == DesignSection.Body
            ? ElementFactory.Create(kind, Design.Page.MarginLeftMm + step, Design.Page.MarginTopMm + step)
            : ElementFactory.Create(kind, 2 + step, 1);

        if (element is ImageElement image)
        {
            var path = _shell.PickOpenFile("Choose an image", FileFilters.Image);
            if (path is null) return;
            var error = ElementFactory.Embed(image, File.ReadAllBytes(path));
            if (error is not null)
            {
                _shell.ShowError("Error: cannot use the image", error);
                return;
            }
            image.Name = Path.GetFileNameWithoutExtension(path);
        }

        Mutate(() => list.Add(element));
        Select(element);
        Status = $"Added {element.Kind.ToLowerInvariant()} to {container.Title.ToLowerInvariant()}";
    }

    public void DeleteSelected()
    {
        if (_selected is null) return;
        var element = _selected;
        var list = ListOf(element);
        Mutate(() => list?.Remove(element));
        Select(null);
        Status = $"Deleted {element.Label}";
    }

    public void DuplicateSelected()
    {
        if (_selected is null) return;
        var copy = ElementFactory.Clone(_selected);
        var list = ListOf(_selected) ?? Design.Elements;
        Mutate(() => list.Add(copy));
        Select(copy);
        Status = $"Duplicated {copy.Label}";
    }

    private void Reorder(bool toFront)
    {
        if (_selected is null) return;
        var element = _selected;
        var list = ListOf(element);
        if (list is null) return;
        Mutate(() =>
        {
            list.Remove(element);
            if (toFront) list.Add(element);
            else list.Insert(0, element);
        });
    }

    // ---------- sections (bands) and where new elements go ----------

    public ObservableCollection<BandRow> Bands { get; }

    public Container ActiveContainer => _active;

    public RepeaterElement? SelectedRepeater => _selected as RepeaterElement;

    public RepeaterElement? CurrentRepeater
    {
        get
        {
            if (SelectedRepeater is { } selected) return selected;
            if (_selected is not null && SectionLayout.Find(Design, _selected)?.Container.Repeater is { } containing) return containing;
            return _active.Repeater;
        }
    }

    public bool HasRepeaterFooter => CurrentRepeater?.Footer is not null;

    public string RepeaterHeaderHeightText
    {
        get => RepeaterHeightText(DesignSection.RepeaterHeader);
        set => SetRepeaterHeightText(DesignSection.RepeaterHeader, value);
    }

    public string RepeaterRowHeightText
    {
        get => RepeaterHeightText(DesignSection.RepeaterRow);
        set => SetRepeaterHeightText(DesignSection.RepeaterRow, value);
    }

    public string RepeaterFooterHeightText
    {
        get => RepeaterHeightText(DesignSection.RepeaterFooter);
        set => SetRepeaterHeightText(DesignSection.RepeaterFooter, value);
    }

    public string ActiveContainerTitle => "Adding to: " + _active.Title.ToLowerInvariant();

    public void Activate(Container container)
    {
        if (SectionLayout.ElementsOf(Design, container) is null) return;
        SetActive(container);
    }

    private void SetActive(Container container)
    {
        _active = container;
        OnPropertyChanged(nameof(ActiveContainer));
        OnPropertyChanged(nameof(ActiveContainerTitle));
        OnPropertyChanged(nameof(CurrentRepeater));
        OnPropertyChanged(nameof(HasRepeaterFooter));
        OnPropertyChanged(nameof(RepeaterHeaderHeightText));
        OnPropertyChanged(nameof(RepeaterRowHeightText));
        OnPropertyChanged(nameof(RepeaterFooterHeightText));
        RefreshCommands();
        RefreshBands();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SyncActiveContainer(ReportElement element)
    {
        if (SectionLayout.Find(Design, element) is not { } placed) return;
        var container = element is RepeaterElement repeater && placed.Container.Section == DesignSection.Body
            ? new Container(DesignSection.RepeaterRow, repeater)
            : placed.Container;
        if (container == _active) return;
        _active = container;
        OnPropertyChanged(nameof(ActiveContainer));
        OnPropertyChanged(nameof(ActiveContainerTitle));
        OnPropertyChanged(nameof(CurrentRepeater));
        OnPropertyChanged(nameof(HasRepeaterFooter));
        OnPropertyChanged(nameof(RepeaterHeaderHeightText));
        OnPropertyChanged(nameof(RepeaterRowHeightText));
        OnPropertyChanged(nameof(RepeaterFooterHeightText));
    }

    public void SetBandEnabled(DesignSection section, bool enabled)
    {
        if (!SectionLayout.Bands.Contains(section) || enabled == (SectionLayout.BandOf(Design, section) is not null)) return;

        Mutate(() => SectionLayout.SetBand(Design, section, enabled ? new Band { HeightMm = DefaultBandHeight(section) } : null));
        if (_selected is not null && SectionLayout.Find(Design, _selected) is null) Select(null);

        if (enabled) SetActive(new Container(section));
        else if (_active.Section == section) SetActive(Container.Body);
        else RefreshBands();
        Status = $"{new Container(section).Title} {(enabled ? "added" : "removed")}";
    }

    public void SetBandHeight(DesignSection section, double heightMm)
    {
        var band = SectionLayout.BandOf(Design, section);
        if (band is null) return;
        if (heightMm < 0 || heightMm > Design.Page.HeightMm)
        {
            Status = "Error: enter a height between 0 and the page height.";
            RefreshBands();
            return;
        }
        if (Math.Abs(band.HeightMm - heightMm) < 1e-9) return;
        Mutate(() => band.HeightMm = heightMm);
    }

    private static double DefaultBandHeight(DesignSection section) => section switch
    {
        DesignSection.ReportHeader => 30,
        DesignSection.PageHeader => 15,
        DesignSection.PageFooter => 10,
        _ => 20,
    };

    private void RefreshBands()
    {
        foreach (var row in Bands) row.Refresh();
    }

    private string RepeaterHeightText(DesignSection section)
    {
        Band? band = section switch
        {
            DesignSection.RepeaterHeader => CurrentRepeater?.Header,
            DesignSection.RepeaterRow => CurrentRepeater?.Row,
            DesignSection.RepeaterFooter => CurrentRepeater?.Footer,
            _ => null,
        };
        return band?.HeightMm.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture) ?? "";
    }

    private void SetRepeaterHeightText(DesignSection section, string? text)
    {
        var repeater = CurrentRepeater;
        Band? band = section switch
        {
            DesignSection.RepeaterHeader => repeater?.Header,
            DesignSection.RepeaterRow => repeater?.Row,
            DesignSection.RepeaterFooter => repeater?.Footer,
            _ => null,
        };
        if (band is null) return;

        bool parsed = double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var height)
            || double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out height);
        if (!parsed || height < 0 || height > Design.Page.HeightMm)
        {
            Status = "Error: enter a section height between 0 and the page height.";
            OnPropertyChanged(nameof(RepeaterHeaderHeightText));
            OnPropertyChanged(nameof(RepeaterRowHeightText));
            OnPropertyChanged(nameof(RepeaterFooterHeightText));
            return;
        }
        if (Math.Abs(band.HeightMm - height) >= 1e-9) Mutate(() => band.HeightMm = height);
    }

    private void ToggleRepeaterFooter()
    {
        if (CurrentRepeater is not { } repeater) return;
        bool add = repeater.Footer is null;
        bool selectedInFooter = !add && _selected is not null
            && SectionLayout.Find(Design, _selected) is { Container.Section: DesignSection.RepeaterFooter, Container.Repeater: var owner }
            && ReferenceEquals(owner, repeater);
        Mutate(() => repeater.Footer = add ? new Band { HeightMm = 8 } : null);
        if (selectedInFooter) Select(null);
        if (!add && _active.Section == DesignSection.RepeaterFooter && _active.Repeater == repeater)
            SetActive(new Container(DesignSection.RepeaterRow, repeater));
        OnPropertyChanged(nameof(HasRepeaterFooter));
        OnPropertyChanged(nameof(RepeaterFooterHeightText));
        Status = add ? "Data-band footer added" : "Data-band footer removed";
    }

    private void ActivateRepeaterPart(string section)
    {
        if (CurrentRepeater is not { } repeater || !Enum.TryParse<DesignSection>(section, out var part)
            || part is not (DesignSection.RepeaterHeader or DesignSection.RepeaterRow or DesignSection.RepeaterFooter)) return;
        Activate(new Container(part, repeater));
    }

    /// <summary>Keeps the active container valid after the design changed under it (undo, open, import…).</summary>
    private void ResetContainer()
    {
        if (SectionLayout.ElementsOf(Design, _active) is null || _active.Repeater is { } r && !Design.Elements.Contains(r)) _active = Container.Body;
        OnPropertyChanged(nameof(ActiveContainer));
        OnPropertyChanged(nameof(ActiveContainerTitle));
        OnPropertyChanged(nameof(CurrentRepeater));
        OnPropertyChanged(nameof(HasRepeaterFooter));
        OnPropertyChanged(nameof(RepeaterHeaderHeightText));
        OnPropertyChanged(nameof(RepeaterRowHeightText));
        OnPropertyChanged(nameof(RepeaterFooterHeightText));
        RefreshBands();
    }

    // ---------- placing geometry in page coordinates (what the canvas works with) ----------

    public void ApplyPageGeometry(ReportElement element, double pageX, double pageY, double width, double height)
    {
        if (SectionLayout.Find(Design, element) is not { } placed) return;
        if (element is RepeaterElement repeater && placed.Container.Section == DesignSection.Body)
            ApplyGeometry(repeater, pageX, pageY, width, repeater.Height);   // its height comes from its header, row and footer
        else
            ApplyGeometry(element, pageX - placed.OriginX, pageY - placed.OriginY, width, height);
    }

    // ---------- dictionary and placeholders ----------

    public ObservableCollection<DictionaryItem> DictionaryItems { get; } = [];

    public void EditDictionary()
    {
        var edited = _shell.EditDictionary(Design.Dictionary);
        if (edited is null) return;
        Mutate(() => Design.Dictionary = edited);
        RebuildDictionaryItems();
        Status = "Dictionary updated";
    }

    private void RebuildDictionaryItems()
    {
        DictionaryItems.Clear();
        foreach (var variable in Design.Dictionary.Variables.Where(v => !string.IsNullOrWhiteSpace(v.Name)))
            DictionaryItems.Add(new DictionaryItem("Variables", variable.Name, "{" + variable.Name + "}"));

        foreach (var source in Design.Dictionary.DataSources.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
        {
            foreach (var field in source.Fields.Where(f => !string.IsNullOrWhiteSpace(f.Name)))
                DictionaryItems.Add(new DictionaryItem(source.Name, field.Name, $"{{{source.Name}.{field.Name}}}"));
        }
        foreach (var source in Design.Dictionary.DataSources.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
        {
            DictionaryItems.Add(new DictionaryItem("Totals", $"Count({source.Name})", $"{{Count({source.Name})}}"));
            foreach (var field in source.Fields.Where(f => f.Type == VariableType.Number && !string.IsNullOrWhiteSpace(f.Name)))
                DictionaryItems.Add(new DictionaryItem("Totals", $"Sum({source.Name}.{field.Name})", $"{{Sum({source.Name}.{field.Name}):N2}}"));
        }

        DictionaryItems.Add(new DictionaryItem("System", "Page number", "{PageNumber}"));
        DictionaryItems.Add(new DictionaryItem("System", "Page count", "{PageCount}"));
        DictionaryItems.Add(new DictionaryItem("System", "Date", "{Now:yyyy-MM-dd}"));
        DictionaryItems.Add(new DictionaryItem("System", "Row number", "{Line}"));
    }

    /// <summary>Adds a placeholder to the selected text or barcode. Returns false (with a status message) when nothing suitable is selected.</summary>
    public bool InsertPlaceholder(string placeholder)
    {
        switch (_selected)
        {
            case TextElement text:
                Mutate(() => text.Text = string.IsNullOrWhiteSpace(text.Text) || text.Text == "Text" ? placeholder : text.Text + placeholder);
                Status = $"Inserted {placeholder}";
                return true;
            case BarcodeElement barcode:
                Mutate(() => barcode.Content = string.IsNullOrWhiteSpace(barcode.Content) || barcode.Content == "{Code}" ? placeholder : barcode.Content + placeholder);
                Status = $"Inserted {placeholder}";
                return true;
            default:
                Status = "Select a text or barcode element first.";
                return false;
        }
    }

    // ---------- Stimulsoft import ----------

    public ImportResult? LastImport { get; private set; }

    public void ImportStimulsoft()
    {
        if (!CanClose()) return;
        var path = _shell.PickOpenFile("Import Stimulsoft report", FileFilters.Stimulsoft);
        if (path is not null) ImportFile(path);
    }

    public void ImportFastReport()
    {
        if (!CanClose()) return;
        var path = _shell.PickOpenFile("Import FastReport report", FileFilters.FastReport);
        if (path is not null) ImportFastReportFile(path);
    }

    /// <summary>Imports a Stimulsoft report (.mrt): every page becomes a design, page 1 opens.</summary>
    public void ImportFile(string path) => ImportPages(path, new StimulsoftImporter().ImportAllPagesFile);

    /// <summary>Imports a FastReport report (.frx): every report page becomes a design, page 1 opens.</summary>
    public void ImportFastReportFile(string path) => ImportPages(path, new FastReportImporter().ImportAllPagesFile);

    private void ImportPages(string path, Func<string, IReadOnlyList<ImportResult>> import)
    {
        try
        {
            var pages = import(path);
            var result = pages[0];
            if (pages.Count > 1) result = result.WithMessages(SaveOtherPages(path, pages));

            Load(result.Design, null);
            IsDirty = true;   // it is a new .art design that has not been saved yet
            LastImport = result;
            int warnings = result.Messages.Count(m => m.Severity == ImportSeverity.Warning);
            Status = warnings == 0
                ? $"Imported {Path.GetFileName(path)}"
                : $"Imported {Path.GetFileName(path)} with {warnings} warning(s)";
            _shell.ShowImportReport(result);
        }
        catch (ReportException ex)
        {
            _shell.ShowError("Error: cannot import the report", ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _shell.ShowError("Error: cannot import the report", ex.Message);
        }
    }

    /// <summary>
    /// A design holds one page, so the other pages of a Stimulsoft report are offered as separate .art files next to the .mrt file
    /// ("Report-page2.art"). Nothing is written without a yes, and existing files are never overwritten.
    /// </summary>
    private List<ImportMessage> SaveOtherPages(string path, IReadOnlyList<ImportResult> pages)
    {
        var messages = new List<ImportMessage>();
        string folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        string baseName = Path.GetFileNameWithoutExtension(path);
        var targets = pages.Skip(1).Select(page => (Page: page, FileName: $"{baseName}-page{page.PageNumber}.art")).ToList();
        var existing = targets.Where(t => File.Exists(Path.Combine(folder, t.FileName))).Select(t => t.FileName).ToList();

        if (!_shell.ConfirmSaveImportedPages(targets.Select(t => t.FileName).ToList(), existing, folder))
        {
            messages.Add(new ImportMessage(ImportSeverity.Warning,
                $"The report has {pages.Count} pages. Page 1 is open; pages 2 to {pages.Count} were converted but not saved. Import the file again and answer Yes to save them as separate .art files."));
            return messages;
        }

        foreach (var (page, fileName) in targets)
        {
            string target = Path.Combine(folder, fileName);
            if (existing.Contains(fileName))
            {
                messages.Add(new ImportMessage(ImportSeverity.Warning, $"Page {page.PageNumber} was not saved: {fileName} already exists."));
                continue;
            }

            try
            {
                _serializer.SaveToFileAsync(page.Design, target).GetAwaiter().GetResult();
                int pageWarnings = page.Messages.Count(m => m.Severity == ImportSeverity.Warning);
                messages.Add(new ImportMessage(pageWarnings == 0 ? ImportSeverity.Info : ImportSeverity.Warning,
                    $"Page {page.PageNumber} was saved as {fileName}" + (pageWarnings == 0 ? "." : $" with {pageWarnings} warning(s): " + string.Join(" ", page.Messages.Where(m => m.Severity == ImportSeverity.Warning).Select(m => m.Text)))));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                messages.Add(new ImportMessage(ImportSeverity.Warning, $"Page {page.PageNumber} could not be saved as {fileName}: {ex.Message}"));
            }
        }
        return messages;
    }

    // ---------- format bar (the selected text) ----------

    public TextElement? SelectedText => _selected as TextElement;

    public bool HasTextSelection => SelectedText is not null;

    public IReadOnlyList<string> FontFamilies => _fontFamilies.Value;

    private static IReadOnlyList<string> DefaultFontFamilies() => ["Helvetica", "Times", "Courier"];

    public string FontFamilyText
    {
        get => SelectedText?.FontFamily ?? "";
        set
        {
            if (SelectedText is { } t && !string.IsNullOrWhiteSpace(value) && value.Trim() != t.FontFamily) Mutate(() => t.FontFamily = value.Trim());
        }
    }

    public string FontSizeText
    {
        get => SelectedText is { } t ? t.FontSize.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) : "";
        set
        {
            if (SelectedText is not { } t) return;
            bool ok = double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var size)
                || double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out size);
            if (ok && size is > 0 and <= 400) Mutate(() => t.FontSize = size);
            else RaiseFormatBar();
        }
    }

    public bool IsBold
    {
        get => SelectedText?.Bold == true;
        set { if (SelectedText is { } t && t.Bold != value) Mutate(() => t.Bold = value); }
    }

    public bool IsItalic
    {
        get => SelectedText?.Italic == true;
        set { if (SelectedText is { } t && t.Italic != value) Mutate(() => t.Italic = value); }
    }

    /// <summary>Right-to-left text (Persian, Arabic). Turning it on right-aligns left-aligned text, turning it off undoes that.</summary>
    public bool IsRtl
    {
        get => SelectedText?.Direction == TextDirection.RightToLeft;
        set
        {
            if (SelectedText is not { } t || IsRtl == value) return;
            Mutate(() =>
            {
                t.Direction = value ? TextDirection.RightToLeft : TextDirection.Auto;
                if (value && t.HorizontalAlignment == HAlign.Left) t.HorizontalAlignment = HAlign.Right;
                else if (!value && t.HorizontalAlignment == HAlign.Right) t.HorizontalAlignment = HAlign.Left;
            });
        }
    }

    public HAlign? Alignment => SelectedText?.HorizontalAlignment;

    public void SetAlignment(string name)
    {
        if (SelectedText is { } t && Enum.TryParse<HAlign>(name, true, out var alignment) && t.HorizontalAlignment != alignment)
            Mutate(() => t.HorizontalAlignment = alignment);
    }

    private void RaiseFormatBar()
    {
        foreach (var name in new[] { nameof(SelectedText), nameof(HasTextSelection), nameof(FontFamilyText), nameof(FontSizeText), nameof(IsBold), nameof(IsItalic), nameof(IsRtl), nameof(Alignment) })
            OnPropertyChanged(name);
        (SetAlignmentCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }

    /// <summary>Chooses the zoom that shows the whole page in a viewport of the given size (in device-independent pixels).</summary>
    public void ZoomFit(double viewportWidth, double viewportHeight)
    {
        const double padding = 48, dipPerMm = 96.0 / 25.4;
        double fit = Math.Min((viewportWidth - padding) / (Design.Page.WidthMm * dipPerMm), (viewportHeight - padding) / (Design.Page.HeightMm * dipPerMm));
        if (fit > 0) SetZoom(fit);
    }

    private void EditColumns()
    {
        if (_selected is not TableElement table) return;
        var columns = _shell.EditColumns(table.Columns);
        if (columns is not null) Mutate(() => table.Columns = columns);
    }

    public void Nudge(double dxMm, double dyMm)
    {
        if (_selected is null) return;
        var element = _selected;
        Mutate(() =>
        {
            element.X += dxMm;
            element.Y += dyMm;
        });
    }

    // ---------- drag support (one undo step per gesture) ----------

    public void BeginEdit()
    {
        _history.Push(Snapshot());
        _editing = true;
        _editChanged = false;
    }

    public void ApplyGeometry(ReportElement element, double x, double y, double width, double height)
    {
        if (!_editing) return;
        if (element.X == x && element.Y == y && element.Width == width && element.Height == height) return;
        element.X = x;
        element.Y = y;
        element.Width = width;
        element.Height = height;
        _editChanged = true;
        IsDirty = true;
        AfterChange();
    }

    public void EndEdit()
    {
        if (!_editing) return;
        _editing = false;
        if (!_editChanged) _history.DiscardLast();
        RefreshCommands();
    }

    // ---------- undo / redo / zoom ----------

    public void Undo() => Restore(_history.Undo(Snapshot()));

    public void Redo() => Restore(_history.Redo(Snapshot()));

    private void Restore(string? snapshot)
    {
        if (snapshot is null) return;
        var selectedId = _selected?.Id;
        Design = _serializer.Deserialize(snapshot);
        IsDirty = true;
        _selected = null;
        ResetContainer();
        RebuildDictionaryItems();
        Select(selectedId is null ? null : SectionLayout.Enumerate(Design).FirstOrDefault(p => p.Element.Id == selectedId)?.Element);
        Notify();
    }

    public void SetZoom(double zoom) => Zoom = Math.Clamp(Math.Round(zoom, 3), MinZoom, MaxZoom);

    // ---------- internals ----------

    private string Snapshot() => _serializer.Serialize(Design);

    private void AfterChange()
    {
        foreach (var row in Properties) row.Refresh();
        OnPropertyChanged(nameof(PageSizeText));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(RepeaterHeaderHeightText));
        OnPropertyChanged(nameof(RepeaterRowHeightText));
        OnPropertyChanged(nameof(RepeaterFooterHeightText));
        RaiseGuidance();
        RaiseFormatBar();
        RefreshBands();
        RefreshCommands();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(PageSizeText));
        OnPropertyChanged(nameof(SelectionText));
        RaiseGuidance();
        RefreshCommands();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void RebuildProperties()
    {
        Properties.Clear();
        List<PropertyRow> rows;
        if (_selected is not null)
        {
            rows = PropertyRow.Build(_selected, Mutate, _selected is TableElement ? EditColumns : null,
                fonts: _selected is TextElement or TableElement ? FontFamilies : null);
        }
        else
        {
            rows = PropertyRow.Build(Design, Mutate, only: new HashSet<string> { nameof(ReportDesign.Name) });
            rows.AddRange(PropertyRow.Build(Design.Page, Mutate));
        }
        foreach (var row in rows) Properties.Add(row);
    }

    private void RefreshCommands()
    {
        foreach (var command in new[] { UndoCommand, RedoCommand, DeleteCommand, DuplicateCommand, BringToFrontCommand, SendToBackCommand, EditColumnsCommand, ToggleRepeaterFooterCommand, ActivateRepeaterPartCommand })
            (command as RelayCommand)?.RaiseCanExecuteChanged();
    }
}
