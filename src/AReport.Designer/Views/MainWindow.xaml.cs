using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using AReport.Designer.Services;

namespace AReport.Designer.Views;

public partial class MainWindow : Window
{
    // Breakpoints from DESIGN.md section 5.
    private const double CompactBelow = 900;
    private const double LabelsBelow = 1100;

    private readonly DesignerViewModel _viewModel;
    private readonly ThemeService _theme;
    private bool _compact;
    private bool _labelsHidden;
    private bool _layoutApplied;

    public string VersionText => $"Version {typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "unknown"}";

    public MainWindow(DesignerSettingsStore settings, ThemeService theme)
    {
        InitializeComponent();

        _theme = theme;
        _viewModel = new DesignerViewModel(new WpfShell(this), fontFamilies: () =>
            System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source)
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .Concat(["Helvetica", "Times", "Courier"])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(), settings: settings);
        DataContext = _viewModel;

        _viewModel.ThemeChanged += (_, _) => _theme.Apply();
        _theme.Applied += (_, _) => Surface.InvalidateVisual();
        // Picking an element on the page brings its properties forward.
        _viewModel.SelectionChanged += (_, _) =>
        {
            if (_viewModel.SelectedElement is not null) SideTabs.SelectedIndex = 0;
        };

        SizeChanged += (_, e) => ApplyLayoutMode(e.NewSize.Width);
        Loaded += (_, _) =>
        {
            _layoutApplied = false;
            ApplyLayoutMode(ActualWidth);
        };
        Closing += (_, e) => e.Cancel = !_viewModel.CanClose();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    public void OpenFile(string path) => _viewModel.OpenFile(path);

    // ---------- responsive layout (DESIGN.md section 5) ----------

    private void ApplyLayoutMode(double width)
    {
        bool compact = width < CompactBelow;
        bool labelsHidden = width < LabelsBelow;
        if (_layoutApplied && compact == _compact && labelsHidden == _labelsHidden) return;

        _compact = compact;
        _labelsHidden = labelsHidden;
        _layoutApplied = true;

        // Labels disappear first; icons, tooltips and screen-reader names stay.
        Resources["Layout.CommandLabel"] = labelsHidden ? Visibility.Collapsed : Visibility.Visible;
        Resources["Layout.TileLabel"] = compact ? Visibility.Collapsed : Visibility.Visible;
        AppName.Visibility = labelsHidden ? Visibility.Collapsed : Visibility.Visible;

        var detailVisibility = compact ? Visibility.Collapsed : Visibility.Visible;
        foreach (var element in new UIElement[] { ToolboxHeading, TargetText, BasicsHeading, DataHeading, ShapesHeading })
            element.Visibility = detailVisibility;
        BasicsTiles.Columns = compact ? 1 : 2;
        DataTiles.Columns = compact ? 1 : 2;

        Toolbox.Width = (double)FindResource(compact ? "Size.ToolboxCompact" : "Size.ToolboxWide");
        ZoomGroup.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        PropertiesToggle.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;

        if (compact)
        {
            // Slide the panel over the canvas, hidden until the toggle is on.
            Grid.SetColumn(PropertiesPanel, 1);
            PropertiesPanel.HorizontalAlignment = HorizontalAlignment.Right;
            Panel.SetZIndex(PropertiesPanel, 10);
            PropertiesPanel.Effect = new DropShadowEffect
            {
                Color = (Color)FindResource("Color.PageShadow"),
                Opacity = 0.5,
                BlurRadius = (double)FindResource("Space.3"),
                ShadowDepth = 0,
            };
            PropertiesPanel.Visibility = PropertiesToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            Grid.SetColumn(PropertiesPanel, 2);
            PropertiesPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            Panel.SetZIndex(PropertiesPanel, 0);
            PropertiesPanel.Effect = null;
            PropertiesPanel.Visibility = Visibility.Visible;
        }
    }

    private void OnPropertiesToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_compact)
            PropertiesPanel.Visibility = PropertiesToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- import menu ----------

    private void OnImportClick(object sender, RoutedEventArgs e)
    {
        ImportMenu.DataContext = _viewModel;
        ImportMenu.PlacementTarget = ImportButton;
        ImportMenu.Placement = PlacementMode.Bottom;
        ImportMenu.IsOpen = true;
    }

    // ---------- help ----------

    private void OnHelp(object sender, ExecutedRoutedEventArgs e) =>
        new HelpDialog(_viewModel.ShowWelcomeAgainCommand) { Owner = this }.ShowDialog();

    // ---------- input ----------

    private void OnCanvasMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        _viewModel.SetZoom(_viewModel.Zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1));
        e.Handled = true;
    }

    /// <summary>Enter commits the value typed in a single-line property box.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.FocusedElement is TextBox { AcceptsReturn: false } box)
        {
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            e.Handled = true;
        }
    }
}
